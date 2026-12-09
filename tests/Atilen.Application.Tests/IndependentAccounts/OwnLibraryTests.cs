using Atilen.Application.Common;
using Atilen.Application.Trainings;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Tests.IndependentAccounts;

// La biblioteca de ejercicios y el planificador del entrenador: son suyos y solo pasan a una plantilla de la que es
// del cuerpo técnico.
public class OwnLibraryTests : IndependentAccountTestBase
{
    private readonly ExerciseStoreFake _exercises = new();
    private readonly PlannedStoreFake _planned = new();

    [Fact]
    public async Task Only_coaches_have_a_library_and_a_planner()
    {
        var player = new Account(PlayerId: Guid.NewGuid());

        var library = await Assert.ThrowsAsync<ForbiddenException>(() => new ListMyExercisesHandler(player, Licensed(), _exercises).Handle(new(), default));
        Assert.Equal(ErrorCode.PersonalToolsCoachOnly, library.Code);
        var planner = await Assert.ThrowsAsync<ForbiddenException>(() =>
            new ListMyPlannedSessionsHandler(player, Licensed(), _planned).Handle(new(Today, Today.AddDays(6)), default));
        Assert.Equal(ErrorCode.PersonalToolsCoachOnly, planner.Code);
    }

    [Fact]
    public async Task The_library_and_the_planner_of_another_coach_or_of_a_squad_do_not_exist()
    {
        var owner = Guid.NewGuid();
        var other = new Account(CoachId: Guid.NewGuid());
        var exercise = Exercise.CreatePersonal(owner, "Rondo 4x2", ExerciseType.Technical, 15, null, null, Now);
        var squadExercise = Exercise.Create(_squad, SquadEditor.Club(_club), "Salida de balón", ExerciseType.Tactical, 20, null, null, Now);
        _exercises.Add(exercise);
        _exercises.Add(squadExercise);
        var session = PlannedSession.Plan(owner, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], Now);
        _planned.Add(session);

        foreach (var id in new[] { exercise.Id, squadExercise.Id })
        {
            var update = await Assert.ThrowsAsync<NotFoundException>(() =>
                new UpdateMyExerciseHandler(other, Licensed(), _exercises, Unit(), TimeProvider.System).Handle(new(id, "Mío", ExerciseType.Game, 10, null, null), default));
            Assert.Equal(ErrorCode.ExerciseNotFound, update.Code);
            await Assert.ThrowsAsync<NotFoundException>(() => new DeleteMyExerciseHandler(other, Licensed(), _exercises, Unit()).Handle(new(id), default));
        }
        Assert.Empty(await new ListMyExercisesHandler(other, Licensed(), _exercises).Handle(new(), default));

        var get = await Assert.ThrowsAsync<NotFoundException>(() => new GetMyPlannedSessionHandler(other, Licensed(), _planned).Handle(new(session.Id), default));
        Assert.Equal(ErrorCode.PlannedSessionNotFound, get.Code);
        await Assert.ThrowsAsync<NotFoundException>(() => new DeleteMyPlannedSessionHandler(other, Licensed(), _planned, Unit()).Handle(new(session.Id), default));

        Assert.Equal(2, _exercises.Items.Count);
        Assert.Single(_planned.Items);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task A_planned_session_only_links_exercises_of_its_own_library()
    {
        var coachId = Guid.NewGuid();
        var own = Exercise.CreatePersonal(coachId, "Rondo 4x2", ExerciseType.Technical, 15, null, null, Now);
        var foreign = Exercise.CreatePersonal(Guid.NewGuid(), "Partido reducido", ExerciseType.Game, 25, null, null, Now);
        _exercises.Add(own);
        _exercises.Add(foreign);

        var session = await new PlanMySessionHandler(new Account(CoachId: coachId), Licensed(), _planned, _exercises, Unit(), TimeProvider.System).Handle(new(
            TrainingKind.Season, "Martes", Now.AddDays(1), 60, "Campo 2", null,
            [
                new(own.Id, own.Name, own.Type, 15, null),
                new(foreign.Id, foreign.Name, foreign.Type, 25, null),
                new(null, "Estiramientos", ExerciseType.Cooldown, 10, null),
            ]), default);

        Assert.Equal(new Guid?[] { own.Id, null, null }, session.Items.Select(i => i.ExerciseId));
        Assert.Equal(50, session.DurationMinutes);
        Assert.Single(_planned.Items);
    }

