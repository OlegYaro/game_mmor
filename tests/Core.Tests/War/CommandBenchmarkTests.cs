using System.Diagnostics;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// NFR-02 for command mode (slice C5, <c>docs/research/command-mode.md</c> "Проверки"): 64 fighters given one
/// <c>command_move</c> all set off within 3 ticks, and none of those ticks takes more than 8 ms. Excluded with
/// <c>--filter "Category!=Benchmark"</c>; the budget is for Release.
/// </summary>
public sealed class CommandBenchmarkTests(ITestOutputHelper output)
{
    private const int Fighters = 64;
    private const int SetOffTicks = 3;
    private const double MaxTickMilliseconds = 8.0;

    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Category", "Benchmark")]
    public void SixtyFourFightersSetOffWithinThreeTicksOfEightMilliseconds()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(1, 256));
        GameWorld world = sim.World!;
        Position heroAt = sim.Positions.Get(world.HeroEntity);
        (int cx, int cy) = (heroAt.TileX, heroAt.TileY);
        var fighters = new List<EntityId>();
        for (int i = 0; i < Fighters; i++)
        {
            (int x, int y) = PassableNear(sim, cx - 4 + (i % 8), cy - 4 + (i / 8));
            fighters.Add(Spawn(sim, i % 4 == 3 ? "unit_archer" : "unit_guard", FactionIds.Player, x, y));
        }

        var units = new UnitSelection(fighters);
        sim.Step(); // the connectivity map

        // Warm-up order (JIT, path search buffers), then everyone stands again.
        (int wx, int wy) = PassableAt(sim, cx, cy, 6);
        sim.Enqueue(new CommandMoveCommand(units, wx, wy));
        sim.Step(3);
        sim.Enqueue(new CommandHoldCommand(units));
        StepUntil(sim, () => fighters.All(f => !world.Movers.Get(f).IsMoving), 50);

        (int gx, int gy) = PassableAt(sim, cx, cy, 24);
        Position[] start = fighters.Select(f => sim.Positions.Get(f)).ToArray();
        sim.Enqueue(new CommandMoveCommand(units, gx, gy));
        double worst = 0;
        int ticksToSetOff = -1;
        for (int t = 1; t <= SetOffTicks; t++)
        {
            long begin = Stopwatch.GetTimestamp();
            sim.Step();
            worst = Math.Max(worst, Stopwatch.GetElapsedTime(begin).TotalMilliseconds);
            if (ticksToSetOff < 0 && Enumerable.Range(0, Fighters).All(i => sim.Positions.Get(fighters[i]) != start[i]))
            {
                ticksToSetOff = t;
            }
        }

        int moved = Enumerable.Range(0, Fighters).Count(i => sim.Positions.Get(fighters[i]) != start[i]);
        output.WriteLine($"{Fighters} fighters ordered {Math.Max(Math.Abs(gx - cx), Math.Abs(gy - cy))} tiles away: {moved} moving after {SetOffTicks} ticks "
            + $"(all after {ticksToSetOff}), worst tick {worst:F2} ms");
        Assert.All(fighters, f => Assert.Equal(CombatOrderKind.Move, world.CombatOrders.Get(f).Kind));
        Assert.Equal(Fighters, moved);
        Assert.InRange(worst, 0.0, MaxTickMilliseconds);
    }
}
