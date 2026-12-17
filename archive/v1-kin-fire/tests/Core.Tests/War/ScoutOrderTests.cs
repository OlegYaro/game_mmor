using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Jobs;
using Game.Ui;
using static Core.Tests.War.CaptiveTalkWorld;

namespace Core.Tests.War;

/// <summary>
/// «Вернуть» (concept rework step 3b, wave 3б.6, from A2-05; <see cref="ScoutOrderCommand"/> with <see cref="ScoutOrder.Recall"/>): a scout on a track
/// turns home now with what he read — on his way to the trail from where he is, while reading with the side of the last mark he read as a clue;
/// refused for nobody out, a look at a camp, one coming back already, an order the game does not know.
/// </summary>
public sealed class ScoutOrderTests
{
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void RecalledTheScoutTurnsHomeWithWhatHeReadAndARecallIsRefusedWithItsReason()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Sure(0), withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        JobTestWorld.SpawnIdle(sim, "farmer");
        SettlementRecord behind = AddCamp(sim, camp, -1000, 0, 1000, cunning: false);
        Investigation opened = Open(sim, camp, 1);
        Assert.True(opened.IsAlive(IndexOf(world, opened, behind)));

        // Nobody out: refused, with the event.
        Assert.Equal(Scouting.NoTrip, Scouting.WhyNotRecall(sim, EntityId.None));
        sim.Enqueue(new ScoutOrderCommand(EntityId.None, ScoutOrder.Recall));
        sim.Step();
        CombatEvent refused = world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected);
        Assert.Equal((ScoutOrderCommand.KindName, Scouting.NoTrip), (refused.Name, refused.Reason));

        // On his way to the trail: he turns back from where he is, nothing read, no clue.
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, Toward(sim, camp, 30), sim.Tick, RaidOutcome.Retreated, 2, 0);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip walking = Assert.Single(world.Scouting.Trips);
        Assert.Equal(ScoutMode.ToTrail, walking.Mode);
        Assert.Null(Scouting.WhyNotRecall(sim, walking.Scout));
        Assert.Null(TrackText.RecallRefusal(sim, walking.Scout, k => k));
        sim.Step((int)((walking.NextTick - sim.Tick) / 2));
        int clues = Now(world, opened.Id).Clues.Count;
        sim.Enqueue(new ScoutOrderCommand(walking.Scout, ScoutOrder.Recall));
        sim.Step();
        ScoutTrip back = Assert.Single(world.Scouting.Trips);
        Assert.Equal((ScoutMode.Returning, false), (back.Mode, back.Searching));
        Assert.Equal(Scouting.TrackRecalled, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
        Assert.Equal(clues, Now(world, opened.Id).Clues.Count);
        Assert.True(back.HomeTick > sim.Tick);

        // Coming back already: refused.
        Assert.Equal(Scouting.NotSearching, Scouting.WhyNotRecall(sim, back.Scout));
        Assert.Equal("ui.track.why." + Scouting.NotSearching, TrackText.RecallRefusal(sim, back.Scout, k => k));
        sim.Enqueue(new ScoutOrderCommand(back.Scout, ScoutOrder.Recall));
        sim.Step();
        Assert.Equal(Scouting.NotSearching, world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected).Reason);

        // Home, and out again: recalled while reading, the side of the mark he stands at crosses out the camp behind the town.
        StepUntil(sim, () => world.Scouting.IsDefault);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.Reading);
        ScoutTrip reading = Assert.Single(world.Scouting.Trips);
        sim.Enqueue(new ScoutOrderCommand(reading.Scout, ScoutOrder.Recall));
        sim.Step();
        Assert.Equal(ScoutMode.Returning, Assert.Single(world.Scouting.Trips).Mode);
        Investigation now = Now(world, opened.Id);
        Clue lost = now.Clues[^1];
        Assert.Equal((ClueKind.LostSector, ClueFrom.Scout), (lost.Kind, lost.From));
        Assert.False(now.IsAlive(IndexOf(world, now, behind)));
        Assert.True(now.IsAlive(IndexOf(world, now, camp)));

        // An order the game does not know is refused; a look at a camp is not on a track.
        sim.Enqueue(new ScoutOrderCommand(reading.Scout, (ScoutOrder)7));
        sim.Step();
        Assert.Equal(CaptiveRules.UnknownOrder, world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected).Reason);
        StepUntil(sim, () => world.Scouting.IsDefault);
        world.Scouting.Set(new ScoutTrip(reading.Scout, lodge, camp.Id, 0, sim.Tick, sim.Tick + 100, sim.Tick + 200, null));
        Assert.Equal(Scouting.LookTrip, Scouting.WhyNotRecall(sim, reading.Scout));
        Assert.Equal(ScoutOrderCommand.KindName, new ScoutOrderCommand(reading.Scout, ScoutOrder.Recall).Kind);
        Assert.Equal(TrackText.RecallReasons.Count, TrackText.RecallReasons.Distinct().Count());
    }
}
