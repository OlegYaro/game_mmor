using Core.Battle;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.Battle;

/// <summary>
/// «Доверить командиру» in the battle mode (UX-21, Б23): R with fighters selected hands only their squads to the commander, a selection in no
/// squad is refused with its reason, and the HUD's button gives the whole battle away and takes it back (<see cref="BattleDelegate"/>).
/// </summary>
public sealed class BattleDelegateUiTests
{
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI-01")]
    public void TheSelectionsSquadGoesToTheCommanderWithoutTheWholeBattle()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 3);
        StepTo(sim, party.WarnTick + 30);
        SquadRecord squad = PlayerSquad(sim, theatre);

        IReadOnlyList<BattleDelegateCommand> commands = BattleDelegate.SquadCommands(sim, theatre, squad.Members.Take(1), out string? refusal);
        Assert.Null(refusal);
        BattleDelegateCommand command = Assert.Single(commands);
        Assert.Equal(new BattleDelegateCommand(theatre.Id, squad.Id), command);

        sim.Enqueue(command);
        Step(sim);
        Assert.False(theatre.Delegated);
        Assert.DoesNotContain(sim.World!.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == BattleDelegation.Kind);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI-01")]
    public void ASelectionInNoSquadSendsNothingAndSaysWhy()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 2);
        StepTo(sim, party.WarnTick + 30);

        Assert.Empty(BattleDelegate.SquadCommands(sim, theatre, [], out string? none));
        Assert.Equal(BattleDelegate.NoSquad, none);
        Assert.Empty(BattleDelegate.SquadCommands(sim, theatre, [sim.World!.HeroEntity], out string? hero));
        Assert.Equal(BattleDelegate.NoSquad, hero);
        Assert.Equal("ui.battle2.delegate_refused.no_squad", BattleDelegate.RefusalKey(BattleDelegate.NoSquad));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI-01")]
    public void TheButtonGivesTheBattleAwayAndTakesItBack()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 2);
        StepTo(sim, party.WarnTick + 30);
        Assert.Equal("ui.battle2.delegate", BattleDelegate.ButtonKey(theatre));

        BattleDelegateCommand give = BattleDelegate.Toggle(theatre);
        Assert.Equal(new BattleDelegateCommand(theatre.Id, 0, true), give);
        sim.Enqueue(give);
        Step(sim);
        Assert.True(theatre.Delegated);
        Assert.Equal("ui.battle2.delegate_back", BattleDelegate.ButtonKey(theatre));

        BattleDelegateCommand back = BattleDelegate.Toggle(theatre);
        Assert.Equal(new BattleDelegateCommand(theatre.Id, 0, false), back);
        sim.Enqueue(back);
        Step(sim);
        Assert.False(theatre.Delegated);
    }

    // A squad of the player with a member inside the battle's bounds (they form once a think interval).
    private static SquadRecord PlayerSquad(Simulation sim, BattleTheatre theatre)
    {
        StepUntil(sim, () => Squads.All(sim).Any(s => s.Faction == FactionIds.Player && s.Members.Any(m => BattleRules.InBounds(sim, theatre, m))), 200);
        return Squads.All(sim).First(s => s.Faction == FactionIds.Player && s.Members.Any(m => BattleRules.InBounds(sim, theatre, m)));
    }
}
