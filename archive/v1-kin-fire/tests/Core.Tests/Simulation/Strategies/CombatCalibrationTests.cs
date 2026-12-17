using System.Globalization;
using System.Text;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Content;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Design audit, stage 1A, a calibration beside the strategies: how many of the player's soldiers it takes to beat a group
/// of orcs in the open (no walls, no forge, no training), so the outcomes of the raids in the bot runs can be read against
/// the plain numbers of data/combat/units.json. Two groups are put on a quiet flat spot of a real 512² map with the developer
/// spawn (an analysis tool, not a strategy) six tiles apart, 40 tiles from the hero; they fight until one side is gone or 3000 ticks pass. Writes
/// docs/audit/sim/combat_calibration.csv; runs only with <c>DESIGN_AUDIT=1</c>. Wave 2 adds the calibration's acceptance (category
/// Simulation, always): the 1:1 duel of a guard and an orc warrior and the archer on the wall.
/// </summary>
public sealed class CombatCalibrationTests(ITestOutputHelper output)
{
    private static readonly (string Player, string Orc)[] _pairs =
    [
        ("unit_guard", "orc_warrior"), ("unit_archer", "orc_warrior"), ("unit_guard", "orc_archer"), ("unit_villager", "orc_warrior"),
    ];

    private static readonly int[] _players = [1, 3, 6, 12];
    private static readonly int[] _orcs = [1, 3, 6, 8, 16, 30];

    /// <summary>Duels of the 1:1 calibration (rolls of the combat stream).</summary>
    private const int Duels = 400;

    /// <summary>Rolls of the archers' stand.</summary>
    private const int ArcherSeeds = 12;

    /// <summary>
    /// Wave 2 (03_plan §D п. 1, SIM-002, CON-035): a guard with a sword, without forge and training, beats an orc warrior one on
    /// one in the open in 55–60 % of the fights (before: almost never). Runs without <c>DESIGN_AUDIT</c>.
    /// </summary>
    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-WAR-01")]
    public void AGuardBeatsAnOrcWarriorOneOnOneInFiftyFiveToSixtyPercent()
    {
        int wins = Enumerable.Range(0, Duels).Count(seed => War.GuardBattle.Field(new War.Garrison(1, 0, 0), new War.OrcGroup(1, 0), seed).Won);
        int permille = wins * 1000 / Duels;
        output.WriteLine($"guard vs orc warrior 1:1: {wins}/{Duels} = {permille} permille");
        Assert.InRange(permille, 550, 600);
    }

    /// <summary>
    /// Wave 2 (03_plan §D п. 1): an archer on a palisade is at least twice as effective as on the ground at the same place —
    /// the orcs' health lost per health of the archers lost — against warriors and archers walking at them. The wall and the
    /// tower count in the fight (cover, height), not in the raid's size (V1-C).
    /// </summary>
    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-03")]
    public void AnArcherOnTheWallIsAtLeastTwiceAsEffectiveAsOnTheGround()
    {
        var orcs = new War.OrcGroup(2, 2);
        (long dealt, long taken) Total(bool wall) => Enumerable.Range(0, ArcherSeeds).Select(seed => War.GuardBattle.Archers(3, orcs, seed, wall))
            .Aggregate((0L, 0L), (a, o) => (a.Item1 + o.OrcsHpLost, a.Item2 + o.ArchersHpLost));
        (long wallDealt, long wallTaken) = Total(true);
        (long groundDealt, long groundTaken) = Total(false);
        double wall = wallDealt / Math.Max(1.0, wallTaken);
        double ground = groundDealt / Math.Max(1.0, groundTaken);
        output.WriteLine($"3 archers vs {orcs}: on the wall {wallDealt}/{wallTaken} = {wall:F2}, on the ground {groundDealt}/{groundTaken} = {ground:F2}");
        // B1 (step 3a-4): the archers shoot in both places and the orcs reach them on the ground, so the ratio compares two exchanges, not 0 with 0.
        Assert.True(wallDealt > 0 && groundDealt > 0 && groundTaken > 0, $"a degenerate exchange: on the wall {wallDealt}/{wallTaken}, on the ground {groundDealt}/{groundTaken}");
        Assert.True(wall >= 2 * ground, $"on the wall {wall:F2} is not twice {ground:F2}");
    }

    [Fact]
    [Trait("Category", "DesignAudit")]
    public void SoldiersAgainstOrcsInTheOpen()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(DesignAuditTests.Variable) == "1", "Runs only with DESIGN_AUDIT=1.");
        var csv = new StringBuilder("player_unit,orc_unit,players,orcs,winner,players_left,orcs_left,ticks\n");
        foreach ((string playerUnit, string orcUnit) in _pairs)
        {
            foreach (int players in _players)
            {
                foreach (int orcs in _orcs)
                {
                    (string winner, int left, int orcsLeft, long ticks) = Fight(playerUnit, orcUnit, players, orcs);
                    string line = string.Create(CultureInfo.InvariantCulture, $"{playerUnit},{orcUnit},{players},{orcs},{winner},{left},{orcsLeft},{ticks}");
                    csv.Append(line).Append('\n');
                    output.WriteLine(line);
                }
            }
        }

        string dir = Path.Combine(TestPaths.Root, "docs", "audit", "sim");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "combat_calibration.csv"), csv.ToString());
    }

    private static (string Winner, int PlayersLeft, int OrcsLeft, long Ticks) Fight(string playerUnit, string orcUnit, int players, int orcs)
    {
        Simulation sim = StrategyRunner.NewGame(1001, 512, Difficulty.Peaceful);
        GameWorld world = sim.World!;
        sim.Enqueue(new RevealAllCommand());
        // Away from the hero (it would join the fight): the passable tile 40 tiles east of the start, or the nearest one.
        (int x, int y) = (world.Map.Start.X + 40, world.Map.Start.Y);
        for (int r = 0; r < 30 && !world.Pathfinder.Grid.IsPassable(x, y); r++)
        {
            (x, y) = (world.Map.Start.X + 40 + r, world.Map.Start.Y + (r / 2));
        }

        for (int i = 0; i < players; i++)
        {
            sim.Enqueue(new DevSpawnUnitCommand(playerUnit, "player", x - 3, y + (i % 4)));
        }

        for (int i = 0; i < orcs; i++)
        {
            sim.Enqueue(new DevSpawnUnitCommand(orcUnit, "orc", x + 3, y + (i % 4)));
        }

        sim.Step();
        Assert.True(FactionIds.TryOfRace(sim.Content, "orc", out byte orc));
        long start = sim.Tick;
        int playerLeft = players;
        int orcLeft = orcs;
        while (sim.Tick - start < 3000)
        {
            sim.Step();
            (playerLeft, orcLeft) = (Alive(sim, FactionIds.Player, world.HeroEntity), Alive(sim, orc, EntityId.None));
            if (playerLeft == 0 || orcLeft == 0)
            {
                break;
            }
        }

        string winner = orcLeft == 0 && playerLeft > 0 ? "player" : playerLeft == 0 && orcLeft > 0 ? "orc" : "none";
        return (winner, playerLeft, orcLeft, sim.Tick - start);
    }

    // Living fighters of the faction (the hero left out).
    private static int Alive(Simulation sim, byte faction, EntityId hero)
    {
        GameWorld world = sim.World!;
        int count = 0;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            count += owners[i] != hero && values[i].Faction == faction && CombatRules.IsAlive(sim, owners[i]) ? 1 : 0;
        }

        return count;
    }
}
