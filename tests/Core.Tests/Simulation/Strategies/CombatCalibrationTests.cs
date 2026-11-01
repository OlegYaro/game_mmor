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
/// docs/audit/sim/combat_calibration.csv. Runs only with <c>DESIGN_AUDIT=1</c>.
/// </summary>
[Trait("Category", "DesignAudit")]
public sealed class CombatCalibrationTests(ITestOutputHelper output)
{
    private static readonly (string Player, string Orc)[] _pairs =
    [
        ("unit_guard", "orc_warrior"), ("unit_archer", "orc_warrior"), ("unit_guard", "orc_archer"), ("unit_villager", "orc_warrior"),
    ];

    private static readonly int[] _players = [1, 3, 6, 12];
    private static readonly int[] _orcs = [1, 3, 6, 8, 16, 30];

    [Fact]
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
