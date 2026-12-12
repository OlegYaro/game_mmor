using Core.Battle;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.War;
using Game.Battle;
using Game.Gameplay;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.Battle;

/// <summary>
/// The battle mode of an assault (iteration 2, Б22 part 2, 03_combat_design §17.2, §17.6, 04_ui_design §B13): the field camp opens the mode at
/// its approaches, «В город» keeps it closed only while the army waits there, the city's defence wins over the storm and each theatre names the
/// other as the second; the squads of the theatre and of a selection, the orders of the squad panel with the targets they take by themselves,
/// the strength in words, the pace of ×0,5, and the camp the general's windows aim at.
/// </summary>
public sealed class AssaultModeTests
{
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI")]
    public void TheFieldCampOpensTheModeAndTheCitysDefenceWinsTheSecondTheatre()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 6);
        GameWorld world = sim.World!;
        CampaignTestWorld.Start(sim, camp.Id);
        Assert.Null(BattleModeRules.Shown(world)); // the muster is the city's
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);

        BattleTheatre assault = Assert.IsType<BattleTheatre>(BattleModeRules.Shown(world));
        Assert.Equal((BattleKind.Assault, BattlePhase.Approach), (assault.Kind, assault.Phase));
        Assert.True(BattleModeRules.MayLeave(assault));
        Assert.Null(BattleModeRules.Shown(world, dismissed: assault.Id)); // «В город» at the approaches
        Assert.Null(BattleModeRules.Other(world, assault));
        Assert.Equal(0, BattleModeRules.ClockMinutes(assault, assault.PhaseTick, 0, sim.Calendar.TicksPerDay));
        Assert.Equal(60, BattleModeRules.ClockMinutes(assault, assault.PhaseTick + (sim.Calendar.TicksPerDay / Calendar.HoursPerDay), 0, sim.Calendar.TicksPerDay));

        // A raid on the city during the campaign: in its threat it is the second theatre; deployed, it is shown and the assault is the second.
        sim.Enqueue(new DevTestRaidCommand(4, "auto", Ram: false)); // a camp on the map sends no raid of its own
        Step(sim);
        Assert.Single(world.Factions.Parties, p => p.Kind == PartyKind.Raid);
        StepUntil(sim, () => BattleRules.CityTheatre(world) is not null, 2_000);
        BattleTheatre defence = Assert.IsType<BattleTheatre>(BattleRules.CityTheatre(world));
        Assert.Same(defence, BattleModeRules.Other(world, assault));
        if (defence.Phase == BattlePhase.Threat)
        {
            // A warning longer than the deployment's lead: the storm stays shown, the defence waits on its card with «К обороне».
            Assert.Same(assault, BattleModeRules.Shown(world));
            sim.Enqueue(new PrepareBattleCommand());
            Step(sim);
        }

        // Step 4, wave 4.3 (CUT-20): four raiders are a small raid — the storm stays shown until the player expands the defence with «К бою».
        Assert.Equal(BattlePhase.Deploy, defence.Phase);
        Assert.Equal(BattleScale.Small, defence.Scale);
        Assert.Same(assault, BattleModeRules.Shown(world));
        Assert.Same(defence, BattleModeRules.Shown(world, expanded: defence.Id));
        Assert.Same(defence, BattleModeRules.Shown(world, dismissed: assault.Id, expanded: defence.Id));
        Assert.Same(assault, BattleModeRules.Other(world, defence));
        Assert.False(BattleModeRules.MayLeave(defence));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-02")]
    public void TheSquadPanelOrdersTheSquadsOfTheSelectionWithTheTargetsTheyTake()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 6);
        GameWorld world = sim.World!;
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.TheatreOfParty(world, party.Id));

        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsIn(world, theatre);
        Assert.NotEmpty(squads);
        Assert.All(squads, s => Assert.Equal((FactionIds.Player, party.Id), (s.Faction, s.Party)));
        SquadRecord first = squads[0];
        Assert.Equal([first.Id], BattleOrders.SquadsOf(world, first.Members).Select(s => s.Id));
        Assert.Equal(first.Members.Count, BattleOrders.Alive(sim, first));
        Assert.True(BattleOrders.Strength(sim, first) > 0);

        // «Держать» where the leader stands, «Отступить» to the rally point; an assault has no wall of ours to take.
        (SquadOrderCommand? hold, string? none) = BattleOrders.Order(sim, first, SquadOrderKind.Hold, theatre);
        Assert.Equal((SquadOrderKind.Hold, -1, (string?)null), (hold!.Order, hold.Tile, none));
        (SquadOrderCommand? wall, string? noWall) = BattleOrders.Order(sim, first, SquadOrderKind.TakeWall, theatre);
        Assert.Null(wall);
        Assert.Equal(BattleOrders.NoWall, noWall);

        // «Атака» and «Обход» take the nearest squad of the camp's garrison.
        sim.Enqueue(new CampaignOrderCommand(CampaignRules.AssaultOrder, -1));
        Step(sim, 30);
        (SquadOrderCommand? attack, string? refused) = BattleOrders.Order(sim, BattleOrders.SquadsIn(world, theatre)[0], SquadOrderKind.Attack, theatre);
        Assert.Null(refused);
        Assert.True(Squads.TryGetById(world, attack!.Target, out SquadRecord enemy) && enemy.Faction == camp.Faction);
        Assert.Equal(attack.Target, BattleOrders.Order(sim, BattleOrders.SquadsIn(world, theatre)[0], SquadOrderKind.Flank, theatre).Command!.Target);
        sim.Enqueue(attack);
        Step(sim);
        Assert.True(Squads.TryGetById(world, attack.Squad, out SquadRecord ordered));
        Assert.Equal(SquadOrderKind.Attack, ordered.Order.Kind);

        (long ours, long theirs) = BattleOrders.Sides(sim, theatre);
        Assert.True(ours > 0 && theirs > 0, $"{ours} against {theirs}");
        Assert.True(BattleOrders.RearGuard(sim, theatre) >= 0);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheStrengthInWordsFollowsTheEstimatesThresholds()
    {
        (Simulation sim, _, _, _) = CampaignTestWorld.NewGame(guards: 1);
        Core.Content.CampaignEstimateDef rules = sim.Content.Campaign.Estimate!;
        Assert.Equal(StrengthBand.Advantage, BattleOrders.BandOf(sim.Content, 5, 0));
        Assert.Equal(StrengthBand.Advantage, BattleOrders.BandOf(sim.Content, rules.AdvantagePermille, 1000));
        Assert.Equal(StrengthBand.Even, BattleOrders.BandOf(sim.Content, rules.EvenPermille, 1000));
        Assert.Equal(StrengthBand.Risky, BattleOrders.BandOf(sim.Content, rules.RiskyPermille, 1000));
        Assert.Equal(StrengthBand.Hopeless, BattleOrders.BandOf(sim.Content, 0, 1000));
        Assert.Equal("ui.squad.morale.wavering", BattleOrders.MoraleKey(MoraleState.Wavering));
        Assert.Equal("ui.squad.order.take_wall", BattleOrders.OrderKey(SquadOrderKind.TakeWall));
        Assert.Equal("ui.squad.role.militia", BattleOrders.RoleKey(SquadType.Militia));
    }

    // 04 §B13 «[||][x½][x1][x2]»: the pause, ×0,5 (×1 at half the real time), ×1, ×2; a step lifts the pause and stays among the three.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheBattlesPacesAreThePauseHalfOneAndTwo()
    {
        Assert.Equal(InputRules.BattlePause, InputRules.BattlePaceOf(paused: true, GameSpeed.X2, half: true));
        Assert.Equal(InputRules.BattleHalf, InputRules.BattlePaceOf(paused: false, GameSpeed.X1, half: true));
        Assert.Equal(InputRules.BattleHalf + 1, InputRules.BattlePaceOf(paused: false, GameSpeed.X1, half: false));
        Assert.Equal(InputRules.BattleHalf + 2, InputRules.BattlePaceOf(paused: false, GameSpeed.X4, half: false));
        Assert.Equal((false, GameSpeed.X1, true), InputRules.BattlePace(InputRules.BattleHalf));
        Assert.Equal((false, GameSpeed.X2, false), InputRules.BattlePace(InputRules.BattleHalf + 2));
        Assert.Equal((false, GameSpeed.X1, false), InputRules.BattlePace(99));
        Assert.Equal(InputRules.BattleHalf, InputRules.StepBattlePace(InputRules.BattleHalf + 1, -1));
        Assert.Equal(InputRules.BattleHalf, InputRules.StepBattlePace(InputRules.BattleHalf, -1));
        Assert.Equal(InputRules.BattlePaceCount - 1, InputRules.StepBattlePace(InputRules.BattlePaceCount - 1, +1));
        Assert.Equal(InputRules.BattleHalf + 1, InputRules.StepBattlePace(InputRules.BattlePause, -1));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheGeneralsWindowsAimAtTheNearestCampAndFindItsMarker()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 2);
        Assert.True(CampaignTargets.IsAttackable(sim, camp.Id));
        Assert.False(CampaignTargets.IsAttackable(sim, 0));
        Assert.Equal(0, CampaignTargets.RetaliationOf(sim));
        Assert.Equal(CampaignTargets.NearestCamp(sim), CampaignTargets.DefaultTarget(sim));
        Assert.NotEqual(0, CampaignTargets.DefaultTarget(sim));
        Assert.Equal(camp.Id, CampaignTargets.SettlementNear(sim, camp.X + 1, camp.Y - 1, 2));
        Assert.Equal(0, CampaignTargets.SettlementNear(sim, camp.X + 40, camp.Y + 40, 2));
    }
}
