using Core.Buildings;
using Core.Factions;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.War;
using Game.Sound;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Sound;

/// <summary>
/// The router of the sound (ADR 0017) on real simulations: event logs become cues once, a finished building and a rung alarm
/// are seen, a loaded game starts quiet, and the music mood follows the raid.
/// </summary>
public sealed class AudioRouterTests
{
    private static List<AudioCue> Collect(AudioRouter router, Simulation sim)
    {
        var cues = new List<AudioCue>();
        router.Collect(sim, cues);
        return cues;
    }

    [Fact]
    public void TheFirstLookIsQuietThenAPlacedBuildingIsHeardOnceAndItsCompletionAtItsPlace()
    {
        Simulation sim = NewGame();
        var router = new AudioRouter();
        Assert.Empty(Collect(router, sim));

        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire");
        Order(sim, new PlaceBuildingCommand("campfire", x, y));
        List<AudioCue> placed = Collect(router, sim);

        Assert.Contains(new AudioCue(AudioEventKeys.BuildingPlaced, x, y), placed);
        Assert.DoesNotContain(Collect(router, sim), c => c.Key == AudioEventKeys.BuildingPlaced);

        var done = new List<AudioCue>();
        for (int i = 0; i < 5000 && !done.Any(c => c.Key == AudioEventKeys.BuildingDone); i++)
        {
            sim.Step();
            router.Collect(sim, done);
        }

        AudioCue finished = Assert.Single(done, c => c.Key == AudioEventKeys.BuildingDone);
        Assert.True(finished.HasPlace);
        // The centre of the footprint, which starts at the ordered tile.
        Assert.InRange(finished.X, x, x + 2);
        Assert.InRange(finished.Y, y, y + 2);
    }

    [Fact]
    public void ARefusedOrderIsHeardAsARefusal()
    {
        Simulation sim = NewGame();
        var router = new AudioRouter();
        Collect(router, sim);

        // Off the map.
        BuildingEvent order = Order(sim, new PlaceBuildingCommand("campfire", -5, -5));

        Assert.NotEqual(BuildResult.Ok, order.Result);
        Assert.Contains(Collect(router, sim), c => c.Key == AudioEventKeys.BuildingRefused);
    }

    [Fact]
    public void TheBellRingsTheAlarmAndTheMusicTurnsToThreat()
    {
        Simulation sim = NewGame();
        var router = new AudioRouter();
        Collect(router, sim);
        Assert.Equal(MusicMood.Peace, MusicMoods.Of(sim, 0));

        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();

        Assert.Contains(Collect(router, sim), c => c.Key == AudioEventKeys.AlarmOn);
        Assert.Equal(MusicMood.Threat, MusicMoods.Of(sim, 0));
    }

    [Fact]
    public void ARaidIsAnnouncedWithTheHornThenComesAndTheMusicGoesToBattle()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(guards: 1);
        RaidTestWorld.EndGrace(sim);
        var router = new AudioRouter();
        Collect(router, sim);

