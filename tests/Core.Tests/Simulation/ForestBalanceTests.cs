using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.Tiles;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Sim;

/// <summary>
/// The forest stand (P-70, 24.10.2026, owner's note "lumberjacks never plant"): twenty lumberjacks fell for a hundred
/// days around a campfire with two storages whose wood is taken away every few hours (an endless demand) and whose food
/// is topped up (nobody leaves hungry). Replanting every felled tree keeps the forest of the territory: at the end it
/// holds about as many trees as at the start, while the same run with planting at 0 clears it. Category
/// <c>Simulation</c> (seconds per run).
/// </summary>
public sealed class ForestBalanceTests(ITestOutputHelper output)
{
    private const ulong Seed = 1001; // the bot scenario's map
    private const int MapSize = 256;
    private const int Lumberjacks = 20;
    private const int Days = 100;
    private const int ControlDays = 20;
    private const int SinkEveryTicks = 1000;

    private sealed record ForestRun(int[] TreesByDay, int StumpsAtEnd, int SaplingsAtEnd, long Wood);

    private static ForestRun Run(bool plant, int days)
    {
        Simulation sim = Simulation.CreateNewGame(Jobs.JobTestWorld.Quiet, new NewGameOptions(Seed, MapSize, Difficulty.Peaceful));
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        EntityId[] storages = [Build(sim, "storage"), Build(sim, "storage", minDistance: 4)];
        sim.Enqueue(new SetStockLimitCommand("wood", -1)); // chop without a stock limit (wave 1b): the forest is what is measured
        var lumberjacks = new List<EntityId>();
        for (int i = 0; i < Lumberjacks; i++)
        {
            lumberjacks.Add(Residents.ResidentTestWorld.Spawn(sim, "lumberjack"));
            if (!plant)
            {
                sim.Enqueue(new SetWorkPriorityCommand(lumberjacks[^1], "plant", 0));
            }
        }

        // Nothing but felling and planting: the other job types at 0.
        foreach (EntityId lumberjack in lumberjacks)
        {
            foreach (JobKind kind in JobKinds.WorkTypes.Where(k => k is not (JobKind.Chop or JobKind.Plant or JobKind.Train)))
            {
                sim.Enqueue(new SetWorkPriorityCommand(lumberjack, JobKinds.NameOf(kind), 0));
            }
        }

        sim.Step();
        GameWorld world = sim.World!;
        int ticksPerDay = sim.Calendar.TicksPerDay;
        Assert.True(sim.Content.TryGetId("wood", out DefId wood));
        var trees = new List<int> { BotSimulation.TerritoryTrees(sim) };
        while (sim.Tick < (long)days * ticksPerDay)
        {
            sim.Step();
            if (sim.Tick % SinkEveryTicks == 0)
            {
                foreach (EntityId storage in storages)
                {
                    ref Core.Heroes.Inventory stock = ref world.Inventories.Get(storage);
                    stock = stock.Remove(wood, stock.Count(wood), out _);
                }
            }

            if (sim.Now.TickOfDay == 0)
            {
                trees.Add(BotSimulation.TerritoryTrees(sim));
                foreach (EntityId storage in storages)
                {
                    // A day's food for everybody, half in each storage.
                    Jobs.JobTestWorld.Fill(sim, storage, "berries", Lumberjacks * sim.Content.Economy.FoodPerResidentPerDay / storages.Length);
                }
            }
        }

        Assert.Equal(Lumberjacks, world.Residents.Count); // nobody left
        var stumps = new List<int>();
        var saplings = new List<int>();
        world.Tiles.CollectFlora(FloraState.Stump, stumps);
        world.Tiles.CollectFlora(FloraState.Sapling, saplings);
        world.Tiles.CollectFlora(FloraState.Young, saplings);
        return new ForestRun([.. trees], stumps.Count, saplings.Count, world.Ledger.Get(Core.Economy.LedgerFlow.Gathered, wood));
    }

    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-NPC-06")]
    public void TwentyLumberjacksKeepTheForestOfTheTerritoryForAHundredDays()
    {
        ForestRun replanting = Run(plant: true, Days);
        ForestRun clearing = Run(plant: false, ControlDays);
        output.WriteLine($"replanting: trees {string.Join(" ", replanting.TreesByDay)}, wood {replanting.Wood}, "
            + $"stumps {replanting.StumpsAtEnd}, saplings {replanting.SaplingsAtEnd}");
        output.WriteLine($"planting at 0: trees {string.Join(' ', clearing.TreesByDay.Where((_, d) => d % 10 == 0))}, wood {clearing.Wood}, "
            + $"stumps {clearing.StumpsAtEnd}, saplings {clearing.SaplingsAtEnd}");

        int start = replanting.TreesByDay[0];
        Assert.Equal(start, clearing.TreesByDay[0]);
        Assert.True(replanting.Wood > 100L * Days * Lumberjacks / 2, $"Only {replanting.Wood} wood in {Days} days.");

        // Replanted, the territory is never cleared: it dips while the first saplings grow (they take days, the felling
        // does not wait; on seed 1001 to 13 of 78 trees on day 7), then holds most of its trees standing (60 to 78 from
        // day 13 on) with the rest growing as saplings, and
        // the standing trees and the saplings together are more than at the start (the lumberjacks also fell in the
        // search margin outside the territory, but plant inside it).
        Assert.All(replanting.TreesByDay, t => Assert.True(t >= start / 8, $"{t} of {start} trees left."));
        Assert.All(replanting.TreesByDay.Skip(15), t => Assert.True(t >= start / 2, $"{t} of {start} trees left after the first saplings grew."));
        int[] late = [.. replanting.TreesByDay.Skip(Days - 30)];
        Assert.True(late.Sum() >= late.Length * start * 3 / 4, $"Only {late.Average():0} of {start} trees on average in the last 30 days.");
        Assert.True(replanting.TreesByDay[^1] + replanting.SaplingsAtEnd >= start,
            $"{replanting.TreesByDay[^1]} trees and {replanting.SaplingsAtEnd} saplings of {start} trees after {Days} days.");

        // Without planting the same felling clears it within days.
        Assert.True(clearing.TreesByDay[^1] < start / 4, $"Without planting {clearing.TreesByDay[^1]} of {start} trees are left.");
        Assert.Equal(0, clearing.SaplingsAtEnd);
    }
}
