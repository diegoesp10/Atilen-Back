using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;

namespace Atilen.Domain.Performances;

public static class PerformancePolicy
{
    public static void EnsureCanRecord(Squad squad, SquadEditor editor, Match match, DateTimeOffset now)
    {
        if (!editor.CanEdit(squad, Squad.Today(now)))
            throw new DomainException(ErrorCode.SheetStaffOnly);

        if (match.SeasonId != squad.SeasonId)
            throw new DomainException(ErrorCode.SheetMatchOtherSeason);

        if (!match.Involves(squad.TeamId))
            throw new DomainException(ErrorCode.SheetTeamNotInvolved);

        // El acta interna se abre a la hora del partido: se va rellenando mientras se juega, sin esperar al resultado.
        if (!match.HasStarted(now))
            throw new DomainException(ErrorCode.SheetMatchNotStarted);
    }
}
