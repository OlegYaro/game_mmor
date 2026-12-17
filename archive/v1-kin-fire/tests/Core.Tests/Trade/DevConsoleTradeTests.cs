using Core.DevConsole;
using Core.Entities;
using Core.Logging;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Trade;
using static Core.Tests.Trade.TradeTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Trade;

/// <summary>The trade console commands (M5 slice C2, NFR-07; step 2 wave 2.4б, CUT-12): caravan and trade (a negative count sells).</summary>
public sealed class DevConsoleTradeTests
{
    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, sim.Content, Path.GetTempPath()));

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-07")]
    public void CaravanShowsTheScheduleAndNowMakesOneStand()
    {
        (Simulation sim, _, int village) = NewTradeTown(gold: 50);
        ConsoleType console = Console(sim);

        ConsoleResult idle = console.Execute("caravan");
        Assert.True(idle.Success, idle.Text);
        Assert.Equal(["caravan: none at the storage; next sets out at tick " + (TradeData.FirstCaravanDay * sim.Calendar.TicksPerDay).ToString(System.Globalization.CultureInfo.InvariantCulture), "  a caravan could set out now"], idle.Lines);
        Assert.False(console.Execute("caravan later").Success);

        ConsoleResult now = console.Execute("caravan now");
        Assert.True(now.Success, now.Text);
        Assert.Equal(new DevCaravanCommand(), Assert.Single(sim.PendingCommands).Command);
        sim.Step();

        ConsoleResult shown = console.Execute("caravan");
        Assert.True(shown.Success, shown.Text);
        Assert.StartsWith($"caravan 1 of human from settlement {village} at ", shown.Lines[0], StringComparison.Ordinal);
        Assert.EndsWith($"leaves in {TradeData.StandTicks} ticks; your gold 50", shown.Lines[0], StringComparison.Ordinal);

        // Constant prices per ten; the humans are friends at the start (relation 20), so buying is 10 % cheaper.
        Assert.Contains("  wood: buy 26, sell 2 per 10; you have 0", shown.Lines);
        Assert.Contains("  wheat: buy 54, sell 4 per 10; you have 0", shown.Lines);
        Assert.Contains("  sword: buy 1350, sell 105 per 10; not before a later era; you have 0", shown.Lines);
        Assert.Equal(1 + TradeData.Goods.Count, shown.Lines.Count);
        Assert.DoesNotContain(shown.Lines, l => l.Contains("specialist", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-07")]
    public void TradeQueuesTheOneCommandAndANegativeCountSells()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 50);
        JobTestWorld.Fill(sim, storage, "stone", 4);
        ArriveNow(sim);
        ConsoleType console = Console(sim);

        Assert.Equal($"buy 10 wood queued for tick {sim.Tick + 1} (26 gold)", console.Execute("trade wood 10").Text);
        Assert.Equal($"sell 5 stone queued for tick {sim.Tick + 1} (would be refused now: no_items)", console.Execute("trade stone -5").Text);
        Assert.Equal($"sell 4 stone queued for tick {sim.Tick + 1} (1 gold)", console.Execute("trade stone -4").Text);
        Assert.Equal([new TradeCommand("wood", 10), new TradeCommand("stone", -5), new TradeCommand("stone", -4)],
            sim.PendingCommands.Select(p => p.Command));

        Assert.False(console.Execute("trade gold 1").Success);
        Assert.False(console.Execute("trade wood 0").Success);
        Assert.False(console.Execute("trade wood 10001").Success);
        Assert.False(console.Execute("trade wood").Success);
        Assert.False(console.Execute("buy wood 10").Success); // the old commands are gone
        Assert.False(console.Execute("sell stone 4").Success);
        Assert.False(console.Execute("hire healer").Success);
        sim.Step();
        Assert.Equal(10, JobTestWorld.Stored(sim, storage, "wood"));
        Assert.Equal(0, JobTestWorld.Stored(sim, storage, "stone"));
    }
}
