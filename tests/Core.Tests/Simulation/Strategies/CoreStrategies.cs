using Core.Buildings;
using Core.Content;
using Core.Entities;

namespace Core.Tests.Sim.Strategies;

/// <summary>Strategy 1: the hero stands; nothing is ever ordered.</summary>
internal sealed class IdleStrategy : StrategyBase
{
    public override string Name => "idle";

    public override string Description => "Ничего не делать: герой стоит, ни одной команды.";

    protected override void Decide(BotContext bot)
    {
    }
}

/// <summary>
/// What a settler strategy does (<see cref="SettlerStrategy"/>): the switches turn parts of the designed path off or on,
/// so one engine plays the design and the scenarios that look for shortcuts.
/// </summary>
internal sealed record SettlerOptions
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    /// <summary>Workers by the building's "+" (the game picks the nearest free resident) instead of the residents window.</summary>
    public bool Naive { get; init; }

    /// <summary>The hero gathers after the founding (false: only the campfire, storage and first house by hand).</summary>
    public bool HeroWorks { get; init; } = true;

    /// <summary>"Everyone to arms" once raiders are on the map.</summary>
    public bool CallToArms { get; init; }

    public bool Fields { get; init; } = true;

    /// <summary>Sawmill and stonecutter (lumber and blocks).</summary>
    public bool Workshops { get; init; } = true;

    public bool Mine { get; init; } = true;

    /// <summary>Posts a soldier into the outpost's garrison (its convoy hauls the ore home only with one).</summary>
    public bool PostOutpostSoldier { get; init; } = true;

    /// <summary>Smelter and forge on swords.</summary>
    public bool IronChain { get; init; } = true;

    /// <summary>A forge on bows (lumber from the sawmill), for archers.</summary>
    public bool Bows { get; init; }

    public bool Barracks { get; init; } = true;

    public bool Walls { get; init; } = true;

    /// <summary>Buys ore, ingots, swords and bows at every partner with the gold there is.</summary>
    public bool BuyMilitary { get; init; }

    /// <summary>Sells everything above a small reserve (else only the surplus of wood and stone).</summary>
    public bool SellAll { get; init; }

    /// <summary>Hires every specialist a partner offers.</summary>
    public bool HireSpecialists { get; init; }

    /// <summary>Walks to the nearest human town's market every <see cref="MarketEveryDays"/> days to sell.</summary>
    public bool MarketTrips { get; init; }

    public int MarketEveryDays { get; init; } = 2;

    public bool Raid { get; init; } = true;

    /// <summary>Soldiers before the own raid sets out.</summary>
    public int RaidSoldiers { get; init; } = 6;

    /// <summary>Earliest day of the own raid.</summary>
    public int RaidDay { get; init; } = 20;

    /// <summary>Most swordsmen and archers kept.</summary>
    public int Guards { get; init; } = 10;

    public int Archers { get; init; } = 4;
}

/// <summary>
/// The settler bot (strategy 4, "by design", and the scenarios built on it): camp by hand (campfire, storage, house),
/// residents come and take the auto professions, fields for the farmers, houses ahead of the newcomers, the town hall at 4
/// residents (village), sawmill and stonecutter, barracks, then at 8 residents the iron chain (mine on the nearest vein, an
/// outpost first when it lies outside, smelter, forge on swords), a wall ring with corner towers and a gate at 10, swordsmen
/// as the swords come, archers up the towers, the town hall II at 16; professions by the residents window (farmers for
/// food, miners and craftsmen for the finished buildings, the rest lumberjacks); the surplus of wood and stone goes to the
/// caravans; once enough soldiers stand the hero leads them on the nearest orc camp (plunder, then destroy). The hero chops
/// wood or quarries stone up to a stock cap whenever it has nothing else to do. <see cref="SettlerOptions"/> switch parts.
/// </summary>
internal sealed class SettlerStrategy(SettlerOptions options) : StrategyBase
{
    private static readonly Dictionary<string, int> _keepSurplus = new(StringComparer.Ordinal)
    {
        ["wood"] = 300, ["stone"] = 150, ["lumber"] = 80, ["stone_block"] = 60, ["ore"] = 100000, ["ingot"] = 100000, ["sword"] = 100000,
        ["bow"] = 100000, ["berries"] = 100000, ["vegetable"] = 100000, ["bread"] = 100000, ["wheat"] = 100000, ["flour"] = 100000,
    };

    private static readonly string[] _militaryGoods = ["sword", "bow", "ingot", "ore"];

    private readonly SettlerOptions _o = options;
    private bool _founded;
    private long _lastMarketDay = -100;

    public override string Name => _o.Name;

    public override string Description => _o.Description;