        PartyRecord party = RaidTestWorld.ForceRaid(sim);
        var cues = new List<AudioCue>();
        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
            router.Collect(sim, cues);
        }

        sim.Step();
        router.Collect(sim, cues);
        Assert.Contains(cues, c => c.Key == AudioEventKeys.RaidWarning);
        Assert.Equal(MusicMood.Threat, MusicMoods.Of(sim, 0));

        RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        router.Collect(sim, cues);
        Assert.Contains(cues, c => c.Key == AudioEventKeys.RaidArrived);
        Assert.Equal(MusicMood.Battle, MusicMoods.Of(sim, 0));
        Assert.Equal(1, cues.Count(c => c.Key == AudioEventKeys.RaidWarning));
    }

    [Fact]
    public void AReplacedSimulationStartsQuietEvenWithOldEventsInItsLogs()
    {
        Simulation first = NewGame();
        Simulation second = NewGame();
        GiveCost(second, "campfire", 1);
        (int x, int y) = FindSpot(second, "campfire");
        Order(second, new PlaceBuildingCommand("campfire", x, y));
        var router = new AudioRouter();
        Collect(router, first);

        Assert.Empty(Collect(router, second));
        Assert.NotEmpty(second.World!.BuildingEvents);
    }

    [Fact]
    public void ANewcomerIsHeard()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        var router = new AudioRouter();
        Collect(router, sim);

        JobTestWorld.Spawn(sim, "farmer");
        sim.Step();

        Assert.Contains(Collect(router, sim), c => c.Key == AudioEventKeys.ResidentArrived);
    }

    [Fact]
    public void BlowsFromTheChannelOfHitsThudOrClangAndArrowsOfOneTickSoundAsAVolley()
    {
        Simulation sim = NewGame();
        var router = new AudioRouter();
        Collect(router, sim);
        int size = sim.World!.Size;
        int tile = (10 * size) + 12;
        var target = new Core.Entities.EntityId(5, 1);
        var striker = new Core.Entities.EntityId(6, 1);
        for (int i = 0; i < 4; i++)
        {
            sim.CombatFeed.Write(new Core.Combat.CombatHit(0, sim.Tick, Core.Combat.HitKind.Arrow, striker, target, default, 0, 4, 8, false, tile, tile + 3, 6));
        }

        sim.CombatFeed.Write(new Core.Combat.CombatHit(0, sim.Tick, Core.Combat.HitKind.Melee, striker, target, default, 11, 8, 12, false, tile, tile + 1, 0));
        sim.Step();
        List<AudioCue> cues = Collect(router, sim);

        AudioCue volley = Assert.Single(cues, c => c.Key is AudioEventKeys.Volley or AudioEventKeys.ArrowShot);
        Assert.Equal(new AudioCue(AudioEventKeys.Volley, 12, 10), volley);
        Assert.Contains(new AudioCue(AudioEventKeys.Hit, 13, 10), cues);

        // A parried blow (the lower quarter of the roll) clangs; one arrow alone is a single string.
        sim.CombatFeed.Write(new Core.Combat.CombatHit(0, sim.Tick, Core.Combat.HitKind.Melee, striker, target, default, 8, 8, 12, false, tile, tile + 1, 0));
        sim.CombatFeed.Write(new Core.Combat.CombatHit(0, sim.Tick, Core.Combat.HitKind.Arrow, striker, target, default, 0, 4, 8, false, tile, tile + 3, 6));
        sim.Step();
        cues = Collect(router, sim);
        Assert.Contains(new AudioCue(AudioEventKeys.Parry, 13, 10), cues);
        Assert.Contains(new AudioCue(AudioEventKeys.ArrowShot, 12, 10), cues);
        Assert.DoesNotContain(cues, c => c.Key == AudioEventKeys.Din);
    }

    [Fact]
    public void ADenseMeleeSoundsAsTheDinInsteadOfSingleBlows()
    {
        Simulation sim = NewGame();
        var router = new AudioRouter();
        Collect(router, sim);
        int tile = (10 * sim.World!.Size) + 12;
        var cues = new List<AudioCue>();
        for (int tick = 0; tick < 4; tick++)
        {
            for (int i = 0; i < 8; i++)
            {
                sim.CombatFeed.Write(new Core.Combat.CombatHit(0, sim.Tick, Core.Combat.HitKind.Melee, new Core.Entities.EntityId(6 + i, 1),
                    new Core.Entities.EntityId(30 + i, 1), default, 12, 8, 12, false, tile, tile + 1, 0));
            }

            sim.Step();
            cues.Clear();
            router.Collect(sim, cues);
        }

        Assert.True(router.BlowsPerSecond >= AudioRouter.DinBlowsPerSecond, $"{router.BlowsPerSecond} blows a second");
        Assert.Contains(cues, c => c.Key == AudioEventKeys.Din);
        Assert.DoesNotContain(cues, c => c.Key is AudioEventKeys.Hit or AudioEventKeys.Parry);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(12, 4)]
    [InlineData(19, 5)]
    [InlineData(20, 0)]
    public void MoreSingleBlowsSoundAsTheFightThickensUntilTheDin(int blowsPerSecond, int sounded) =>
        Assert.Equal(sounded, AudioRouter.BlowsPerCall(blowsPerSecond));

    [Theory]
    [InlineData(true, true, 5.0, MusicMood.Battle)]
    [InlineData(false, true, 5.0, MusicMood.Threat)]
    [InlineData(false, false, 5.0, MusicMood.Triumph)]
    [InlineData(false, false, 0.0, MusicMood.Peace)]
    public void TheMoodPutsTheFightFirstThenTheThreatThenTheTriumph(bool battle, bool threat, double triumph, MusicMood mood) =>
        Assert.Equal(mood, MusicMoods.Decide(battle, threat, triumph));
}
