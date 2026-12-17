using System.Text.Json.Nodes;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Scenario 8 of 03_combat_design §12 (iteration 2, Б8, 06_plan строка 3b-1): a squad of six swordsmen holds a field against ten orcs,
/// with wolves and without, over eight rolls of the combat stream. With morale the squad breaks after 30–50 % losses in at least 70 % of
/// the runs and at least 30 % of it lives in at least 70 %; the wolves chase the fleeing no longer than <c>pursueTicks</c>; in the control
/// run without morale (no threshold to break below) it never breaks. The orcs fight as a camp's own (no party), whose morale is not judged.
/// </summary>
[Trait("Category", "Simulation")]
public sealed class MoraleScenarioTests(ITestOutputHelper output)
{
    private const int Runs = 8;
    private const int Guards = 6;

    private static readonly Lazy<ContentCatalog> _withoutMorale = new(() => WithMorale(m =>
    {
        m["routBelow"] = 0;
        m["routAgainBelow"] = 0;
    }));

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void SixSwordsmenBreakAfterAThirdToAHalfFallenAndAThirdLives()
    {
        Outcome[] runs = [.. Enumerable.Range(0, Runs).Select(seed => Fight(SimTestData.Real, seed, wolves: false))];
        output.WriteLine(Summary(runs));
        int brokeInBand = runs.Count(r => r.Broke && r.LossAtRoutPermille is >= 300 and <= 500);
        int lived = runs.Count(r => r.Survivors * 1000 >= Guards * 300);
        Assert.True(brokeInBand * 1000 >= Runs * 700, $"broke at 30–50 % losses in {brokeInBand} of {Runs}");
        Assert.True(lived * 1000 >= Runs * 700, $"a third or more lived in {lived} of {Runs}");
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void WithWolvesThePursuitEndsWithinItsTicks()
    {
        Outcome[] runs = [.. Enumerable.Range(0, Runs).Select(seed => Fight(SimTestData.Real, seed, wolves: true))];
        output.WriteLine(Summary(runs));
        SquadsDef rules = SimTestData.Real.Combat.SquadRules;
        int brokeInBand = runs.Count(r => r.Broke && r.LossAtRoutPermille is >= 300 and <= 500);
        int lived = runs.Count(r => r.Survivors * 1000 >= Guards * 300);
        Assert.True(brokeInBand * 1000 >= Runs * 700, $"broke at 30–50 % losses in {brokeInBand} of {Runs}");
        Assert.True(lived * 1000 >= Runs * 700, $"a third or more lived in {lived} of {Runs}");
        Assert.All(runs.Where(r => r.Broke), r => Assert.True(r.PursuitTicks <= rules.PursueTicks + SimTestData.Real.Combat.ThinkIntervalTicks,
            $"the wolves chased the fleeing for {r.PursuitTicks} ticks"));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void WithoutMoraleTheSquadNeverBreaks()
    {
        Outcome[] runs = [.. Enumerable.Range(0, Runs).Select(seed => Fight(_withoutMorale.Value, seed, wolves: false))];
        output.WriteLine(Summary(runs));
        Assert.DoesNotContain(runs, r => r.Broke);
    }

    /// <summary>
    /// One field fight: six swordsmen on posts with the alarm's stance «defend» (a squad of the player, judged), ten orcs walking at them
    /// with a raid's objective (seven warriors and three archers; with wolves six warriors, two archers and two wolves). It ends when the
    /// orcs or the swordsmen are gone, 400 ticks after the squad broke, or after 4000 ticks.
    /// </summary>
    internal static Outcome Fight(ContentCatalog content, int seed, bool wolves)
    {
        Simulation sim = NewSiege(content);
        Xoshiro256StarStar combat = sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * 7; i++)
        {
            combat.NextUInt64();
        }

        GameWorld world = sim.World!;
        (int x0, int y0) = FlatArea(sim, 11, 11, level: false);
        int cx = x0 + 5;
        int front = y0 + 6;
        var guards = new List<EntityId>();
        for (int i = 0; i < Guards; i++)
        {
            (int px, int py) = PassableNear(sim, cx - 3 + i, front);
            EntityId guard = Soldier(sim, "guard", px, py);
            Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, Tile(sim, px, py), EntityId.None, CombatStance.Defend, sim.Tick)));
            guards.Add(guard);
        }

        string[] units = wolves
            ? [.. Enumerable.Repeat("orc_warrior", 6), .. Enumerable.Repeat("wolf", 2), .. Enumerable.Repeat("orc_archer", 2)]
            : [.. Enumerable.Repeat("orc_warrior", 7), .. Enumerable.Repeat("orc_archer", 3)];
        var orcs = new List<EntityId>();
        for (int i = 0; i < units.Length; i++)
        {
            (int rx, int ry) = PassableNear(sim, cx - 4 + (i % 8), Math.Min(world.Size - 2, front + 12 + (i / 8)));
            EntityId orc = Spawn(sim, units[i], Orc, rx, ry);
            Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Objective, Tile(sim, cx, front), EntityId.None, CombatStance.Aggressive, sim.Tick)));
            orcs.Add(orc);
        }

        var pursuers = orcs.Where(o => content.Combat.SquadRules.Pursues(content.Get(world.Combatants.Get(o).Unit).Id)).ToList();
        long routTick = -1;
        int fallenAtRout = 0;
        long chase = 0;
        long rallied = -1;
        int deadAtRally = 0;
        for (int i = 0; i < 4000; i++)
        {
            sim.Step();
            int fallen = guards.Count(g => !CombatRules.IsAlive(sim, g));
            if (routTick < 0 && guards.Any(g => CombatRules.IsAlive(sim, g) && Squads.IsFleeing(world, g)))
            {
                routTick = sim.Tick;
                fallenAtRout = fallen;
            }

            if (routTick >= 0 && rallied < 0 && guards.Any(g => Squads.TryGet(world, g, out SquadRecord s) && s.State == MoraleState.Rallying))
            {
                rallied = sim.Tick - routTick;
                deadAtRally = fallen;
            }

            foreach (EntityId wolf in pursuers)
            {
                // The longest a wolf went after a fleeing swordsman since its squad broke (each rout counts on its own).
                if (world.Combatants.TryGet(wolf, out Combatant w) && w.Hp > 0 && w.Target != EntityId.None && guards.Contains(w.Target)
                    && Squads.IsFleeing(world, w.Target) && Squads.TryGet(world, w.Target, out SquadRecord broken))
                {
                    chase = Math.Max(chase, sim.Tick - broken.StateTick);
                }
            }

            if (fallen == Guards || orcs.All(o => !CombatRules.IsAlive(sim, o)) || (routTick >= 0 && sim.Tick - routTick >= 400))
            {
                break;
            }
        }

        int survivors = guards.Count(g => CombatRules.IsAlive(sim, g));
        return new Outcome(routTick >= 0, routTick < 0 ? 0 : fallenAtRout * 1000 / Guards, survivors, chase, rallied, deadAtRally);
    }

    private static string Summary(IEnumerable<Outcome> runs) =>
        string.Join("; ", runs.Select(r => r.Broke ? $"broke at {r.LossAtRoutPermille}‰, {r.Survivors} lived, chase {r.PursuitTicks}, rallied after {r.RalliedAfter} with {r.FallenAtRally} fallen" : $"held, {r.Survivors} lived"));

    // The real data with the morale section of combat.json edited.
    private static ContentCatalog WithMorale(Action<JsonObject> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path == "balance/combat.json")
            {
                JsonObject root = JsonNode.Parse(file.Text)!.AsObject();
                edit(root["items"]![0]!["morale"]!.AsObject());
                source.Add(file.Path, root.ToJsonString());
            }
            else
            {
                source.Add(file.Path, file.Text);
            }
        }

        return ContentCatalog.Load(source).Catalog ?? throw new InvalidOperationException("the edited data failed to load");
    }

    /// <summary>How one fight ended for the swordsmen.</summary>
    internal readonly record struct Outcome(bool Broke, int LossAtRoutPermille, int Survivors, long PursuitTicks, long RalliedAfter, int FallenAtRally);
}