    protected override void Decide(BotContext bot)
    {
        if (!FoundCamp(bot) || (bot.Count("house") == 0 && !_founded))
        {
            if (bot.HasCenter && bot.Count("storage") > 0)
            {
                bot.TryPlace("house", 3, 30);
                Grind(bot, "wood", 30);
            }

            return;
        }

        _founded = true;
        HandInFood(bot);
        if (_o.Fields)
        {
            KeepFood(bot, heroForages: _o.HeroWorks);
        }

        KeepHousing(bot, spare: 2);
        KeepTownHall(bot);
        KeepStorage(bot);
        if (_o.CallToArms)
        {
            CallToArmsOnRaid(bot);
        }

        int workshops = ActiveCount(bot, "sawmill", "stonecutter", "smelter", "forge");
        int miners = ActiveCount(bot, "mine") * 2;
        if (!_o.Naive)
        {
            // A farmer feeds about six at base speed; one in four plus one leaves room for the walks and a raid's theft.
            int farmers = !_o.Fields || bot.Count("field") == 0 ? 1 : Math.Max(1, (bot.Population / 4) + 1);
            int stonemasons = Math.Max(1, bot.Population / 6);

            // Without the hero's axe a quarter of the residents (at least two) stay lumberjacks; the workshops get who is left.
            int lumberjacks = _o.HeroWorks ? 0 : Math.Max(2, bot.Population / 4);
            int free = bot.Population - bot.Soldiers() - farmers - stonemasons - miners - lumberjacks;
            KeepProfessions(bot, farmers, stonemasons, Math.Min(miners, Math.Max(0, free + miners)), Math.Min(workshops, Math.Max(0, free)));
        }

        if (bot.Era.Order >= 2)
        {
            Village(bot);
        }

        Trade(bot);
        bool raiding = RaidState is not RaidStage.None and not RaidStage.Done;
        if (_o.Raid && (raiding || (RaidState == RaidStage.None && bot.Day >= _o.RaidDay && bot.Soldiers() >= _o.RaidSoldiers && !bot.AlarmOn)))
        {
            RunRaid(bot);
            raiding = RaidState is not RaidStage.None and not RaidStage.Done;
        }

        if (!raiding && _o.MarketTrips && (OnTownTrip || bot.Day - _lastMarketDay >= _o.MarketEveryDays))
        {
            _lastMarketDay = bot.Day;
            VisitTown(bot, SellAtMarket);
            return;
        }

        if (!raiding && _o.HeroWorks)
        {
            GrindNeed(bot);
        }
    }

    private void Village(BotContext bot)
    {
        bool naive = _o.Naive;
        if (_o.Workshops || _o.Bows)
        {
            Ensure(bot, "sawmill");
            RunWorkshops(bot, "sawmill", staff: naive);
        }

        if (_o.Workshops)
        {
            Ensure(bot, "stonecutter");
            RunWorkshops(bot, "stonecutter", staff: naive);
        }

        if (_o.Barracks)
        {
            Ensure(bot, "barracks");
        }

        if (bot.Population >= 8)
        {
            if (_o.Mine)
            {
                KeepMine(bot, staff: naive, postSoldier: _o.PostOutpostSoldier);
            }

            if (_o.IronChain)
            {
                Ensure(bot, "smelter");
                RunWorkshops(bot, "smelter", staff: naive);
            }

            if (_o.IronChain || _o.Bows)
            {
                Ensure(bot, "forge", _o.IronChain && _o.Bows ? 2 : 1);
                List<EntityId> forges = bot.Own("forge");
                for (int i = 0; i < forges.Count; i++)
                {
                    if (BotQueries.IsActive(bot, forges[i]))
                    {
                        if (naive)
                        {
                            bot.Staff(forges[i], 1);
                        }

                        // A bow first when an outpost waits for a soldier and no sword is there (its convoy needs one).
                        bool bowForOutpost = i == 0 && OutpostNeedsSoldier && bot.Stored("sword") == 0 && bot.Stored("bow") == 0;
                        bot.KeepWorkshop(forges[i], bowForOutpost || (_o.Bows && (!_o.IronChain || i == 1)) ? "recipe_bow" : "recipe_sword");
                    }
                }
            }
        }

        if (_o.Walls && bot.Population >= 10)
        {
            BuildWallRing(bot);
        }

        // A garrison of at most a quarter of the residents (swordsmen) and a sixth (archers): soldiers do not work.
        Recruit(bot, Math.Min(_o.Guards, Math.Max(2, bot.Population / 4)), Math.Min(_o.Archers, Math.Max(2, bot.Population / 6)));
        ManTowers(bot);
    }

    private void Trade(BotContext bot)
    {
        if (bot.Partner is not { Closed: Core.Trade.TradeRefusal.None } partner)
        {
            return;
        }

        if (_o.HireSpecialists)
        {
            foreach (DefId specialist in partner.Specialists)
            {
                if (bot.Hire(bot.Content.Get(specialist).Id))
                {
                    break;
                }
            }
        }

        if (_o.SellAll)
        {
            SellAllButReserve(bot);
        }
        else
        {
            SellSurplus(bot, _keepSurplus);
        }

        if (_o.BuyMilitary)
        {
            BuyMilitaryGoods(bot);
        }
    }

    // Swords and bows always; ingots only with a forge, ore only with a smelter (else they would only lie in the storage).
    private static void BuyMilitaryGoods(BotContext bot)
    {
        foreach (string item in _militaryGoods)
        {
            bool useful = item switch
            {
                "ore" => bot.Count("smelter") > 0,
                "ingot" => bot.Count("forge") > 0,
                _ => true,
            };
            if (useful)
            {
                bot.Buy(item, 1000);
            }
        }
    }

    // Everything but a small building reserve and food for three days goes to the partner.
    private static void SellAllButReserve(BotContext bot)
    {
        long food = bot.FoodNeed * 3;
        var keep = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["wood"] = 100, ["stone"] = 50, ["lumber"] = 40, ["stone_block"] = 20, ["ore"] = 100000, ["ingot"] = 100000, ["sword"] = 100000,
            ["bow"] = 100000, ["wheat"] = 40, ["flour"] = 20, ["berries"] = (int)Math.Min(100000, food), ["vegetable"] = (int)Math.Min(100000, food),
            ["bread"] = (int)Math.Min(100000, food),
        };
        SellSurplus(bot, keep);
    }

    private bool SellAtMarket(BotContext bot)
    {
        if (_o.BuyMilitary)
        {
            BuyMilitaryGoods(bot);
        }

        SellAllButReserve(bot);
        return true;
    }
}

/// <summary>Read helpers for the strategies.</summary>
internal static class BotQueries
{
    public static bool IsActive(BotContext bot, EntityId building) =>
        bot.World.Buildings.Has(building) && bot.World.Buildings.Get(building).State == BuildingState.Active;
}
