using Core.DevConsole;
using Core.Heroes;
using Core.Logging;
using Core.Sim;
using Core.Tests.Heroes;
using Core.Tests.Loot;
using Core.Tests.Sim;
using Core.WorldGen;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.DevConsoleTests;

/// <summary>The chest and ruins console command (NFR-07, K1): open.</summary>
[Collection(LootTestWorld.Collection)]
public sealed class DevConsolePoiTests
{
    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, SimTestData.Real, Path.GetTempPath()));

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WORLD-07")]
    public void OpenListsThePointsAndSendsTheHero()
    {
        Simulation sim = LootTestWorld.NewGame();
        ConsoleType console = Console(sim);
        PointOfInterest chest = LootTestWorld.First(PoiKind.Chest);
        PointOfInterest lair = LootTestWorld.First(PoiKind.Lair);

        ConsoleResult list = console.Execute("open");
        Assert.True(list.Success, list.Text);
        Assert.StartsWith($"chests and ruins: 0 of {LootTestWorld.Map.PointsOfInterest.Count} points opened, ", list.Lines[0], StringComparison.Ordinal);
        Assert.EndsWith("open range 1", list.Lines[0], StringComparison.Ordinal);
        Assert.Contains(list.Lines, l => l.StartsWith($"  chest at {chest.X},{chest.Y}: closed, ", StringComparison.Ordinal));

        Assert.False(console.Execute("open 1").Success);
        Assert.False(console.Execute("open a b").Success);
        Assert.Contains("no chest or ruins", console.Execute($"open {lair.X} {lair.Y}").Text, StringComparison.Ordinal);

        ConsoleResult open = console.Execute($"open {chest.X} {chest.Y}");
        Assert.True(open.Success, open.Text);
        Assert.Equal($"open {chest.X},{chest.Y} queued for tick 1 (see 'hero' for the result)", open.Text);
        Assert.Equal(new OpenPointOfInterestCommand(chest.X, chest.Y), Assert.Single(sim.PendingCommands).Command);

        sim.Step();
        Assert.Contains($"activity opening {chest.X},{chest.Y}", console.Execute("hero").Lines[2], StringComparison.Ordinal);
        HeroTestWorld.StepUntil(sim, () => sim.World!.Pois.IsOpenedAt(chest.X, chest.Y), limit: 2000);
        Assert.Equal(HeroStopReason.Opened, HeroTestWorld.HeroOf(sim).LastStop);
        Assert.Contains(console.Execute("open").Lines, l => l.StartsWith($"  chest at {chest.X},{chest.Y}: open, ", StringComparison.Ordinal));
        Assert.Contains("open already", console.Execute($"open {chest.X} {chest.Y}").Text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void OpenNeedsAHero()
    {
        ConsoleType console = Console(new Simulation(42, SimTestData.Real));
        Assert.False(console.Execute("open").Success);
        Assert.False(console.Execute("open 3 4").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WORLD-07")]
    public void LairListsTheExploredPlacesOfPower()
    {
        Simulation sim = LootTestWorld.NewGame();
        ConsoleType console = Console(sim);
        Assert.False(console.Execute("lair x").Success);
        ConsoleResult none = console.Execute("lair");
        Assert.True(none.Success, none.Text);
        Assert.StartsWith($"places of power: {Core.Loot.LairSites.All(sim).Count}, 0 explored, 0 taken; force near the hero", none.Lines[0], StringComparison.Ordinal);

        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        ConsoleResult list = console.Execute("lair");
        Assert.True(list.Success, list.Text);
        PointOfInterest lair = LootTestWorld.First(PoiKind.Lair);
        string kind = Core.Loot.LairSites.KindOf(sim, 0 + sim.World!.Map.PointsOfInterest.ToList().IndexOf(lair)).Id;
        Assert.Contains(list.Lines, l => l.StartsWith($"  {kind} at {lair.X},{lair.Y}", StringComparison.Ordinal) && l.Contains("guarded", StringComparison.Ordinal));
    }
}
