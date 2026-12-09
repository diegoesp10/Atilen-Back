using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Squads.MatchSheet;
using Atilen.Application.Squads.TeamStats;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using Atilen.Domain.Videos;
using FluentValidation;

namespace Atilen.Application.Videos.Analysis;

public sealed record VideoTrackletAssignment(int Tracklet, Guid SquadPlayerId);

public sealed record ApplyVideoPart(Guid VideoId, int OurTeam, IReadOnlyList<VideoTrackletAssignment> Players);

public sealed record ApplyVideoAnalysisCommand(
    Guid SquadId,
    Guid MatchId,
    IReadOnlyList<ApplyVideoPart> Videos,
    IReadOnlyList<VideoTeamField> TeamFields,
    bool Overwrite,
    bool FillFromOfficialSheet = true) : ICommand<ApplyVideoAnalysisResultDto>;

internal sealed class ApplyVideoAnalysisValidator : AbstractValidator<ApplyVideoAnalysisCommand>
{
    public ApplyVideoAnalysisValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.Videos).NotEmpty().WithCatalogMessage(ErrorCode.VideoAnalysisNothingSelected);
        RuleFor(x => x.Videos).Must(videos => videos.Select(v => v.VideoId).Distinct().Count() == videos.Count)
            .When(x => x.Videos is not null)
            .WithMessage("Cada vídeo solo puede ir una vez.");
        RuleFor(x => x.TeamFields).NotNull();
        RuleForEach(x => x.TeamFields).IsInEnum();
        RuleForEach(x => x.Videos).ChildRules(part =>
        {
            part.RuleFor(p => p.VideoId).NotEmpty();
            part.RuleFor(p => p.OurTeam).InclusiveBetween(0, 1).WithCatalogMessage(ErrorCode.VideoAnalysisTeamInvalid);
            part.RuleFor(p => p.Players).NotNull();
            part.RuleFor(p => p.Players.Count).LessThanOrEqualTo(MatchVideoAnalysis.MaxAssignments).When(p => p.Players is not null);
            part.RuleForEach(p => p.Players).ChildRules(player =>
            {
                player.RuleFor(a => a.Tracklet).GreaterThanOrEqualTo(0);
                player.RuleFor(a => a.SquadPlayerId).NotEmpty();
            });
        });
    }
}

