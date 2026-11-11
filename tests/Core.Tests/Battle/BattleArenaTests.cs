using System.Globalization;
using System.Text;
using Core.Combat;
using Core.Sim;

namespace Core.Tests.Battle;

/// <summary>
/// The battle arena (<see cref="BattleArena"/>, iteration 2, Б23) and scenario 5 of 03_combat_design §12 on it (§17.11: «сценарий 5 — на
/// арене»): compositions of equal price in the field, each against each, six rolls of the combat stream. Criterion (§11.4): no composition
/// of the player wins more than 650 ‰ of its matches over the matrix, and each wins no more than 450 ‰ against at least one of the orcs'.
/// The player's fifth composition of §12 (six swordsmen and a mantlet) waits for the mantlet (wave 4a): the data has none yet.
/// </summary>
public sealed class BattleArenaTests(ITestOutputHelper output)
{
    private const int Runs = 6;

    private static readonly IFormatProvider _inv = CultureInfo.InvariantCulture;

    private static readonly ArenaSide[] _player =
    [
        ArenaSide.Of("8 мечников", ("unit_guard", 8)),
        ArenaSide.Of("4 мечника + 4 лучника", ("unit_guard", 4), ("unit_archer", 4)),
        ArenaSide.Of("8 лучников", ("unit_archer", 8)),
        ArenaSide.Of("12 ополченцев + 2 мечника", ("unit_villager", 12), ("unit_guard", 2)),
    ];

    // 240 raid points each (a warrior or an archer 30, a wolf rider 60).
    private static readonly ArenaSide[] _orcs =
    [
        ArenaSide.Of("8 воинов", ("orc_warrior", 8)),
        ArenaSide.Of("4 воина + 4 лучника", ("orc_warrior", 4), ("orc_archer", 4)),
        ArenaSide.Of("8 лучников", ("orc_archer", 8)),
        ArenaSide.Of("4 наездника", ("wolf_rider", 4)),
        ArenaSide.Of("4 воина + 2 наездника", ("orc_warrior", 4), ("wolf_rider", 2)),
    ];

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "NFR-04")]
    public void AnArenaFightIsDecidedAndTheSameEveryRun()
    {
        var first = new BattleArena(_player[0], _orcs[0], seed: 1);
        var second = new BattleArena(_player[0], _orcs[0], seed: 1);
        ArenaOutcome a = first.Run();
        ArenaOutcome b = second.Run();
        Assert.Equal(a, b);
        Assert.Null(first.Sim.ComputeHashes().FindFirstMismatch(second.Sim.ComputeHashes()));
        Assert.True(a.Ticks < 4000, $"the fight is decided before the limit ({a.Ticks} ticks)");
        Assert.True(a.PlayerLost > 0 && a.OrcsLost > 0, $"both sides bled: {a}");
        Assert.NotEqual(0, a.Winner);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void BothSidesFightAsPartySquadsJudgedByMorale()
    {
        var arena = new BattleArena(_player[1], _orcs[1], seed: 0);
        for (int i = 0; i < arena.Sim.Content.Combat.ThinkIntervalTicks * 2; i++)
        {
            arena.Sim.Step();
        }

        IReadOnlyList<SquadRecord> squads = Squads.All(arena.Sim);
        Assert.Contains(squads, s => s.Party == BattleArena.PlayerParty);
        Assert.Contains(squads, s => s.Party == BattleArena.OrcParty);
        Assert.DoesNotContain(squads, Squads.IsGarrison);
        Assert.All(squads, s => Assert.Equal(-1, Squads.RallyTile(arena.Sim, arena.Sim.World!, s)));
    }

    /// <summary>Scenario 5 on the arena: the matrix, each cell over <see cref="Runs"/> rolls, a draw counting half.</summary>
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Category", "Simulation")]
    public void Scenario5NoCompositionOfEqualPriceDominates()
    {
        var wins = new int[_player.Length, _orcs.Length]; // in half-wins of the player's side
        var cells = new List<(int P, int O, int Seed)>();
        for (int p = 0; p < _player.Length; p++)
        {
            for (int o = 0; o < _orcs.Length; o++)
            {
                for (int seed = 0; seed < Runs; seed++)
                {
                    cells.Add((p, o, seed));
                }
            }
        }

        var outcomes = new ArenaOutcome[cells.Count];
        Parallel.For(0, cells.Count, i => outcomes[i] = new BattleArena(_player[cells[i].P], _orcs[cells[i].O], cells[i].Seed).Run());
        for (int i = 0; i < cells.Count; i++)
        {
            wins[cells[i].P, cells[i].O] += outcomes[i].Winner + 1;
        }

        var table = new StringBuilder("player \\ orcs (‰ won by the player): ");
        table.AppendJoin(" | ", _orcs.Select(o => o.Name)).AppendLine();
        var failures = new List<string>();
        for (int p = 0; p < _player.Length; p++)
        {
            int[] row = [.. Enumerable.Range(0, _orcs.Length).Select(o => wins[p, o] * 1000 / (2 * Runs))];
            int total = Enumerable.Range(0, _orcs.Length).Sum(o => wins[p, o]) * 1000 / (2 * Runs * _orcs.Length);
            table.Append(_player[p].Name).Append(": ").AppendJoin(" | ", row).Append(_inv, $" — over the matrix {total}").AppendLine();
            if (total > 650)
            {
                failures.Add($"{_player[p].Name} wins {total} ‰ of the matrix");
            }

            if (row.Min() > 450)
            {
                failures.Add($"{_player[p].Name} loses to no composition (least {row.Min()} ‰)");
            }
        }

        for (int o = 0; o < _orcs.Length; o++)
        {
            int total = 1000 - (Enumerable.Range(0, _player.Length).Sum(p => wins[p, o]) * 1000 / (2 * Runs * _player.Length));
            table.Append(_inv, $"orcs {_orcs[o].Name}: over the matrix {total}").AppendLine();
        }

        table.Append(_inv, $"ticks: mean {(long)outcomes.Average(r => r.Ticks)}, max {outcomes.Max(r => r.Ticks)}");
        output.WriteLine(table.ToString());
        Assert.True(failures.Count == 0, string.Join("; ", failures) + Environment.NewLine + table);
    }
}
