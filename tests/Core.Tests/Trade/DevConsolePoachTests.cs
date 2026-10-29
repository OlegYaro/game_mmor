using Core.DevConsole;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.Trade;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Trade;

/// <summary>The poaching console command (M5 slice C4, NFR-07): <c>poach</c> lists the town's specialists, <c>poach &lt;profession&gt;</c> queues the command.</summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class DevConsolePoachTests
{
    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, sim.Content, Path.GetTempPath()));

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-NPC-14")]
    public void PoachListsTheTownsSpecialistsAndQueuesTheCommand()
    {
        (Simulation sim, EntityId _, SettlementRecord town) = PoachTests.PoachTown(level: 0, gold: 200);
        ConsoleType console = Console(sim);

        ConsoleResult shown = console.Execute("poach");
        Assert.True(shown.Success, shown.Text);
        Assert.Equal(
            [
                $"poaching in settlement {town.Id} of human; your gold 200",
                "  healer: 150 gold, 2 in town; can poach",
                "  blacksmith: 200 gold, 2 in town; can poach",
                "  armorer: 250 gold, 1 in town; last_specialist",
            ],
            shown.Lines);

        Assert.Equal($"poach healer queued for tick {sim.Tick + 1} (150 gold)", console.Execute("poach healer").Text);
        Assert.Equal($"poach armorer queued for tick {sim.Tick + 1} (would be refused now: last_specialist)", console.Execute("poach armorer").Text);
        Assert.Equal([new PoachCommand("healer"), new PoachCommand("armorer")], sim.PendingCommands.Select(p => p.Command));
        Assert.False(console.Execute("poach farmer").Success);
        Assert.False(console.Execute("poach healer blacksmith").Success);

        sim.Step();
        Assert.Contains("  healer: 187 gold, 1 in town; last_specialist", console.Execute("poach").Lines);
        TownTestWorld.HeroAway(sim, town);
        Assert.Equal("poaching: the hero is at no town's market", console.Execute("poach").Lines[0]);
    }
}
