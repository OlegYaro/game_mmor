using System.Globalization;
using Core.Factions;
using Core.Sim;
using Core.Trade;

namespace Core.DevConsole;

/// <summary>Console commands of the trade (M5 slice C2, NFR-07): caravan, trade (step 2 wave 2.4б, CUT-12: one command for both ways).</summary>
internal static partial class BuiltInCommands
{
    private static void RegisterTrade(DevConsole console)
    {
        console.Register("caravan", "caravan [now]",
            "Show the caravan at the storage (goods and their constant prices per ten) or when the next caravan sets out; 'now' makes one stand at the storage at once (developer, runs next tick, recorded in replays).",
            CaravanInfo);
        console.Register("trade", "trade <item> <count>",
            "Trade with the caravan for gold: a positive count buys, a negative one sells (runs next tick, recorded in replays).", Deal);
    }

    private static ConsoleResult CaravanInfo(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count > 1 || (args.Count == 1 && args[0] != "now"))
        {
            return ConsoleResult.Fail("Usage: caravan [now]");
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (args.Count == 1)
        {
            PendingCommand pending = sim.Enqueue(new DevCaravanCommand());
            return ConsoleResult.Ok(string.Create(inv, $"caravan now queued for tick {pending.ExecuteTick} (see 'caravan')"));
        }

        CaravanView? view = TradeView.Build(sim);
        if (view is null)
        {
            List<string> idle = [string.Create(inv, $"caravan: none at the storage; next sets out at tick {CaravanRules.NextDepartureTick(sim)}")];
            foreach (CaravanRecord coming in world.Factions.Caravans)
            {
                idle.Add(string.Create(inv,
                    $"  caravan {coming.Id} of {FactionIds.NameOf(sim.Content, coming.Faction)} from settlement {coming.Source} arrives at tick {coming.ArriveTick}"));
            }

            string why = CaravanRules.WhyNoCaravan(sim, out _);
            idle.Add(why.Length == 0 ? "  a caravan could set out now" : $"  none could set out now: {why}");
            return ConsoleResult.Ok(idle);
        }

        List<string> lines =
        [
            string.Create(inv, $"caravan {view.Id} of {view.RaceId} from settlement {view.Source} at {view.X},{view.Y}, leaves in {view.TicksLeft} ticks; your gold {view.Gold}"),
        ];
        foreach (TradeGoodView good in view.Goods)
        {
            string offered = good.NotYet ? "; not before a later era" : string.Empty;
            lines.Add(string.Create(inv, $"  {good.Item}: buy {good.BuyPrice}, sell {good.SellPrice} per 10{offered}; you have {good.Owned}"));
        }

        return ConsoleResult.Ok(lines);
    }

    private static ConsoleResult Deal(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string Usage = "Usage: trade <item> <count> (a negative count sells)";
        if (args.Count != 2)
        {
            return ConsoleResult.Fail(Usage);
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (sim.Content.Trade.GoodOf(args[0]) is null)
        {
            string known = string.Join(", ", sim.Content.Trade.Goods.Select(g => g.Item));
            return ConsoleResult.Fail($"Caravans do not trade '{args[0]}' (one of: {known}).");
        }

        if (!TryParseInt(args[1], out int count) || count == 0 || count < -TradeRules.MaxDealCount || count > TradeRules.MaxDealCount)
        {
            return ConsoleResult.Fail(string.Create(inv, $"The count must be a whole number from 1 to {TradeRules.MaxDealCount} or from -{TradeRules.MaxDealCount} to -1. {Usage}"));
        }

        TradeRefusal refusal = TradeRules.Check(sim, args[0], count, out int total);
        PendingCommand pending = sim.Enqueue(new TradeCommand(args[0], count));
        string verb = count > 0 ? "buy" : "sell";
        string outlook = refusal == TradeRefusal.None
            ? string.Create(inv, $"{total} gold")
            : $"would be refused now: {TradeRefusals.NameOf(refusal)}";
        return ConsoleResult.Ok(string.Create(inv, $"{verb} {Math.Abs(count)} {args[0]} queued for tick {pending.ExecuteTick} ({outlook})"));
    }
}
