using System.Collections.Concurrent;
using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Concept rework step 3b, wave 3б.7 (A2-26): the ladder of threats in the bots' games. <c>design</c> and <c>novice_hints</c> play the map 512 for 30
/// days on the gauge's four seeds; no raid the camps decide brings a siege engine before the player's town, and every raid's step is one the
/// era has reached. The novice's first four attacks (repelled or not) are written to the output: the idea's aim of three of four is a measure,
/// not a bound ([предложение], P-312).
/// </summary>
[Trait("Category", "Simulation")]
public sealed class RaidLadderSimulationTests(ITestOutputHelper output)
{
    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];
    private static readonly string[] _bots = ["design", "novice_hints"];

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void NoRaidBringsAnEngineBeforeTheTownAndEveryStepFitsTheEra()
    {
        ContentCatalog content = SimTestData.Real;
        int town = content.Get<EraDef>(content.TryGetId("town", out DefId id) ? id : throw new KeyNotFoundException("town")).Order;
        var jobs = _bots.SelectMany(name => _seeds.Select(seed => (Entry: StrategyCatalog.All.Single(e => e.Name == name), Seed: seed))).ToList();
        var warnings = new ConcurrentBag<Warned>();
        var firstFour = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, job =>
        {
            long last = 0;
            AuditRun run = StrategyRunner.Run(job.Entry, job.Seed, 512, Difficulty.Normal, 30, bot =>
            {
                GameWorld world = bot.Sim.World!;
                foreach (FactionEvent e in world.FactionEvents)
                {
                    if (e.Sequence <= last)
                    {
                        continue;
                    }

                    last = e.Sequence;
                    if (e.Kind is FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning
                        && world.Factions.Parties.FirstOrDefault(p => p.Id == e.Shift) is { } party)
                    {
                        warnings.Add(new Warned(job.Entry.Name, job.Seed, e.Tick / bot.Sim.Calendar.TicksPerDay, party.Kind, party.Tier,
                            Construction.CurrentEra(bot.Sim).Order, party.Composition.Any(c => content.Get<UnitDef>(c.Unit).Engine is not null),
                            RaidParty.CountOf(party.Composition)));
                    }
                }
            });
            Assert.True(run.Bugs.Count == 0, $"{run.Key}: {run.Bugs.Count} bugs");
            if (job.Entry.Name == "novice_hints")
            {
                firstFour[job.Seed.ToString(CultureInfo.InvariantCulture)] = string.Join(' ', run.Raids.Take(4).Select(r => r.Ended < 0 ? "…" : r.Repelled ? "отбит" : "нет"));
            }
        });

        foreach (Warned w in warnings.OrderBy(w => w.Bot, StringComparer.Ordinal).ThenBy(w => w.Seed).ThenBy(w => w.Day))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{w.Bot} {w.Seed} day {w.Day}: {w.Kind} step {RaidTiers.IdOf(content, w.Tier)} at era {w.Era}, {w.Fighters} fighters{(w.Engine ? ", engines" : string.Empty)}"));
        }

        foreach ((string seed, string raids) in firstFour.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            output.WriteLine($"novice_hints {seed}: first four attacks — {raids}");
        }

        Assert.Contains(warnings, w => w.Kind == PartyKind.Raid);
        Assert.All(warnings.Where(w => w.Kind == PartyKind.Raid), w =>
        {
            Assert.True(w.Tier > 0, $"{w.Bot} {w.Seed} day {w.Day}: a raid the camps decided is off the ladder.");
            Assert.True(!w.Engine || w.Era >= town, $"{w.Bot} {w.Seed} day {w.Day}: a raid brings engines at era {w.Era}, before the town.");
            Assert.True(RaidTiers.TierFor(EraOnly(content, w.Era), int.MaxValue / 2) >= w.Tier,
                $"{w.Bot} {w.Seed} day {w.Day}: step {RaidTiers.IdOf(content, w.Tier)} above what era {w.Era} allows.");
        });
    }

    // The highest step an era allows, whatever the camp: a game of the real data whose reached era is the one of `order`.
    private static Simulation EraOnly(ContentCatalog content, int order)
    {
        Simulation sim = Factions.FactionTestWorld.NewSmallGame();
        sim.World!.ReachedEra = content.TryGetId(content.Eras.Single(e => e.Order == order).Id, out DefId era) ? era : throw new KeyNotFoundException();
        return sim;
    }

    private sealed record Warned(string Bot, ulong Seed, long Day, PartyKind Kind, int Tier, int Era, bool Engine, int Fighters);
}
