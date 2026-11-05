using Core.Save;
using Core.Sim;
using Core.Tests.Content;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Developer tool, not a check: plays the <c>design</c> bot to a developed town and writes it as a save file, so a person
/// can open it in the game and try the latest changes (tools/test-world.sh). Runs only with <c>TEST_WORLD_OUT=path</c>.
/// Environment: <c>TEST_WORLD_DAYS</c> (default 26), <c>TEST_WORLD_SEED</c> (default 1001), <c>TEST_WORLD_SIZE</c> (default 512),
/// <c>TEST_WORLD_STRATEGY</c> (default design).
/// </summary>
[Trait("Category", "DesignAudit")]
public sealed class TestWorldExport(ITestOutputHelper output)
{
    private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

    [Fact]
    public void WritesADevelopedTown()
    {
        string? path = Environment.GetEnvironmentVariable("TEST_WORLD_OUT");
        Assert.SkipUnless(!string.IsNullOrEmpty(path), "Set TEST_WORLD_OUT to write the test world (tools/test-world.sh).");

        int days = int.Parse(Env("TEST_WORLD_DAYS", "26"), System.Globalization.CultureInfo.InvariantCulture);
        ulong seed = ulong.Parse(Env("TEST_WORLD_SEED", "1001"), System.Globalization.CultureInfo.InvariantCulture);
        int size = int.Parse(Env("TEST_WORLD_SIZE", "512"), System.Globalization.CultureInfo.InvariantCulture);
        string name = Env("TEST_WORLD_STRATEGY", "design");
        StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == name);

        Simulation? played = null;
        AuditRun run = StrategyRunner.Run(entry, seed, size, Difficulty.Normal, days, bot => played = bot.Sim);
        Assert.NotNull(played);
        Assert.Empty(run.Bugs);

        byte[] bytes = SaveGame.ToBytes(played);
        SaveLoadResult loaded = SaveGame.Read(bytes, SimTestData.Real);
        Assert.True(loaded.Succeeded, "The test world does not load back, nothing is written.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path!))!);
        AtomicFile.WriteAllBytes(path!, bytes);
        output.WriteLine($"Residents {run.Last.Long("population")}, hero level {run.Last.Long("hero_level")}, buildings {run.Last.Get("buildings")}.");
        var factions = played.World!.Factions;
        output.WriteLine($"Camps: {factions.Settlements.Count(c => c.IsSubjugated)} subjugated of {factions.Settlements.Count(c => c.State != Core.Factions.SettlementState.Destroyed && c.Faction != 0)} standing; captives {factions.Captives.Count}; orders {factions.Orders.Count}.");
        output.WriteLine($"Test world: {name}, seed {seed}, {size}x{size}, day {days}, {bytes.Length} bytes -> {path}");
    }
}
