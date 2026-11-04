using System.Globalization;
using Core.Factions;
using Core.Sim;
using Core.Trade;

namespace Core.DevConsole;

/// <summary>Console commands of the trade (M5 slices C2-C4, NFR-07): caravan, buy, sell, hire, poach.</summary>
internal static partial class BuiltInCommands
{
    private static void RegisterTrade(DevConsole console)
    {
        console.Register("caravan", "caravan [now]",
            "Show the trade partner (the town's market the hero stands at, else the caravan at the storage: goods, prices, specialists, purse) or when the next caravan sets out; 'now' makes one stand at the storage at once (developer, runs next tick, recorded in replays).",
            CaravanInfo);
        console.Register("buy", "buy <item> <count>", "Buy goods from the trade partner (town's market or caravan) for gold (runs next tick, recorded in replays).",
            (c, a) => Deal(c, a, "buy"));
        console.Register("sell", "sell <item> <count>", "Sell goods to the trade partner (town's market or caravan) for gold (runs next tick, recorded in replays).",
            (c, a) => Deal(c, a, "sell"));
        console.Register("hire", "hire <profession>", "Hire a specialist of the trade partner (town's market or caravan) for gold (runs next tick, recorded in replays).",
            Hire);
        console.Register("poach", "poach [<profession>]",
            "Without a profession: the specialists of the town whose market the hero stands at (price, how many, why not). With one: talk a specialist into moving for gold (relation -5; runs next tick, recorded in replays).",
            Poach);
    }

    private static ConsoleResult Poach(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count > 1)
        {
            return ConsoleResult.Fail("Usage: poach [<profession>]");
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (args.Count == 0)
        {
            TradePartner? partner = TradePartners.Current(sim);
            List<string> lines =
            [
                partner is { Kind: TradePartnerKind.Town }
                    ? string.Create(inv, $"poaching in settlement {partner.Settlement} of {FactionIds.NameOf(sim.Content, partner.Faction)}; your gold {TradeRules.GoldOf(sim)}")
                    : "poaching: the hero is at no town's market",
            ];
            foreach (PoachOffer offer in PoachRules.Offers(sim))
            {
                string why = offer.Refusal == TradeRefusal.None ? "can poach" : TradeRefusals.NameOf(offer.Refusal);
                lines.Add(string.Create(inv, $"  {offer.Profession}: {offer.Price} gold, {offer.Count} in town; {why}"));
            }

            return ConsoleResult.Ok(lines);
        }

        if (sim.Content.Trade.SpecialistOf(args[0]) is null)
        {
            string known = string.Join(", ", sim.Content.Trade.Specialists.Select(s => s.Profession));
            return ConsoleResult.Fail($"Towns have no '{args[0]}' specialists (one of: {known}).");
        }

        TradeRefusal refusal = PoachRules.Check(sim, args[0], out int price, out _);
        PendingCommand pending = sim.Enqueue(new PoachCommand(args[0]));
        string outlook = refusal == TradeRefusal.None
            ? string.Create(inv, $"{price} gold")
            : $"would be refused now: {TradeRefusals.NameOf(refusal)}";
        return ConsoleResult.Ok(string.Create(inv, $"poach {args[0]} queued for tick {pending.ExecuteTick} ({outlook})"));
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

        string closed = view.Closed == TradeRefusal.None ? string.Empty : $"; closed: {TradeRefusals.NameOf(view.Closed)}";
        List<string> lines =
        [
            view.Kind == TradePartnerKind.Town
                ? string.Create(inv,
                    $"market of {view.RaceId} settlement {view.Source} at {view.X},{view.Y}, full again in {view.TicksLeft} ticks; purse {view.Purse}, your gold {view.Gold}{closed}")
                : string.Create(inv,
                    $"caravan {view.Id} of {view.RaceId} from settlement {view.Source} at {view.X},{view.Y}, leaves in {view.TicksLeft} ticks; purse {view.Purse}, your gold {view.Gold}"),
        ];
        foreach (TradeGoodView good in view.Goods)
        {
            string stock = good.Carried ? string.Create(inv, $"{good.Stock} for sale") : good.NotYet ? "not before a later era" : "not carried";
            string lot = good.Lot > 1 ? string.Create(inv, $" per {good.Lot}") : string.Empty;
            string mark = good.Regional < 0 ? " (cheap here)" : good.Regional > 0 ? " (wanted here)" : string.Empty;
            lines.Add(string.Create(inv, $"  {good.Item}: buy {good.BuyPrice}, sell {good.SellPrice}{lot}, price {good.PricePermille}‰{mark}; {stock}; you have {good.Owned}"));
        }

        foreach (TradeSpecialistView specialist in view.Specialists)
        {
            lines.Add(string.Create(inv, $"  specialist {specialist.Profession}: {specialist.Price} gold"));
        }

        return ConsoleResult.Ok(lines);
    }

    private static ConsoleResult Deal(DevConsoleContext context, IReadOnlyList<string> args, string verb)
    {
        string usage = $"Usage: {verb} <item> <count>";
        if (args.Count != 2)
        {
            return ConsoleResult.Fail(usage);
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

        if (!TryParseInt(args[1], out int count) || count < 1 || count > TradeRules.MaxDealCount)
        {
            return ConsoleResult.Fail(string.Create(inv, $"The count must be a whole number from 1 to {TradeRules.MaxDealCount}. {usage}"));
        }

        ISimCommand command = verb == "buy" ? new TradeBuyCommand(args[0], count) : new TradeSellCommand(args[0], count);
        TradeRefusal refusal = verb == "buy" ? TradeRules.CheckBuy(sim, args[0], count, out int total) : TradeRules.CheckSell(sim, args[0], count, out total);
        PendingCommand pending = sim.Enqueue(command);
        string outlook = refusal == TradeRefusal.None
            ? string.Create(inv, $"{total} gold")
            : $"would be refused now: {TradeRefusals.NameOf(refusal)}";
        return ConsoleResult.Ok(string.Create(inv, $"{verb} {count} {args[0]} queued for tick {pending.ExecuteTick} ({outlook})"));
    }

    private static ConsoleResult Hire(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 1)
        {
            return ConsoleResult.Fail("Usage: hire <profession>");
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        if (sim.Content.Trade.SpecialistOf(args[0]) is null)
        {
            string known = string.Join(", ", sim.Content.Trade.Specialists.Select(s => s.Profession));
            return ConsoleResult.Fail($"Caravans bring no '{args[0]}' (one of: {known}).");
        }

        TradeRefusal refusal = TradeRules.CheckHire(sim, args[0], out int price);
        PendingCommand pending = sim.Enqueue(new HireSpecialistCommand(args[0]));
        string outlook = refusal == TradeRefusal.None
            ? string.Create(CultureInfo.InvariantCulture, $"{price} gold")
            : $"would be refused now: {TradeRefusals.NameOf(refusal)}";
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture, $"hire {args[0]} queued for tick {pending.ExecuteTick} ({outlook})"));
    }
}
