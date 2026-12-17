using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Replay;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Replay;

/// <summary>
/// M4 acceptance (ADR 0014 ж, slice C6; FR-WAR-05, 09, 10, FR-FAC-04, NFR-04): the <c>scenario_m4</c> replay matches its
/// golden hashes; a raid is beaten, the hero with eight fighters plunders the orc camp for exactly four hours (−50) and
/// destroys it (−80), the retaliation comes 3–7 days later and is beaten as well; a save in the middle of the assault on
/// the camp goes on like the uninterrupted run. The golden is written like the others (<c>UPDATE_GOLDEN=1</c>,
/// <see cref="GoldenFiles"/>); it is a long run, so it is in the <c>Simulation</c> category.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
[Trait("Category", "Simulation")]
public sealed class M4ScenarioTests(ITestOutputHelper output)
{
    private const string Name = "scenario_m4";

    private static readonly Lazy<ReplayGolden> _golden = new(() =>
    {
        if (GoldenFiles.Updating)
        {
            ReplayFile generated = M4Scenario.Record();
            GoldenFiles.WriteText(Name + ".json", generated.ToJson());
            GoldenFiles.WriteText(Name + ".hashes.txt", GoldenFiles.RunDense(generated).Sample(500).ToText());
        }

        return new ReplayGolden(ReplayFile.Parse(GoldenFiles.ReadText(Name + ".json")), HashTrace.Parse(GoldenFiles.ReadText(Name + ".hashes.txt")));
    });

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "NFR-04")]
    public void TheRaidIsBeatenTheCampPlunderedAndDestroyedAndTheRetaliationBeaten()
    {
        ReplayGolden golden = _golden.Value;
        Assert.Equal(M4Scenario.Options, golden.Replay.NewGame);
        Assert.InRange(golden.Replay.EndTick, 1, M4Scenario.TickBudget);
        Assert.Single(golden.Replay.Commands, c => c.Command is DevForceRaidCommand);
        Assert.Equal(2, golden.Replay.Commands.Count(c => c.Command is CampaignSetCommand { HeroRaid: true }));

        ReplayPlayer player = ReplayPlayer.Start(golden.Replay, SimTestData.Real);
        var events = new List<FactionEvent>();
        var combat = new List<CombatEvent>();
        int mostInParty = 0;
        PartyRecord? retaliation = null;
        while (!player.IsFinished)
        {
            player.Step();
            Simulation current = player.Simulation;
            GameWorld w = current.World!;
            events.AddRange(w.FactionEvents.Where(e => e.Tick == current.Tick));
            combat.AddRange(w.CombatEvents.Where(e => e.Tick == current.Tick));
            mostInParty = Math.Max(mostInParty, PlayerRaidRules.Members(w).Count);
            retaliation ??= w.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Retaliation);
        }

        ReplayDivergence? divergence = ReplayComparer.FindFirstDivergence(golden.Expected, player.Hashes);
        Assert.True(divergence is null, divergence?.Describe()
            + $" If the change is intended, regenerate goldens with {GoldenFiles.UpdateVariable}=1 tools/test.sh and review the diff.");

        Simulation sim = player.Simulation;
        string Line(FactionEventKind kind) => string.Join(", ", events.Where(e => e.Kind == kind).Select(e => $"{e.Tick}:{e.Reason}{e.Total}"));
        output.WriteLine($"{Name}: {golden.Replay.EndTick} ticks; arrived {Line(FactionEventKind.RaidArrived)}; defeated {Line(FactionEventKind.RaidDefeated)}; "
            + $"retreated {Line(FactionEventKind.RaidRetreated)}; raid {Line(FactionEventKind.PlayerRaidStarted)}; plunder {Line(FactionEventKind.PlunderStarted)} → "
            + $"{Line(FactionEventKind.SettlementPlundered)}; destroyed {Line(FactionEventKind.SettlementDestroyed)}; ended {Line(FactionEventKind.PlayerRaidEnded)}; "
            + $"{combat.Count(e => e.Kind == CombatEventKind.EnemyKilled)} enemies and {combat.Count(e => e.Kind == CombatEventKind.ResidentKilled)} residents killed, "
            + $"hero down {combat.Count(e => e.Kind == CombatEventKind.HeroDowned)} times; {mostInParty} in the hero's party at most");

        // The first raid is beaten before the hero sets out.
        FactionEvent setOut = events.First(e => e.Kind == FactionEventKind.PlayerRaidStarted);
        FactionEvent firstEnd = events.First(e => e.Kind is FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated);
        Assert.True(firstEnd.Tick < setOut.Tick);
        Assert.Equal(M4Scenario.RaidFighters + 1, mostInParty);

        // The plunder takes exactly four hours, then the hall falls.
        FactionEvent plunderStart = Assert.Single(events, e => e.Kind == FactionEventKind.PlunderStarted);
        FactionEvent plundered = Assert.Single(events, e => e.Kind == FactionEventKind.SettlementPlundered);
        Assert.Equal(plunderStart.Tick + 1500, plundered.Tick);
        FactionEvent destroyed = Assert.Single(events, e => e.Kind == FactionEventKind.SettlementDestroyed);
        Assert.True(destroyed.Tick > plundered.Tick);
        IReadOnlyList<RelationPart> reasons = RelationRules.Breakdown(sim, FactionIds.Player, M4Scenario.OrcFaction(sim));
        Assert.Contains(reasons, p => p.Reason == "raid_loot" && p.Delta == -50 && p.CreatedTick == plundered.Tick);
        Assert.Contains(reasons, p => p.Reason == "settlement_destroyed" && p.Delta == -80 && p.CreatedTick == destroyed.Tick);

        // The retaliation is planned 3–7 days after the destruction, comes and is beaten off.
        Assert.NotNull(retaliation);
        long day = sim.Calendar.TicksPerDay;
        Assert.InRange(retaliation!.DecisionTick - destroyed.Tick, 3 * day, 7 * day);
        FactionEvent retaliationEnd = events.Last(e => e.Kind is FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated);
        Assert.True(retaliationEnd.Tick > retaliation.DecisionTick);
        Assert.Contains(events, e => e.Kind == FactionEventKind.RetaliationWarning);
        Assert.DoesNotContain(sim.World!.Factions.Parties, p => p.Kind == PartyKind.Retaliation && p.State != PartyState.Returning);
        Assert.False(sim.World.Combat.Alarm.On);
        Assert.True(sim.World.Residents.Count > 0, "the village stands");
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-09")]
    public void ASaveInTheMiddleOfTheAssaultOnTheCampContinuesLikeTheUninterruptedRun()
    {
        ReplayFile replay = _golden.Value.Replay;
        ReplayPlayer reference = ReplayPlayer.Start(replay, SimTestData.Real);
        long engaged = -1;
        long plunder = -1;
        while (!reference.IsFinished)
        {
            reference.Step();
            GameWorld w = reference.Simulation.World!;
            if (engaged < 0 && PlayerRaidRules.TryGetParty(w, out PartyRecord p) && p.State == PartyState.Engaged)
            {
                engaged = reference.Simulation.Tick;
            }

            if (plunder < 0 && w.FactionEvents.Any(e => e.Kind == FactionEventKind.PlunderStarted))
            {
                plunder = reference.Simulation.Tick;
            }
        }

        Assert.True(engaged > 0 && plunder > engaged);
        foreach (long saveTick in new[] { engaged + 200, plunder + 700 })
        {
            ReplayPlayer before = ReplayPlayer.Start(replay, SimTestData.Real);
            before.RunTo(saveTick);
            byte[] bytes = SaveGame.ToBytes(before.Simulation);
            SaveLoadResult loaded = SaveGame.Read(bytes, SimTestData.Real);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Assert.Equal(bytes, SaveGame.ToBytes(loaded.Simulation!));
            var after = new ReplayPlayer(replay, loaded.Simulation!);
            after.RunToEnd();
            var combined = new HashTrace();
            combined.AddRange(before.Hashes);
            combined.AddRange(after.Hashes);
            Assert.Equal(replay.EndTick, combined.Count);
            ReplayDivergence? divergence = ReplayComparer.FindFirstDivergence(reference.Hashes, combined);
            Assert.True(divergence is null, $"save at {saveTick}: {divergence?.Describe()}");
        }
    }
}