    [Fact]
    public async Task Copying_between_libraries_needs_being_on_the_staff_of_the_squad()
    {
        var coachId = Guid.NewGuid();
        var user = new Account(CoachId: coachId);
        var own = Exercise.CreatePersonal(coachId, "Rondo 4x2", ExerciseType.Technical, 15, null, null, Now);
        var theirs = Exercise.Create(_squad, SquadEditor.Club(_club), "Salida de balón", ExerciseType.Tactical, 20, null, null, Now);
        _exercises.Add(own);
        _exercises.Add(theirs);
        var squads = Fake<ISquadStore>((nameof(ISquadStore.GetByIdAsync), _ => Task.FromResult<Squad?>(_squad)));

        var to = await Assert.ThrowsAsync<ForbiddenException>(() =>
            new CopyMyExercisesToSquadHandler(user, Licensed(), squads, Fake<ICoachStore>(), Fake<IClubStore>(), _exercises, Unit(), TimeProvider.System)
                .Handle(new(_squad.Id, [own.Id]), default));
        Assert.Equal(ErrorCode.SquadStaffOnly, to.Code);
        var from = await Assert.ThrowsAsync<ForbiddenException>(() =>
            new CopySquadExercisesToMineHandler(user, Licensed(), squads, Fake<IClubStore>(), _exercises, Unit(), TimeProvider.System)
                .Handle(new(_squad.Id, [theirs.Id]), default));
        Assert.Equal(ErrorCode.SquadStaffOnly, from.Code);

        Assert.Equal(2, _exercises.Items.Count);
    }

    [Fact]
    public async Task On_the_staff_the_own_library_goes_to_the_squad_with_one_click_without_repeating()
    {
        var coach = Coach.Register(Guid.NewGuid(), "Marta Álvarez", Now);
        var user = new Account(CoachId: coach.Id);
        var squad = Squad.Create(_teamId, Guid.NewGuid(), coach.Id, Now);
        var rondo = Exercise.CreatePersonal(coach.Id, "Rondo 4x2", ExerciseType.Technical, 15, null, null, Now);
        var game = Exercise.CreatePersonal(coach.Id, "Partido reducido", ExerciseType.Game, 25, null, null, Now);
        _exercises.Add(rondo);
        _exercises.Add(game);
        _exercises.Add(Exercise.Create(squad, SquadEditor.Coach(coach.Id), " rondo 4X2 ", ExerciseType.Technical, 12, null, null, Now));
        var squads = Fake<ISquadStore>((nameof(ISquadStore.GetByIdAsync), _ => Task.FromResult<Squad?>(squad)));
        var coaches = Fake<ICoachStore>((nameof(ICoachStore.GetByUserIdAsync), _ => Task.FromResult<Coach?>(coach)));

        var copied = await new CopyMyExercisesToSquadHandler(user, Licensed(), squads, coaches, Fake<IClubStore>(), _exercises, Unit(), TimeProvider.System)
            .Handle(new(squad.Id, [rondo.Id, game.Id]), default);

        Assert.Equal(1, copied.Copied);
        Assert.Equal(1, copied.Skipped);
        Assert.Equal(2, copied.Library.Count);
        Assert.Equal(2, _exercises.Items.Count(e => e.SquadId == squad.Id));
        Assert.Equal(2, _exercises.Items.Count(e => e.CoachId == coach.Id));
    }
}