// Vuelca al acta interna lo que el cuerpo técnico ha aceptado de la propuesta: los datos de equipo marcados y, por cada
// jugador seguido que ha asignado a una ficha, sus acciones (sumando los tramos de un mismo jugador y las dos partes
// del partido). Con el acta oficial cerrada, los minutos, la titularidad, los goles y las tarjetas de cada uno son los
// suyos, y los que jugaron sin que el vídeo los identificara también tienen su línea: no salir en el vídeo no es no
// jugar. Escribe por el mismo camino que el PUT del acta, en nombre de quien lo vuelca.
internal sealed class ApplyVideoAnalysisHandler(
    VideoAnalysisReader reader,
    ICurrentUser currentUser,
    ICoachStore coaches,
    IClubStore clubs,
    ITeamStore teams,
    ICompetitionStore competitions,
    IPlayerStore players,
    IPerformanceStore performances,
    ITeamMatchStatsStore teamStats,
    MatchSheetWriter writer,
    IUnitOfWork unitOfWork,
    ICallUpStore callUps,
    Squads.Suspensions.SuspensionReader suspensions,
    IOfficialSheetStore sheets,
    TimeProvider clock) : ICommandHandler<ApplyVideoAnalysisCommand, ApplyVideoAnalysisResultDto>
{
    public async Task<ApplyVideoAnalysisResultDto> Handle(ApplyVideoAnalysisCommand command, CancellationToken cancellationToken)
    {
        var scope = await reader.ScopeAsync(command.SquadId, command.MatchId, managersOnly: true, cancellationToken);
        var editor = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);
        var squad = scope.Squad;
        var match = scope.Match;
        var now = clock.GetUtcNow();

        var selections = new List<VideoPartSelection>();
        var perPlayer = new Dictionary<Guid, (VideoPlayerActions Actions, int Minutes)>();
        var applied = new List<(MatchVideoAnalysis Analysis, ApplyVideoPart Part, int OurTeam)>();
        var ourSide = VideoAnalysisReader.OurSide(scope);

        foreach (var part in command.Videos)
        {
            if (scope.Videos.All(v => v.Id != part.VideoId))
                throw new NotFoundException(ErrorCode.VideoNotFound, part.VideoId);
            if (!scope.Analyses.TryGetValue(part.VideoId, out var analysis))
                throw new NotFoundException(ErrorCode.VideoAnalysisNotFound);
            if (analysis is not { Status: VideoAnalysisStatus.Ready, ProposalJson: { } json })
                throw new ConflictException(ErrorCode.VideoAnalysisNotReady);

            var proposal = VideoProposal.Parse(json);
            // Con el acta oficial, nuestro equipo es el de nuestro lado diga lo que diga la petición: los datos de equipo
            // se cuentan desde él y los jugadores del rival nunca van a una ficha de la plantilla.
            var ourTeam = proposal.TeamOn(ourSide) ?? part.OurTeam;
            var byTracklet = proposal.Players.ToDictionary(p => p.Tracklet);
            var seen = new HashSet<int>();
            foreach (var assignment in part.Players)
            {
                if (!byTracklet.TryGetValue(assignment.Tracklet, out var tracked))
                    throw new DomainException(ErrorCode.VideoAnalysisTrackletUnknown, assignment.Tracklet);
                if (tracked.Team != ourTeam)
                    throw new DomainException(ErrorCode.VideoAnalysisTrackletOtherTeam, assignment.Tracklet);
                if (!seen.Add(assignment.Tracklet))
                    throw new DomainException(ErrorCode.VideoAnalysisTrackletRepeated, assignment.Tracklet);

                var player = squad.GetPlayer(assignment.SquadPlayerId);
                var sum = perPlayer.GetValueOrDefault(player.Id, (VideoPlayerActions.None, 0));
                perPlayer[player.Id] = (sum.Item1.Plus(tracked.Actions), sum.Item2 + tracked.MinutesVisible);
            }

            selections.Add(new VideoPartSelection(proposal, ourTeam, analysis.AnalyzedSeconds ?? 0));
            applied.Add((analysis, part, ourTeam));
        }

        var fields = command.TeamFields.Distinct().ToList();
        if (fields.Count == 0 && perPlayer.Count == 0)
            throw new DomainException(ErrorCode.VideoAnalysisNothingSelected);

        var overwritten = new List<string>();

        var teamWritten = 0;
        TeamMatchStatsInput? teamInput = null;
        if (fields.Count > 0)
        {
            var current = TeamMatchStatsInput.From(await teamStats.GetAsync(squad.Id, match.Id, cancellationToken));
            var merged = VideoSheetMerge.MergeTeam(current, VideoSheetMerge.Totals(selections), fields, overwritten, ref teamWritten);
            if (merged != current) teamInput = merged;
        }

        var existing = (await performances.GetBySquadAndMatchAsync(squad.Id, match.Id, cancellationToken)).ToDictionary(p => p.SquadPlayerId);
        var official = command.FillFromOfficialSheet
            ? await reader.OfficialLinesAsync(scope, squad.Players.Where(p => p.WasMemberAt(match.KickoffAt) || existing.ContainsKey(p.Id) || perPlayer.ContainsKey(p.Id)), cancellationToken)
            : new Dictionary<Guid, OfficialSheetLine>();
        var lines = new List<MatchSheetEntryInput>();
        var videoLines = 0;
        foreach (var (squadPlayerId, (actions, minutes)) in perPlayer)
        {
            var player = squad.GetPlayer(squadPlayerId);
            var current = existing.TryGetValue(squadPlayerId, out var performance) ? MatchSheetEntryInput.From(performance) : null;
            if (VideoSheetMerge.MergeLine(squadPlayerId, player.FullName, current, actions, minutes, overwritten, official.GetValueOrDefault(squadPlayerId)) is { } line)
            {
                lines.Add(line);
                videoLines++;
            }
        }
        var sheetLines = 0;
        foreach (var (squadPlayerId, officialLine) in official.Where(o => !perPlayer.ContainsKey(o.Key) && o.Value.Played))
        {
            var player = squad.GetPlayer(squadPlayerId);
            var current = existing.TryGetValue(squadPlayerId, out var performance) ? MatchSheetEntryInput.From(performance) : null;
            if (VideoSheetMerge.MergeLine(squadPlayerId, player.FullName, current, VideoPlayerActions.None, 0, overwritten, officialLine) is { } line)
            {
                lines.Add(line);
                sheetLines++;
            }
        }

        if (overwritten.Count > 0 && !command.Overwrite)
            throw new ConflictException(ErrorCode.VideoAnalysisOverwrite, VideoSheetMerge.Describe(overwritten));

        if (teamInput is not null)
        {
            var written = await writer.WriteTeamStatsAsync(squad, match, editor, teamInput.ToData(), now, cancellationToken);
            var analyzers = applied.Select(a => a.Analysis.Analyzer).OfType<string>().Distinct().ToList();
            written.MarkFromVideo(analyzers.Count > 0 ? string.Join(" y ", analyzers) : null, now);
        }
        if (lines.Count > 0)
            await writer.WriteLinesAsync(squad, match, editor, lines, now, cancellationToken,
                perPlayer.Where(p => p.Value.Actions.HasSheetData).Select(p => p.Key).ToHashSet());
        else
            PerformancePolicy.EnsureCanRecord(squad, editor, match, Squad.Today(now));

        foreach (var (analysis, part, ourTeam) in applied)
            analysis.MarkApplied(
                ourTeam,
                VideoAnalysisMapper.AssignmentsJson(part.Players.Select(a => KeyValuePair.Create(a.Tracklet, a.SquadPlayerId))),
                now);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var sheet = await MatchSheetBuilder.BuildAsync(squad, match, currentUser, clock, teams, competitions, players, performances, teamStats, clubs, callUps,
            await suspensions.LoadAsync(squad, cancellationToken), sheets, cancellationToken);
        return new ApplyVideoAnalysisResultDto(
            sheet, await reader.BuildAsync(scope, cancellationToken), teamInput is null ? 0 : teamWritten, lines.Count, perPlayer.Count - videoLines, sheetLines);
    }
}
