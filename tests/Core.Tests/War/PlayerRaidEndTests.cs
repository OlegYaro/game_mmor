using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Travel;
using static Core.Tests.War.PlayerRaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The player's own raid never hangs (AE1, correctness audit C-4, P-126): it does not set out without a fighter, the hero
/// left alone away from the camp ends it, archers do not hold the plunder up, a camp without a hall ends a destruction, and
/// a raid that gets nowhere times out. Each end frees the travel (<see cref="TravelRefusal.OwnRaid"/>).
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class PlayerRaidEndTests
{
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ARaidOfTheHeroAloneDoesNotSetOut()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Assert.Equal(PlayerRaidRules.NoFighters, PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Plunder));
        Aim(sim, camp.Id, "plunder");
        Assert.False(PlayerRaidRules.HasParty(world));
        CombatEvent refused = world.CombatEvents[^1];
        Assert.Equal((CombatEventKind.CommandRejected, SetRaidModeCommand.KindName, PlayerRaidRules.NoFighters), (refused.Kind, refused.Name, refused.Reason));

        Followers(sim, 1);
        Assert.Equal(1, PlayerRaidRules.CountFollowers(sim, world));
        Assert.Null(PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Plunder));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheHeroLeftAloneAwayFromTheCampEndsTheRaidAsBeatenAfterAnHour()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 20);
        KillGarrison(sim, camp.Id);
        List<EntityId> guards = Followers(sim, 1);
        Aim(sim, camp.Id, "plunder");
        CombatTestWorld.StepUntil(sim, () => PlayerRaidRules.TryGetParty(world, out PartyRecord p) && p.State == PartyState.Engaged, 20);

        // The only fighter falls; the hero stays 20 tiles off (out of the plunder's reach, within the assault radius).
        sim.Enqueue(new DevKillCommand(guards[0]));
        (int x, int y) = InFront(sim, camp, 20);
        CombatTestWorld.Put(sim, world.HeroEntity, x, y);
        sim.Step();
        long alone = sim.Tick;
        Assert.True(PlayerRaidRules.TryGetParty(world, out PartyRecord waiting));
        Assert.NotEqual(FactionTable.Never, waiting.WarnTick);
        Assert.Equal(TravelRefusal.OwnRaid, TravelRules.Plan(sim, x, y, []).Refusal);

        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        CombatTestWorld.StepUntil(sim, () => !PlayerRaidRules.HasParty(world), (int)hour + 5);
        Assert.InRange(sim.Tick - alone, hour - 1, hour + 1);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlayerRaidRules.Beaten);
        Assert.NotEqual(TravelRefusal.OwnRaid, TravelRules.Plan(sim, x, y, []).Refusal);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheHeroAloneAtTheCampKeepsTheRaidGoingAndTheWaitStartsOver()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 20);
        KillGarrison(sim, camp.Id);
        List<EntityId> guards = Followers(sim, 1);
        Aim(sim, camp.Id, "destroy");
        CombatTestWorld.StepUntil(sim, () => PlayerRaidRules.TryGetParty(world, out PartyRecord p) && p.State == PartyState.Engaged, 20);
        sim.Enqueue(new DevKillCommand(guards[0]));
        sim.Step();
        Assert.True(PlayerRaidRules.TryGetParty(world, out PartyRecord waiting));
        Assert.NotEqual(FactionTable.Never, waiting.WarnTick);

        // Back at the camp: no wait.
        (int x, int y) = InFront(sim, camp, 10);
        CombatTestWorld.Put(sim, world.HeroEntity, x, y);
        sim.Step();
        Assert.True(PlayerRaidRules.TryGetParty(world, out PartyRecord near));
        Assert.Equal(FactionTable.Never, near.WarnTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-10")]
    public void ArchersOfTheGarrisonDoNotHoldThePlunderUp()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 11);
        List<EntityId> archers = [];
        foreach (EntityId fighter in Garrison(sim, camp.Id))
        {
            if (sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit).IsRanged)
            {
                archers.Add(fighter);
            }
            else
            {
                sim.Enqueue(new DevKillCommand(fighter));
            }
        }

        Assert.NotEmpty(archers);
        sim.Step();
        Followers(sim, 1);
        Aim(sim, camp.Id, "plunder");
        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.PlunderStarted), 50);
        Assert.Contains(archers, a => CombatRules.IsAlive(sim, a)); // the plunder runs with the archers alive
        Assert.NotEqual(FactionTable.Never, Record(sim, camp.Id).PlunderEndTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-10")]
    public void ADestructionOfACampWithoutAHallEnds()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 11);
        KillGarrison(sim, camp.Id);

        // The tent did not stand: no hall on the map.
        EntityId hall = PlunderRules.HallOf(sim, world, camp.Id);
        Building b = world.Buildings.Get(hall);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        for (int ty = b.Y; ty < b.Y + height; ty++)
        {
            for (int tx = b.X; tx < b.X + width; tx++)
            {
                world.Tiles.Release(tx, ty, hall);
            }
        }

        sim.Entities.Destroy(hall);
        Assert.Equal(EntityId.None, PlunderRules.HallOf(sim, world, camp.Id));

        Followers(sim, 1);
        Aim(sim, camp.Id, "destroy");
        sim.Step();
        Assert.False(PlayerRaidRules.HasParty(world));
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlayerRaidRules.NoHall);
        Assert.Equal(AssaultMode.None, Record(sim, camp.Id).AssaultMode);
        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        Assert.NotEqual(TravelRefusal.OwnRaid, TravelRules.Plan(sim, hx, hy, []).Refusal);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ARaidThatGetsNowhereTimesOut()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 20);
        KillGarrison(sim, camp.Id);
        List<EntityId> guards = Followers(sim, 1);
        Aim(sim, camp.Id, "plunder");
        CombatTestWorld.StepUntil(sim, () => PlayerRaidRules.TryGetParty(world, out PartyRecord p) && p.State == PartyState.Engaged, 20);
        Assert.True(PlayerRaidRules.TryGetParty(world, out PartyRecord party));

        // The guard holds where the player put it, out of the plunder's reach, and so does the hero: the plunder never starts.
        (int x, int y) = InFront(sim, camp, 20);
        CombatTestWorld.Put(sim, guards[0], x, y);
        sim.Enqueue(new CommandHoldCommand(new UnitSelection(guards)));
        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        long limit = sim.Content.Factions.PlayerRaidMaxEngagedHours * hour;
        CombatTestWorld.StepUntil(sim, () => !PlayerRaidRules.HasParty(world), (int)limit + 5);
        Assert.InRange(sim.Tick - party.ArriveTick, limit, limit + 2);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlayerRaidRules.TimedOut);
        Assert.Equal(FactionTable.Never, Record(sim, camp.Id).PlunderEndTick);
        Assert.NotEqual(TravelRefusal.OwnRaid, TravelRules.Plan(sim, x, y, []).Refusal);
    }
}
