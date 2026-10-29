using System.Diagnostics;
using System.Globalization;
using Core.Entities;
using Core.Factions;
using Core.Save;
using Core.Sim;
using Core.Tests.War;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Sim;

/// <summary>
/// NFR-03 (memory ≤ 2 GB on a large world; M5 acceptance, ADR 0015 C6): a 1024² game (the menu's size) and a 2048² game (the default, MVP.md) with the whole map explored, a village
/// with storages and houses, 100 residents (the data's limit) going about their work and 300 orc fighters standing in four
/// camps away from it, run for a third of a game day with a save in the middle. Measured: the managed heap the game holds
/// (<see cref="GC.GetTotalMemory(bool)"/> after a full collection, before and after) and the process working set and its peak
/// (<see cref="Process"/>; macOS reports no peak). The process is the whole test host (the shared test maps and the content too), so the working set
/// is an upper bound of what the game needs; the limit is the requirement's 2 GiB. Excluded with
/// <c>--filter "Category!=Benchmark"</c>.
/// </summary>
public sealed class MemoryBenchmarkTests(ITestOutputHelper output)
{
    private const int ResidentCount = 100;
    private const int Creatures = 300;
    private const int Ticks = 3000;
    private const long Limit = 2L * 1024 * 1024 * 1024;

    [Theory]
    [Trait("Req", "NFR-03")]
    [Trait("Req", "NFR-01")]
    [Trait("Category", "Benchmark")]
    [InlineData(1024)]
    [InlineData(2048)]
    public void AGameWithAHundredResidentsAndThreeHundredCreaturesStaysUnderTwoGigabytes(int size)
    {
        long heapBefore = GC.GetTotalMemory(forceFullCollection: true);
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(1, size));
        GameWorld world = sim.World!;
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "storage");
        for (int i = 0; i < 6; i++)
        {
            Build(sim, "house");
        }

        Residents.ResidentTestWorld.StoreFood(sim, storage, 800);
        for (int i = world.Residents.Count; i < ResidentCount; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();
        Assert.Equal(ResidentCount, world.Residents.Count);

        // 300 orc fighters in four camps of 75, 120 tiles from the start on the diagonals (they stand, nobody fights).
        Position heroAt = sim.Positions.Get(world.HeroEntity);
        (int cx, int cy) = (heroAt.TileX, heroAt.TileY);
        int spawned = 0;
        foreach ((int dx, int dy) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
        {
            int ax = Math.Clamp(cx + (dx * 120), 20, size - 21);
            int ay = Math.Clamp(cy + (dy * 120), 20, size - 21);
            for (int i = 0; i < Creatures / 4; i++)
            {
                (int x, int y) = CombatTestWorld.PassableNear(sim, ax + (i % 9) - 4, ay + (i / 9) - 4);
                if (world.Tiles.GetOccupant(x, y) == EntityId.None)
                {
                    CombatTestWorld.Spawn(sim, i % 4 == 3 ? "orc_archer" : "orc_warrior", CombatTestWorld.Orc, x, y);
                    spawned++;
                }
            }
        }

        int fighters = world.Combatants.Count;
        long saveBytes = 0;
        var stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < Ticks; i++)
        {
            sim.Step();
            if (i == Ticks / 2)
            {
                byte[] bytes = SaveGame.ToBytes(sim);
                saveBytes = bytes.Length;
                Assert.True(SaveGame.Read(bytes, sim.Content).Succeeded);
            }
        }

        stopwatch.Stop();
        long heapAfter = GC.GetTotalMemory(forceFullCollection: true);
        using Process process = Process.GetCurrentProcess();
        process.Refresh();
        long workingSet = process.WorkingSet64;
        long peak = process.PeakWorkingSet64;
        CultureInfo inv = CultureInfo.InvariantCulture;
        output.WriteLine(string.Create(inv,
            $"{size}² game, {world.Residents.Count} residents, {fighters} fighters ({spawned} orcs spawned), {Ticks} ticks in {stopwatch.Elapsed.TotalSeconds:F1} s "
            + $"({stopwatch.Elapsed.TotalMilliseconds / Ticks:F2} ms a tick): managed heap held by the game {Mib(heapAfter - heapBefore):F0} MiB, "
            + $"heap total {Mib(heapAfter):F0} MiB, working set {Mib(workingSet):F0} MiB, peak {(peak > 0 ? Mib(peak).ToString("F0", inv) + " MiB" : "n/a (not reported on this OS)")}, save {saveBytes / 1024.0:F0} KiB"));
        GC.KeepAlive(sim);

        Assert.True(spawned >= Creatures * 9 / 10, $"only {spawned} orcs found a free tile");
        // The process is shared with other tests, which may free memory between the two measurements: only the upper bound
        // of the game's own heap is meaningful (the total heap and the working set below are bounded from both sides).
        Assert.True(heapAfter - heapBefore <= Limit, $"the game holds {Mib(heapAfter - heapBefore):F0} MiB of managed heap");
        Assert.InRange(heapAfter, 1, Limit);
        Assert.InRange(workingSet, 1, Limit);
        if (peak > 0)
        {
            Assert.InRange(peak, 1, Limit); // macOS reports no peak (0)
        }
    }

    private static double Mib(long bytes) => bytes / (1024.0 * 1024.0);
}
