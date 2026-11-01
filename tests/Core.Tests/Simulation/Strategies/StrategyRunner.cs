using System.Collections.Concurrent;
using Core.Sim;
using Core.WorldGen;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Plays one strategy on a new game (design audit, stage 1A): the real data, a map of the given seed and size, the hero
/// alone with an empty backpack, exactly as the game starts. Every <see cref="HeroTicks"/> the hero's task goes on, every
/// <see cref="DecisionTicks"/> the strategy decides; every tick the metrics collect the events. An exception of the
/// simulation ends the run as a <c>crash</c> bug.
/// </summary>
internal static class StrategyRunner
{
    /// <summary>Ticks between two decisions of the strategy (5 game seconds: a player glancing at the screen).</summary>
    public const int DecisionTicks = 50;

    /// <summary>Ticks between two updates of the hero's task.</summary>
    public const int HeroTicks = 10;

    private static readonly ConcurrentDictionary<(ulong Seed, int Size), Lazy<WorldMap>> _maps = new();

    /// <summary>The generated map of a seed and size, shared between runs (maps never change after generation).</summary>
    public static WorldMap Map(ulong seed, int size) =>
        _maps.GetOrAdd((seed, size), key => new Lazy<WorldMap>(() => WorldGenerator.Generate(new WorldGenRequest(key.Seed, key.Size, SimTestData.Real.WorldGen)))).Value;

    /// <summary>A new game of the real data on the shared map.</summary>
    public static Simulation NewGame(ulong seed, int size, Difficulty difficulty) =>
        Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(seed, size, difficulty), null, Map(seed, size));

    /// <summary>Plays <paramref name="entry"/> for <paramref name="days"/> game days; <paramref name="trace"/> sees every decision.</summary>
    public static AuditRun Run(StrategyEntry entry, ulong seed, int size, Difficulty difficulty, int days, Action<BotContext>? trace = null)
    {
        Simulation sim = NewGame(seed, size, difficulty);
        ulong botSeed = seed * 1_000_003UL;
        foreach (char c in entry.Name)
        {
            botSeed = (botSeed * 31) + c;
        }

        var bot = new BotContext(sim, botSeed);
        var metrics = new RunMetrics(bot, entry.Name, seed, difficulty);
        IStrategy strategy = entry.Create();
        long end = (long)days * sim.Calendar.TicksPerDay;
        while (sim.Tick < end)
        {
            if (sim.Tick % HeroTicks == 0)
            {
                bot.UpdateHero();
            }

            if (sim.Tick % DecisionTicks == 0)
            {
                bot.BeginDecision();
                strategy.Act(bot);
                metrics.Sample();
                trace?.Invoke(bot);
            }

            try
            {
                sim.Step();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                metrics.Bug("crash", $"{e.GetType().Name}: {e.Message} at {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
                break;
            }

            metrics.AfterTick();
            if (SaveCheckDays > 0 && sim.Now.TickOfDay == 0 && sim.Now.Day % SaveCheckDays == 0)
            {
                CheckSaveLoad(sim, metrics);
            }
        }

        return metrics.Finish(days);
    }

    /// <summary>Every this many days the run is saved, loaded and both go on together for a while (<c>DESIGN_AUDIT_SAVECHECK=n</c>; 0: never).</summary>
    public static int SaveCheckDays { get; } =
        int.TryParse(Environment.GetEnvironmentVariable("DESIGN_AUDIT_SAVECHECK"), out int days) ? days : 0;

    /// <summary>Ticks the loaded copy and the run go on side by side (no bot orders meanwhile).</summary>
    private const int SaveCheckTicks = 200;

    // Save, load, compare the bytes and the subsystem hashes; then both step side by side, compared every 25 ticks. Any
    // difference or exception is a "save" bug of the run (the run itself goes on).
    private static void CheckSaveLoad(Simulation sim, RunMetrics metrics)
    {
        try
        {
            byte[] bytes = Core.Save.SaveGame.ToBytes(sim);
            Core.Save.SaveLoadResult loaded = Core.Save.SaveGame.Read(bytes, sim.Content);
            if (!loaded.Succeeded || loaded.Simulation is not { } copy)
            {
                metrics.Bug("save", "the save does not load: " + loaded.Error?.Message);
                return;
            }

            if (!bytes.AsSpan().SequenceEqual(Core.Save.SaveGame.ToBytes(copy)))
            {
                metrics.Bug("save", "the loaded game saves to other bytes");
            }

            for (int i = 1; i <= SaveCheckTicks; i++)
            {
                sim.Step();
                copy.Step();
                metrics.AfterTick();
                if (i % 25 == 0 && sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is { } mismatch)
                {
                    metrics.Bug("save", $"{SaveCheckTicks} ticks after a load the game differs in '{mismatch}' (tick {sim.Tick})");
                    return;
                }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            metrics.Bug("save", $"{e.GetType().Name}: {e.Message}");
        }
    }
}
