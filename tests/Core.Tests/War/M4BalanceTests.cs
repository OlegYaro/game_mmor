using System.Globalization;
using System.Text;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The M4 balance stand (ADR 0014 "Баланс M4 23.10.2026", open question R27): what a blow of each unit does to each other
/// unit, and raids of the real tactics (slice C3) against towns without walls. The corridors of the walls are in
/// <see cref="SiegeSimulationTests"/>. Run with <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class M4BalanceTests(ITestOutputHelper output)
{
    private static readonly string[] _enemies = ["orc_warrior", "orc_archer", "wolf_rider", "human_militia", "human_archer"];
    private static readonly string[] _players = ["unit_guard", "unit_archer"];

    /// <summary>
    /// Damage per second and seconds to kill both ways, for the player's fighters at forge levels 0..3 (skill 0). R27: a guard
    /// without a forge is no longer hopeless against an orc warrior (it held a quarter of a duel); since the guard balance of
    /// 25.10.2026 (ADR 0014 «Баланс боя 25.10.2026», <see cref="GuardBalanceTests"/> for skill) a recruit without a forge is
    /// about two thirds of a warrior and one with the forge II its equal; every tier helps.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Category", "Simulation")]
    public void TheForgeTiersMakeGuardsMatterAgainstOrcs()
    {
        ContentCatalog content = SimTestData.Real;
        var text = new StringBuilder();
        var ratios = new Dictionary<(string, int), double>();
        foreach (string player in _players)
        {
            double previous = 0;
            for (int tier = 0; tier <= WeaponTiers.MaxTier; tier++)
            {
                Side p = SideOf(content, player, tier);
                foreach (string enemy in _enemies)
                {
                    Side e = SideOf(content, enemy, 0);
                    double deals = Dps(content, p, e);
                    double takes = Dps(content, e, p);
                    double ratio = p.Hp / takes / (e.Hp / deals);
                    ratios[(player + enemy, tier)] = ratio;
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"{player} T{tier} vs {enemy}: deals {deals:F2}/s (kills in {e.Hp / deals:F1} s), takes {takes:F2}/s (dies in {p.Hp / takes:F1} s), duel {ratio:F2}");
                }

                double now = Dps(content, p, SideOf(content, "orc_warrior", 0));
                Assert.True(now > previous, $"{player}: tier {tier} does not hit harder than tier {tier - 1}");
                previous = now;
            }
        }

        output.WriteLine(text.ToString());
        // Wave 2 (03_plan §D п. 1): a guard without forge and skill is about even with an orc warrior (it wins 55–60 % of the
        // duels, CombatCalibrationTests), the forge II makes it clearly stronger.
        Assert.InRange(ratios[("unit_guardorc_warrior", 0)], 0.9, 1.1);
        Assert.InRange(ratios[("unit_guardorc_warrior", 2)], 1.1, 1.4);
    }

    /// <summary>
    /// Raids of the real tactics (alarm posts, the raid's objective, retreat at half) against a town without walls. R27: two
    /// guards without a forge still fall to two orc warriors (open, see the ADR); four guards kill orcs of an early raid;
    /// forty orcs of a late raid lose at least two fifths against a town of forty soldiers with the forge II. The research's
    /// 300-point raid against 8 guards and 4 archers is printed for three rolls of the composition (the fixed formation of
    /// the corridors is in <see cref="SiegeSimulationTests"/>), and so is the benchmark's 40 orcs against 12 guards without
    /// a forge (a raid of day 234 against a town of the first days: hopeless by the numbers, not by a bug).
    /// </summary>
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Category", "Simulation")]
    [InlineData(60, 2, 0, 0, 0, 101)]
    [InlineData(90, 4, 0, 0, 1)]
    [InlineData(300, 8, 4, 2, 0)]
    [InlineData(300, 8, 4, 2, 0, 101)]
    [InlineData(300, 8, 4, 2, 0, 202)]
    [InlineData(1200, 30, 10, 2, 16)]
    [InlineData(1200, 12, 0, 0, 0)]
    public void ARaidOnATownWithoutWallsLosesOrcsToItsGuards(int points, int guards, int archers, int forge, int minKilled, int compositionShift = 0)
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "house");
        JobTestWorld.Fill(sim, storage, "berries", 200);
        JobTestWorld.Fill(sim, storage, "wood", 300);
        if (forge > 0)
        {
            (int fx, int fy) = SiegeTestWorld.FlatArea(sim, 5, 5, level: false);
            SiegeTestWorld.Fort(sim, "forge", fx + 1, fy + 1, level: forge);
        }

        for (int i = 0; i < 4; i++)
        {
            JobTestWorld.Spawn(sim, "farmer");
        }

        var defenders = new List<EntityId>();
        for (int i = 0; i < guards; i++)
        {
            defenders.Add(JobTestWorld.Spawn(sim, "guard"));
        }

        for (int i = 0; i < archers; i++)
        {
            defenders.Add(JobTestWorld.Spawn(sim, "archer"));
        }

        GameWorld world = sim.World!;
        for (int i = 0; i < compositionShift; i++)
        {
            sim.Rng[Core.Determinism.RngStreamId.Factions].NextUInt64(); // another roll of the raid's composition
        }

        PartyRecord party = RaidTestWorld.ForceRaid(sim, points);
        int fighters = Raids.RaidParty.CountOf(party.Composition);
        RaidTestWorld.StepUntil(sim, PartyState.Engaged, 20_000);
        long arrived = sim.Tick;
        // The events are counted tick by tick: the view keeps only the last GameWorld.CombatEventCapacity of them, and since the squads
        // (3b) a big fight writes far more (wavering, rout, rally), so the kills of its first clash were gone by its end.
        var events = new List<CombatEvent>();
        long seen = world.CombatEvents.Count > 0 ? world.CombatEvents[^1].Sequence : -1;
        CombatTestWorld.StepUntil(sim, () =>
        {
            events.AddRange(world.CombatEvents.Where(e => e.Sequence > seen));
            seen = world.CombatEvents.Count > 0 ? world.CombatEvents[^1].Sequence : seen;
            return world.Factions.Parties.Count == 0 || world.Factions.Parties[0].State == PartyState.Returning;
        }, 20_000);
        int killed = events.Count(e => e.Kind == CombatEventKind.EnemyKilled);
        int fallen = defenders.Count(d => !CombatRules.IsAlive(sim, d));
        int stacks = events.Count(e => e.Kind == CombatEventKind.LootTaken);
        output.WriteLine($"{points} points ({fighters}: {string.Join(", ", party.Composition.Select(c => $"{sim.Content.Get(c.Unit).Id} {c.Count}"))}) vs {guards} guards, "
            + $"{archers} archers, forge {forge}: defenders lost {fallen}/{defenders.Count} ({fallen * 1000 / defenders.Count}‰), "
            + $"orcs killed {killed}/{fighters}, stacks taken {stacks}, fight {sim.Tick - arrived} ticks");
        Assert.True(killed >= minKilled, $"{killed} orcs killed, expected at least {minKilled}");
        // The villagers stayed sheltered; step 4, wave 4.17: a fallen defender is killed or carried off wounded.
        Assert.Equal(fallen, events.Count(e => e.Kind is CombatEventKind.ResidentKilled or CombatEventKind.ResidentWounded));
    }

    private readonly record struct Side(int Hp, int Attack, int Defense, int Min, int Max, int Cooldown);

    private static Side SideOf(ContentCatalog content, string unitId, int tier)
    {
        UnitDef unit = content.Get<UnitDef>(content.TryGetId(unitId, out DefId id) ? id : throw new KeyNotFoundException(unitId));
        int attack = unit.Attack;
        int min = unit.DamageMin;
        int max = unit.DamageMax;
        if (unit.Weapon is { } w && content.TryGet(w, out WeaponDef weapon))
        {
            WeaponTierDef t = weapon.Tiers[tier];
            (min, max, attack) = (t.DamageMin, t.DamageMax, attack + t.AttackBonus);
        }

        return new Side(unit.Hp, attack, unit.Defense, min, max, unit.CooldownTicks);
    }

    // Average damage of one blow over the uniform roll (the formula's rounding included), per second.
    private static double Dps(ContentCatalog content, Side attacker, Side target)
    {
        double sum = 0;
        for (int roll = attacker.Min; roll <= attacker.Max; roll++)
        {
            sum += DamageFormula.Damage(content.Combat, roll, attacker.Attack, target.Defense);
        }

        double perBlow = sum / (attacker.Max - attacker.Min + 1);
        return perBlow * content.Time.TicksPerSecond / attacker.Cooldown;
    }
}
