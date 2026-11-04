using Core.DevConsole;
using Core.Entities;
using Core.Logging;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Trade;
using static Core.Tests.Trade.TradeTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Trade;

/// <summary>The trade console commands (M5 slice C2, NFR-07): caravan, buy, sell, hire.</summary>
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
        WithSpecialists(sim, "healer");

        ConsoleResult shown = console.Execute("caravan");
        Assert.True(shown.Success, shown.Text);
        Assert.StartsWith($"caravan 1 of human from settlement {village} at ", shown.Lines[0], StringComparison.Ordinal);
        Assert.EndsWith("leaves in 9000 ticks; purse 120, your gold 50", shown.Lines[0], StringComparison.Ordinal);
        Assert.Contains("  wood: buy 30, sell 3 per 10, price 1000‰; 60 for sale; you have 0", shown.Lines); // wave 3: a lot of ten at the market's price
        Assert.Contains("  wheat: buy 51, sell 6 per 10, price 800‰ (cheap here); 60 for sale; you have 0", shown.Lines);
        Assert.Contains("  sword: buy 150, sell 21, price 1000‰; not carried; you have 0", shown.Lines);
        Assert.Equal("  specialist healer: 180 gold", shown.Lines[^1]);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-NPC-14")]
    public void BuySellAndHireQueueTheCommands()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 50);
        JobTestWorld.Fill(sim, storage, "stone", 4);
        ArriveNow(sim);
        WithSpecialists(sim, "healer");
        ConsoleType console = Console(sim);

        Assert.Equal($"buy 10 wood queued for tick {sim.Tick + 1} (30 gold)", console.Execute("buy wood 10").Text);
        Assert.Equal($"sell 5 stone queued for tick {sim.Tick + 1} (would be refused now: no_items)", console.Execute("sell stone 5").Text);
        Assert.Equal($"hire healer queued for tick {sim.Tick + 1} (would be refused now: no_gold)", console.Execute("hire healer").Text);
        Assert.Equal([new TradeBuyCommand("wood", 10), new TradeSellCommand("stone", 5), new HireSpecialistCommand("healer")],
            sim.PendingCommands.Select(p => p.Command));

        Assert.False(console.Execute("buy gold 1").Success);
        Assert.False(console.Execute("buy wood 0").Success);
        Assert.False(console.Execute("sell wood").Success);
        Assert.False(console.Execute("hire farmer").Success);
        Assert.False(console.Execute("hire").Success);
        sim.Step();
        Assert.Equal(10, JobTestWorld.Stored(sim, storage, "wood"));
    }
}
