using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.War;
using Game.Cinema;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Cinema;

/// <summary>
/// What the director reads (ADR 0019) on real simulations: the first dawn of a new game only, a raid announced with its side and
/// arrival and then on the map at its entry, the fallen named at the victory, a new era, the first fire; each once, and a
/// replaced simulation starts quiet.
/// </summary>
public sealed class MomentWatcherTests
{
    private static List<Moment> Collect(MomentWatcher watcher, Simulation sim)
    {
        var found = new List<Moment>();
        watcher.Collect(sim, found);
        return found;
    }

    [Fact]
    public void ANewGameDawnsOnceAndALaterLookIsQuiet()
    {
        Simulation sim = NewGame();
        var watcher = new MomentWatcher();

        Moment dawn = Assert.Single(Collect(watcher, sim));
        Assert.Equal(MomentKind.FirstDawn, dawn.Kind);
        Assert.Equal((sim.World!.Map.Start.X, sim.World.Map.Start.Y), (dawn.X, dawn.Y));
        sim.Step();
        Assert.Empty(Collect(watcher, sim));

        // A game already running (a load) has no dawn.
        Simulation later = NewGame();
        later.Step(5);
        Assert.Empty(Collect(new MomentWatcher(), later));
    }

    // Wave 1a (critic K1): the rumour comes once a raid's earliest arrival is within the window — days before the messenger —
    // once per raid, not on the first look (a load), and never with the rumour switched off.
    [Fact]
    public void TheRumourOfARaidComesOnceDaysAheadAndBeforeTheMessenger()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        GameWorld world = sim.World!;
        world.Factions.GraceUntilTick = sim.Tick + (3 * sim.Calendar.TicksPerDay); // the raid is days away
        // Thirty-six hours of anger after the grace decide the raid (the threshold of the cycle set by hand).
        int orc = world.Factions.StatesList.FindIndex(st => st.Faction == RaidTestWorld.Orc);
        long gain = RaidDecision.AngerGain(sim.Content, RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Orc), RaidDecision.GoodsWealth(sim),
            sim.Content.Raids.DifficultyOf(sim.Difficulty).IntervalPermille);
        world.Factions.StatesList[orc] = world.Factions.StatesList[orc] with { Anger = 0, CycleThreshold = (int)(gain * 36) };
        long window = 2 * sim.Calendar.TicksPerDay;
        var watcher = new MomentWatcher { RumourTicks = window };
        var silent = new MomentWatcher();
        Collect(watcher, sim);
        Collect(silent, sim);

        var found = new List<Moment>();
        var none = new List<Moment>();
        int hour = (int)(sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        for (int i = 0; i < 6 * 24 && !found.Any(m => m.Kind == MomentKind.RaidWarning); i++)
        {
            sim.Step(hour);
            watcher.Collect(sim, found);
            silent.Collect(sim, none);
        }

        Moment rumour = Assert.Single(found, m => m.Kind == MomentKind.RaidRumour);
        Assert.Equal("orc", rumour.Faction);
        Assert.True(rumour.AtTick - rumour.Tick <= window);
        Moment warning = Assert.Single(found, m => m.Kind == MomentKind.RaidWarning);
        Assert.True(warning.Tick - rumour.Tick >= sim.Calendar.TicksPerDay / 2, $"the rumour came only {warning.Tick - rumour.Tick} ticks before the messenger");
        Assert.True(rumour.AtTick <= warning.AtTick);
        Assert.DoesNotContain(none, m => m.Kind == MomentKind.RaidRumour);

        // A load inside the window is no news.
        Simulation loaded = Simulation.Restore(sim.Content, sim.CaptureState());
        var fresh = new MomentWatcher { RumourTicks = window };
        Collect(fresh, loaded);
        loaded.Step(hour);
        Assert.DoesNotContain(Collect(fresh, loaded), m => m.Kind == MomentKind.RaidRumour);
    }

    [Fact]
    public void ARaidIsAnnouncedFromItsSideThenComesOutAtItsEntry()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(guards: 1);
        RaidTestWorld.EndGrace(sim);
        var watcher = new MomentWatcher();
        Collect(watcher, sim);
        PartyRecord party = RaidTestWorld.ForceRaid(sim);
        var found = new List<Moment>();
        while (sim.Tick <= party.WarnTick)
        {
            sim.Step();
            watcher.Collect(sim, found);
        }

        Moment warning = Assert.Single(found, m => m.Kind == MomentKind.RaidWarning);
        Assert.Equal(RaidParty.DirectionFromCenter(sim, sim.World!, party.EntryTile), warning.Direction);
        Assert.Equal(party.ArriveTick, warning.AtTick);
        Assert.Equal("orc", warning.Faction);
        Assert.False(string.IsNullOrEmpty(warning.Watchman));

        // Wave 2: the letter names the force of the party, unit by unit, and the habit it was seen with.
        Assert.Equal(party.Composition.Select(c => $"{c.Count}*unit.{sim.Content.Get(c.Unit).Id}.name"), warning.Force);
        Assert.Equal(RaidHabits.NameOf(sim.World!.Factions.Parties[0].Habit), warning.Habit);

        RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        watcher.Collect(sim, found);
        Moment arrived = Assert.Single(found, m => m.Kind == MomentKind.RaidArrived);
        int size = sim.World!.Size;
        Assert.Equal((party.EntryTile % size, party.EntryTile / size), (arrived.X, arrived.Y));
        Assert.Single(found, m => m.Kind == MomentKind.RaidWarning);
    }

    [Fact]
    public void TheFallenOfARaidAreNamedAtItsEndAndForgottenAfter()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        var watcher = new MomentWatcher();
        Collect(watcher, sim);

        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidWarning, RaidTestWorld.Orc, 0, string.Empty, 0, 0, CompassDirection.West, sim.Tick + 100);
        world.AddCombatEvent(sim.Tick, CombatEventKind.ResidentKilled, new EntityId(7, 1), EntityId.None, "Ann", string.Empty, 3, 4);
        world.AddCombatEvent(sim.Tick, CombatEventKind.GateBroken, EntityId.None, EntityId.None, string.Empty, string.Empty, 5, 6);
        sim.Step();
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidDefeated, RaidTestWorld.Orc, 0, string.Empty, 0, 0, default, sim.Tick);
        sim.Step();

        List<Moment> found = Collect(watcher, sim);
        Assert.Equal(["Ann"], Assert.Single(found, m => m.Kind == MomentKind.RaidDefeated).Fallen);
        Assert.Equal((3, 4), Assert.Single(found, m => m.Kind == MomentKind.ResidentKilled) is var k ? (k.X, k.Y) : default);
        Assert.Equal((5, 6), Assert.Single(found, m => m.Kind == MomentKind.GateBroken) is var g ? (g.X, g.Y) : default);
        Assert.Equal(CompassDirection.West, Assert.Single(found, m => m.Kind == MomentKind.RaidWarning).Direction);

        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRetreated, RaidTestWorld.Orc, 0, string.Empty, 0, 4, default, sim.Tick);
        sim.Step();
        Moment retreat = Assert.Single(Collect(watcher, sim));
        Assert.Empty(retreat.Fallen);
        Assert.Equal(4, retreat.Amount);
    }

    [Fact]
    public void ANewEraAndTheFirstFireAreReportedOnce()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        var watcher = new MomentWatcher();
        Collect(watcher, sim);

        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire");
        Order(sim, new PlaceBuildingCommand("campfire", x, y));
        var found = new List<Moment>();
        for (int i = 0; i < 5000 && !found.Any(m => m.Kind == MomentKind.FireLit); i++)
        {
            sim.Step();
            watcher.Collect(sim, found);
        }

        Moment fire = Assert.Single(found, m => m.Kind == MomentKind.FireLit);
        Assert.InRange(fire.X, x, x + 2);
        Assert.InRange(fire.Y, y, y + 2);

        Core.Content.EraDef village = sim.Content.Eras.Single(e => e.Id == "village");
        Assert.True(sim.Content.TryGetId(village.Id, out Core.Content.DefId villageId));
        world.ReachedEra = villageId;
        sim.Step();
        found = Collect(watcher, sim);
        Assert.Equal("village", Assert.Single(found, m => m.Kind == MomentKind.EraReached).EraId);
        sim.Step();
        Assert.DoesNotContain(Collect(watcher, sim), m => m.Kind is MomentKind.EraReached or MomentKind.FireLit);
    }

    [Fact]
    public void AReplacedSimulationStartsQuietEvenWithOldEventsInItsLogs()
    {
        Simulation first = NewGame();
        Simulation second = NewGame();
        second.Step(3);
        second.World!.AddCombatEvent(second.Tick, CombatEventKind.GateBroken, EntityId.None, EntityId.None, string.Empty, string.Empty, 1, 1);
        var watcher = new MomentWatcher();
        Collect(watcher, first);

        Assert.Empty(Collect(watcher, second));
        second.Step();
        Assert.Empty(Collect(watcher, second));
    }
}
