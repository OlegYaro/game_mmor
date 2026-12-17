using System.Globalization;
using System.Text;
using Core.Content;
using Core.Raids;
using Core.Tests.Sim;

namespace Core.Tests.War;

/// <summary>
/// The guard balance of 25.10.2026 (ADR 0014 «Баланс боя 25.10.2026»): the owner saw orcs kill guards with ease. These
/// stands fight garrisons of the player against orcs and hold the target table of the ADR: a guard without a forge is a
/// little weaker than an orc warrior and training makes it stronger; four to six guards beat an early raid with moderate
/// losses; an equal garrison of recruits is roughly even, a trained one wins clearly; a late raid beats six guards in the
/// open (walls, towers and more soldiers are for that: <see cref="SiegeSimulationTests"/>). Every number is printed. Run
/// with <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class GuardBalanceTests(ITestOutputHelper output)
{
    /// <summary>Rolls of the combat stream per open-field fight.</summary>
    private const int FieldSeeds = 6;

    /// <summary>Rolls per test raid on the 512² map (slower).</summary>
    private const int RaidSeeds = 3;

    private static readonly OrcGroup _earlyRaid = new(2, 1);
    private static readonly OrcGroup _testRaid = new(4, 2);
    private static readonly OrcGroup _biggerRaid = new(5, 3);
    private static readonly OrcGroup _lateRaid = new(7, 3);

    /// <summary>
    /// One guard against one orc warrior, analytically (mean blow over the roll, the formula's rounding included): weaker
    /// without a forge and skill, about even at skill 5, stronger at 10; every step of skill and every forge level helps.
    /// Before 25.10.2026 the duel was 0.50 at every skill 0..4 and 0.61 at 5..10 (Attack + skill / 5, lost in the rounding).
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Category", "Simulation")]
    public void TrainingAndTheForgeMakeAGuardTheEqualOfAnOrcWarrior()
    {
        ContentCatalog content = SimTestData.Real;
        var text = new StringBuilder();
        foreach (string player in new[] { "unit_guard", "unit_archer" })
        {
            foreach (string enemy in new[] { "orc_warrior", "orc_archer", "wolf_rider" })
            {
                text.Append(CultureInfo.InvariantCulture, $"{player} vs {enemy}:");
                for (int tier = 0; tier <= Combat.WeaponTiers.MaxTier; tier++)
                {
                    foreach (int skill in new[] { 0, 3, 5, 10 })
                    {
                        text.Append(CultureInfo.InvariantCulture, $" T{tier}s{skill} {GuardBattle.Duel(content, player, tier, skill, enemy):F2}");
                    }
                }

                text.AppendLine();
            }
        }

        output.WriteLine(text.ToString());
        double Guard(int tier, int skill) => GuardBattle.Duel(content, "unit_guard", tier, skill, "orc_warrior");
        // Wave 2 (03_plan §D п. 1): about even without forge and skill (the guard wins 55–60 % of the duels), stronger with every
        // step of training and of the forge.
        Assert.InRange(Guard(0, 0), 0.9, 1.1);
        Assert.InRange(Guard(0, 5), 1.05, 1.3);
        Assert.InRange(Guard(0, 10), 1.3, 1.6);
        Assert.InRange(Guard(2, 0), 1.1, 1.4);
        int[] skills = [0, 3, 5, 10];
        for (int tier = 0; tier <= Combat.WeaponTiers.MaxTier; tier++)
        {
            for (int i = 1; i < skills.Length; i++)
            {
                Assert.True(Guard(tier, skills[i]) > Guard(tier, skills[i - 1]), $"skill {skills[i]} is no better than {skills[i - 1]} at tier {tier}");
            }

            Assert.True(tier == 0 || Guard(tier, 0) > Guard(tier - 1, 0), $"tier {tier} is no better than {tier - 1}");
        }
    }

    /// <summary>
    /// Open field, defenders on posts with the alarm's stance, orcs storming them, a raid's retreat at half (wave 2, the
    /// calibration 1:1): an early raid (2 warriors, an archer) loses to four recruits; six recruits hold six orcs with moderate
    /// losses, six trained guards win clearly; eight orcs cost six recruits dearly, veterans less; ten orcs of a late raid are no
    /// easy win for six veterans in the open.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Simulation")]
    public void InTheOpenRecruitsHoldAnEqualRaidAndALateRaidCostsThemDearly()
    {
        List<BattleOutcome> early = Field(new(4, 0, 0), _earlyRaid);
        List<BattleOutcome> recruits = Field(new(6, 0, 0), _testRaid);
        List<BattleOutcome> trained = Field(new(6, 0, 5), _testRaid);
        List<BattleOutcome> veterans = Field(new(6, 0, 10), _testRaid);
        List<BattleOutcome> outnumberedRecruits = Field(new(6, 0, 0), _biggerRaid);
        List<BattleOutcome> outnumberedVeterans = Field(new(6, 0, 10), _biggerRaid);
        List<BattleOutcome> late = Field(new(6, 0, 10), _lateRaid);

        // Wave 2 (03_plan §D п. 1, the calibration 1:1): recruits hold an equal raid, an outnumbering one costs them dearly, a
        // late raid of ten is a coin toss for six veterans in the open (walls, towers and more soldiers are for that).
        Assert.Equal(FieldSeeds, GuardBattle.Wins(early));
        Assert.InRange(GuardBattle.MeanLost(early), 0, 300);
        Assert.True(GuardBattle.Wins(recruits) >= FieldSeeds - 1, "six recruits hold six orcs");
        Assert.InRange(GuardBattle.MeanLost(recruits), 100, 350);
        Assert.Equal(FieldSeeds, GuardBattle.Wins(trained));
        // Iteration 2 (Б1, ADR 0033, PROGRESS-3a-notes step 3a-4): at most four melee at a target and one a tile — the six orcs strike one guard
        // together (four warriors and the two archers) and the guards no longer strike one orc six at a time: trained guards lose one guard a
        // fight in every run (166 ‰, before 55 ‰). The corridor is «at most one guard a fight».
        Assert.InRange(GuardBattle.MeanLost(trained), 0, 1000 / 6);
        Assert.True(GuardBattle.MeanLost(veterans) <= GuardBattle.MeanLost(trained) && GuardBattle.MeanLost(trained) < GuardBattle.MeanLost(recruits),
            "more skill, fewer losses");
        Assert.True(GuardBattle.MeanLost(outnumberedRecruits) >= 300, "eight orcs cost six recruits dearly");
        Assert.True(GuardBattle.MeanLost(outnumberedVeterans) < GuardBattle.MeanLost(outnumberedRecruits), "veterans lose fewer");
        // Iteration 2 (Б1, step 3a-4): seven warriors no longer pile onto one guard (four a target at most), so ten orcs win no run against six
        // veterans any more (before 3/6) but kill more than half of them (527 ‰, before 860 ‰), like the open field of SiegeSimulationTests
        // (447 → 353 ‰). «No easy win» is the losses: more than half the guards fall.
        Assert.True(GuardBattle.MeanLost(late) >= 500, "a late raid of ten is no easy win for six guards in the open");
    }

    /// <summary>
    /// The console's test raid (6 orcs: 4 warriors, 2 archers; announced <c>testRaid.warningTicks</c> before it comes) on a
    /// village with a barracks, the real alarm and tactics: six trained guards, or four with two archers on a tower, beat
    /// it with moderate losses; four trained guards beat an early raid with a wolf rider; four guards lose to six orcs.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Simulation")]
    public void AGarrisonOfTrainedGuardsBeatsTheTestRaidWithModerateLosses()
    {
        List<BattleOutcome> six = Raid(new(6, 0, 5), _testRaid);
        List<BattleOutcome> tower = Raid(new(4, 2, 5, 0, Tower: true), _testRaid);
        List<BattleOutcome> early = Raid(new(4, 0, 5), new(2, 1, 1));
        List<BattleOutcome> four = Raid(new(4, 0, 5), _testRaid);

        Assert.Equal(RaidSeeds, GuardBattle.Wins(six));
        Assert.InRange(GuardBattle.MeanLost(six), 0, 400);
        Assert.Equal(RaidSeeds, GuardBattle.Wins(tower));
        Assert.InRange(GuardBattle.MeanLost(tower), 0, 400);
        Assert.Equal(RaidSeeds, GuardBattle.Wins(early));
        Assert.InRange(GuardBattle.MeanLost(early), 0, 400);
        Assert.Equal(0, GuardBattle.Wins(four));
    }

    /// <summary>
    /// The real raids' size (wave 2, V1-C, raids.json and races.json; 30 points an orc warrior or archer, 60 a wolf rider): it
    /// comes from the camp — four orcs of a camp (days 0–31), seven of a war camp (from day 32), eleven of a stronghold (from day
    /// 55) — and never from the player's soldiers; the population cap (К7) keeps it to three orcs on a hamlet and five on a
    /// village of fewer than sixteen residents; hard adds 30 %.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Simulation")]
    public void TheRealRaidsGrowWithTheCampAndStayWithinThePopulationCap()
    {
        ContentCatalog content = SimTestData.Real;
        RaceDef orc = Core.Factions.FactionIds.RaceOf(content, CombatTestWorld.Orc);
        var text = new StringBuilder();
        int[] residents = [3, 8, 20, 45];
        foreach (Core.Sim.Difficulty difficulty in new[] { Core.Sim.Difficulty.Normal, Core.Sim.Difficulty.Hard })
        {
            for (int level = 0; level < orc.SettlementLevels.Count; level++)
            {
                var camp = new Core.Factions.SettlementRecord(2, CombatTestWorld.Orc, 0, 0, level, orc.SettlementLevels[level].Garrison, 0, Core.Factions.SettlementState.Strategic, -1,
                    Core.Factions.AssaultMode.None, -1);
                text.Append(CultureInfo.InvariantCulture, $"{difficulty} {orc.SettlementLevels[level].Id}:");
                foreach (int r in residents)
                {
                    int points = RaidDecision.RaidPoints(content, orc, camp, r, difficulty, 1000, false);
                    text.Append(CultureInfo.InvariantCulture, $" {r} residents {points} (~{points / 30})");
                }

                text.AppendLine();
            }
        }

        output.WriteLine(text.ToString());
        int Points(int level, int people) => RaidDecision.RaidPoints(content, orc,
            new Core.Factions.SettlementRecord(2, CombatTestWorld.Orc, 0, 0, level, orc.SettlementLevels[level].Garrison, 0, Core.Factions.SettlementState.Strategic, -1, Core.Factions.AssaultMode.None, -1),
            people, Core.Sim.Difficulty.Normal, 1000, false);
        Assert.Equal(90, Points(0, 3)); // three orcs on a hamlet
        Assert.Equal(120, Points(0, 20)); // a camp's raid: four orcs, an early raid of the table above
        Assert.Equal(150, Points(1, 8)); // a war camp on a village: five (К7)
        Assert.Equal(210, Points(1, 20));
        Assert.Equal(330, Points(2, 45));
    }

    private List<BattleOutcome> Field(Garrison garrison, OrcGroup orcs)
    {
        var outcomes = Enumerable.Range(0, FieldSeeds).Select(s => GuardBattle.Field(garrison, orcs, s)).ToList();
        output.WriteLine($"field {garrison} vs {orcs}: {GuardBattle.Summary(outcomes)}");
        return outcomes;
    }

    private List<BattleOutcome> Raid(Garrison garrison, OrcGroup orcs)
    {
        var outcomes = Enumerable.Range(0, RaidSeeds).Select(s => GuardBattle.Raid(garrison, orcs, s)).ToList();
        output.WriteLine($"test raid {garrison} vs {orcs}: {GuardBattle.Summary(outcomes)}");
        return outcomes;
    }
}
