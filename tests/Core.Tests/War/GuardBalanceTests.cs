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
        Assert.InRange(Guard(0, 0), 0.6, 0.8);
        Assert.InRange(Guard(0, 5), 0.85, 1.05);
        Assert.InRange(Guard(0, 10), 1.05, 1.35);
        Assert.InRange(Guard(2, 0), 0.95, 1.25);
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
    /// Open field, defenders on posts with the alarm's stance, orcs storming them, a raid's retreat at half: an early raid
    /// (2 warriors, an archer) loses to four recruits; six recruits against six orcs is roughly even (both sides lose about
    /// half), six trained guards win clearly; skill tells against eight orcs; ten orcs of a late raid beat six trained guards.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Simulation")]
    public void InTheOpenTrainedGuardsBeatAnEqualRaidAndALateRaidBeatsThem()
    {
        List<BattleOutcome> early = Field(new(4, 0, 0), _earlyRaid);
        List<BattleOutcome> recruits = Field(new(6, 0, 0), _testRaid);
        List<BattleOutcome> trained = Field(new(6, 0, 5), _testRaid);
        List<BattleOutcome> veterans = Field(new(6, 0, 10), _testRaid);
        List<BattleOutcome> outnumberedRecruits = Field(new(6, 0, 0), _biggerRaid);
        List<BattleOutcome> outnumberedVeterans = Field(new(6, 0, 10), _biggerRaid);
        List<BattleOutcome> late = Field(new(6, 0, 10), _lateRaid);

        Assert.Equal(FieldSeeds, GuardBattle.Wins(early));
        Assert.InRange(GuardBattle.MeanLost(early), 0, 300);
        Assert.True(GuardBattle.Wins(recruits) >= FieldSeeds - 2, "six recruits hold six orcs most of the time");
        Assert.InRange(GuardBattle.MeanLost(recruits), 300, 600);
        Assert.Equal(FieldSeeds, GuardBattle.Wins(trained));
        Assert.InRange(GuardBattle.MeanLost(trained), 0, 250);
        Assert.True(GuardBattle.MeanLost(veterans) < GuardBattle.MeanLost(trained) && GuardBattle.MeanLost(trained) < GuardBattle.MeanLost(recruits),
            "more skill, fewer losses");
        Assert.True(GuardBattle.Wins(outnumberedRecruits) <= 1, "six recruits lose to eight orcs");
        Assert.True(GuardBattle.Wins(outnumberedVeterans) >= FieldSeeds - 1, "six veterans beat eight orcs");
        Assert.True(GuardBattle.Wins(late) <= 1, "a late raid of ten beats six guards in the open");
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
    /// The real raids' strength by day and garrison (raids.json: cap <c>30 + 5 × day</c> times the garrison's weight, 30
    /// points an orc warrior or archer, 60 a wolf rider): from day 10 to 30 a raid on a town of six trained guards is two to
    /// five orcs, so it is an early raid of the table above; it outgrows six guards only after day 50.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Simulation")]
    public void AnEarlyRealRaidIsNoBiggerThanAGarrisonOfSix()
    {
        ContentCatalog content = SimTestData.Real;
        var text = new StringBuilder();
        var weights = new (string Garrison, int Permille)[]
        {
            ("no soldiers", content.Raids.GarrisonWeight.EmptyPermille),
            ("2 guards skill 0", Weight(content, 2, 0)),
            ("4 guards skill 3", Weight(content, 4, 3)),
            ("6 guards skill 5", Weight(content, 6, 5)),
            ("6 guards skill 10", Weight(content, 6, 10)),
        };
        int[] days = [10, 15, 20, 25, 30, 40, 50, 60, 100];
        foreach ((string garrison, int permille) in weights)
        {
            text.Append(CultureInfo.InvariantCulture, $"{garrison} ({permille}‰):");
            foreach (int day in days)
            {
                int points = RaidDecision.RaidPoints(content, 1_000_000, 12, day, 1000, false, permille);
                text.Append(CultureInfo.InvariantCulture, $" d{day} {points} (~{points / 30})");
            }

            text.AppendLine();
        }

        output.WriteLine(text.ToString());
        int six = Weight(content, 6, 5);
        Assert.True(RaidDecision.RaidPoints(content, 1_000_000, 12, 30, 1000, false, six) <= 6 * 30, "a raid of day 30 on six trained guards has at most six orcs");
        Assert.True(RaidDecision.RaidPoints(content, 1_000_000, 12, 60, 1000, false, six) >= 8 * 30, "a raid of day 60 outnumbers six guards");
    }

    // The garrison's weight of `soldiers` soldiers of skill `skill` (RaidDecision.GarrisonPermille).
    private static int Weight(ContentCatalog content, int soldiers, int skill)
    {
        RaidGarrisonDef g = content.Raids.GarrisonWeight;
        return Math.Clamp(g.EmptyPermille - (g.SoldierPermille * soldiers) - (g.SkillPermille * soldiers * skill), g.MinPermille, g.EmptyPermille);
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
