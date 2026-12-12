using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Travel;
using static Core.Tests.War.CampaignTestWorld;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.Travel;

/// <summary>
/// The armies of the world map (step 4, wave 4.9, A3-17, UX-28): the hero's travel, the player's campaign off the map and the columns of the
/// raids are read at their share of the time, on their route, without touching the state.
/// </summary>
public sealed class MapArmiesTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void NothingTravellingGivesNoArmies()
    {
        (Simulation sim, _, _) = TravelTestWorld.NewTown();
        Assert.Empty(MapArmies.Of(sim));
        Assert.Empty(MapArmies.OffMapMembers(sim));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void TheHeroOnATravelMovesAlongItsRouteFromItsStartToItsTarget()
    {
        (Simulation sim, EntityId farmer, _) = TravelTestWorld.NewTown();
        TravelRecord travel = TravelTestWorld.Start(sim, TravelTestWorld.Target(sim), farmer);
        MapArmy first = Assert.Single(MapArmies.Of(sim));
        Assert.Equal(MapArmyKind.Hero, first.Kind);
        Assert.Equal(2, first.Fighters);
        Assert.Equal(travel.StartTile, first.FromTile);
        Assert.Equal(travel.TargetTile, first.ToTile);
        Assert.Equal(travel.Route, first.Route);
        Assert.Contains(farmer, MapArmies.OffMapMembers(sim));
        Assert.Contains(sim.World!.HeroEntity, MapArmies.OffMapMembers(sim));

        long whole = travel.ArriveTick - travel.StartTick;
        sim.Step((int)(whole / 2));
        MapArmy half = Assert.Single(MapArmies.Of(sim));
        Assert.InRange(half.ProgressPermille, 450, 550);
        Assert.NotEqual(first.Tile, half.Tile);
        Assert.NotEqual(travel.TargetTile, half.Tile);
        Assert.InRange(half.TicksLeft, whole / 2 - 2, whole / 2 + 2);
        Assert.Equal(half.Tile, half.Remaining(sim.World!.Size)[0]);
        Assert.Equal(travel.TargetTile, half.Remaining(sim.World.Size)[^1]);
        Assert.True(half.Remaining(sim.World.Size).Count < first.Remaining(sim.World.Size).Count || first.Route.Count <= 2);

        // Reading changes nothing.
        SubsystemHashes before = sim.ComputeHashes();
        _ = MapArmies.Of(sim);
        Assert.Null(before.FindFirstMismatch(sim.ComputeHashes()));

        sim.Step((int)whole);
        Assert.Empty(MapArmies.Of(sim));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheCampaignOnItsTripOutIsAnArmyWithItsFightersUntilItIsBackOnTheMap()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 6, archers: 2);
        Start(sim, camp.Id);
        Assert.Empty(MapArmies.Of(sim)); // the muster is on the map
        StepUntil(sim, CampaignPhase.March);
        sim.Step(20);
        PartyRecord party = Party(sim);
        Assert.True(CampaignRules.IsOffMap(sim, party));
        MapArmy army = Assert.Single(MapArmies.Of(sim));
        Assert.Equal(MapArmyKind.Campaign, army.Kind);
        Assert.False(army.Homeward);
        Assert.Equal(soldiers.Count + 1, army.Fighters); // the soldiers and the hero who leads them
        Assert.Equal(party.EntryTile, army.ToTile);
        Assert.InRange(army.ProgressPermille, 1, 999);
        Assert.NotEmpty(army.Members);
        Assert.Contains(sim.World!.HeroEntity, MapArmies.OffMapMembers(sim));

        MapArmy before = army;
        sim.Step(40);
        MapArmy later = Assert.Single(MapArmies.Of(sim));
        Assert.True(later.ProgressPermille > before.ProgressPermille);
        Assert.True(later.TicksLeft < before.TicksLeft);

        StepUntil(sim, CampaignPhase.Camp, 6000);
        Assert.Empty(MapArmies.Of(sim));
        Assert.Empty(MapArmies.OffMapMembers(sim));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheCampaignOnItsWayHomeIsAnArmyMarkedHomeward()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 6, archers: 2);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.March);
        sim.Step(20);
        Order(sim, CampaignRules.WithdrawOrder);
        sim.Step(2);
        PartyRecord party = Party(sim);
        Assert.Equal(CampaignPhase.Withdraw, party.Phase);
        Assert.True(CampaignRules.IsOffMap(sim, party));
        MapArmy army = Assert.Single(MapArmies.Of(sim));
        Assert.True(army.Homeward);
        Assert.Equal(MapArmyKind.Campaign, army.Kind);
        Assert.Equal(party.EntryTile, army.ToTile);
    }

    [Fact]
    [Trait("Req", "FR-RAID-01")]
    public void AColumnMarchingOnTheSettlementIsAnEnemyArmyOnItsWayFromItsCamp()
    {
        (Simulation sim, _) = Core.Tests.War.RaidTestWorld.NewTown(villagers: 0);
        Core.Tests.War.RaidTestWorld.EndGrace(sim);
        Core.Tests.War.RaidTestWorld.ForceRaid(sim);
        Core.Tests.War.RaidTestWorld.StepUntil(sim, PartyState.Marching);
        sim.Step(5);
        PartyRecord raid = Core.Tests.War.RaidTestWorld.Party(sim);
        MapArmy column = Assert.Single(MapArmies.Of(sim), a => a.Kind == MapArmyKind.Enemy);
        Assert.Equal(raid.Composition.Sum(c => c.Count), column.Fighters);
        Assert.Equal(raid.EntryTile, column.ToTile);
        Assert.Equal(raid.Faction, column.Faction);
        Assert.Empty(column.Members);
        Assert.InRange(column.ProgressPermille, 0, 1000);
    }
}
