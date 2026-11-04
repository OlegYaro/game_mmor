using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Loot;
using Core.Residents;
using Core.Sim;
using Core.Trade;
using Core.WorldGen;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Strategy 2, "trade only": build nothing at all. The hero gathers wood, stone and berries and tries to sell them: no
/// caravan comes without a center, so it walks to the nearest human town's market and sells there. Every refusal is noted
/// (the gold has nowhere to go without a storage).
/// </summary>
internal sealed class TradeOnlyStrategy : StrategyBase
{
    private static readonly string[] _goods = ["wood", "stone", "berries"];
    private int _trips;

    public override string Name => "trade_only";

    public override string Description => "Только торговля, ничего не строить: герой рубит/копает и пытается продать на рынке человеческого города.";

    protected override void Decide(BotContext bot)
    {
        if (OnTownTrip || (bot.Backpack("wood") >= 300 && _trips < 6))
        {
            if (!OnTownTrip)
            {
                _trips++;
            }

            VisitTown(bot, b =>
            {
                foreach (string item in _goods)
                {
                    if (b.Stock(item) > 0 && TradeRules.CheckSell(b.Sim, item, Math.Min(b.Stock(item), 50), out _) is var why && why != TradeRefusal.None)
                    {
                        b.Note($"trade_only: selling {item} at the town is refused: {why}");
                    }

                    b.Sell(item, b.Stock(item));
                }

                return true;
            });
            return;
        }

        if (bot.Task == HeroTaskKind.None && bot.HeroFree)
        {
            string item = bot.Backpack("stone") * 3 < bot.Backpack("wood") ? "stone" : "wood";
            bot.GatherUntil(item, bot.Backpack(item) + 50);
        }
    }
}

/// <summary>
/// "Hero alone" (custom): campfire and storage, never a house, so nobody comes. The hero gathers and the surplus is sold at
/// every caravan; the gold is spent on nothing. How far does the hero carry the game on its own?
/// </summary>
internal sealed class HeroSoloStrategy : StrategyBase
{
    private static readonly Dictionary<string, int> _keep = new(StringComparer.Ordinal) { ["wood"] = 0, ["stone"] = 0, ["berries"] = 0 };

    public override string Name => "hero_solo";

    public override string Description => "Герой один: костёр+склад, без домов и жителей; герой добывает и продаёт всё каравану.";

    protected override void Decide(BotContext bot)
    {
        if (!FoundCamp(bot))
        {
            return;
        }

        // The backpack pays and sells like the storages: the hero hands in only when it is nearly full.
        SellSurplus(bot, _keep);
        KeepStorage(bot, 900);
        if (bot.Task == HeroTaskKind.None && bot.HeroFree && bot.BackpackStacks().Used >= bot.BackpackStacks().Size - 4)
        {
            bot.DepositAll();
            return;
        }

        string item = bot.Stock("stone") * 2 < bot.Stock("wood") ? "stone" : "wood";
        Grind(bot, item, 100);
    }
}

/// <summary>
/// Strategy 3, "greedy": every decision the affordable action with the best immediate return per day for its cost (gold at
/// the caravans' sell prices): houses by the tax of their places, fields and mines by their yield, workshops by the value
/// they add, a storage only when the storages are full; nothing that pays nothing now (town hall, barracks, walls). Workers by
/// the building's "+". Everything above two days of food is sold at every caravan; the hero chops wood (the best gold per
/// tick of its gathering).
/// </summary>
internal sealed class GreedyStrategy : StrategyBase
{
    private readonly Dictionary<string, long> _blockedUntil = new(StringComparer.Ordinal);

    public override string Name => "greedy";

    public override string Description => "Жадный: всегда действие с лучшей немедленной отдачей в золоте на единицу цены (кроме рефлекса «поле, если еды < 3 дней»); продаёт всё, кроме еды на 2 дня.";

    protected override void Decide(BotContext bot)
    {
        KeepNaiveWants(bot); // wave 1b: a player who sets the wants once, a third each, like the old automatic pattern

        if (!FoundCamp(bot))
        {
            return;
        }

        HandInFood(bot);
        long food = bot.FoodNeed * 2;
        var keep = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["berries"] = (int)food, ["vegetable"] = (int)food, ["bread"] = (int)food, ["wood"] = 30, ["stone"] = 10,
        };
        SellSurplus(bot, keep);

        int free = bot.Population - bot.Soldiers();
        foreach (Building b in bot.World.Buildings.Values)
        {
            if (b.Settlement == Building.PlayerSettlement && b.State == BuildingState.Active)
            {
                free -= Construction.LevelOf(bot.Content, b).Work?.Slots ?? 0;
            }
        }

        (double Ratio, string Id, EntityId Upgrade) best = (0, string.Empty, EntityId.None);
        foreach (BuildingDef def in bot.Content.Buildings)
        {
            if (!def.PlayerBuildable || Construction.IsCenter(def) || _blockedUntil.GetValueOrDefault(def.Id) > bot.Tick
                || !bot.Meets(def.Id) || !bot.CanAfford(def.Id))
            {
                continue;
            }

            double ratio = DailyValue(bot, def, def.Levels[0], free) / Math.Max(1, CostValue(bot, def.Levels[0].Cost));
            if (ratio > best.Ratio)
            {
                best = (ratio, def.Id, EntityId.None);
            }
        }

        foreach (EntityId own in bot.World.Buildings.Entities.ToArray())
        {
            Building b = bot.World.Buildings.Get(own);
            if (b.Settlement != Building.PlayerSettlement || Construction.CheckUpgrade(bot.Sim, own) != BuildResult.Ok)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(bot.Content, b);
            double gain = DailyValue(bot, def, def.Levels[b.Level], free + (def.Levels[b.Level - 1].Work?.Slots ?? 0))
                - DailyValue(bot, def, def.Levels[b.Level - 1], free + (def.Levels[b.Level - 1].Work?.Slots ?? 0));
            double ratio = gain / Math.Max(1, CostValue(bot, def.Levels[b.Level].Cost));
            if (ratio > best.Ratio)
            {
                best = (ratio, def.Id, own);
            }
        }

        // The one reflex a living greedy player keeps: food first when it runs short (wheat is not food).
        if (bot.Population > 0 && bot.Food < bot.FoodNeed * 3 && bot.CountProfession("farmer") > 2 * bot.Count("field") && UnderConstruction(bot, "field") == 0)
        {
            best = (double.MaxValue, "field", EntityId.None);
        }

        if (best.Upgrade != EntityId.None)
        {
            bot.Upgrade(best.Upgrade);
        }
        else if (best.Id == "mine")
        {
            if (!KeepMine(bot))
            {
                _blockedUntil["mine"] = bot.Tick + bot.TicksPerDay;
            }
        }
        else if (best.Id.Length > 0 && !bot.TryPlace(best.Id, 3, 34))
        {
            _blockedUntil[best.Id] = bot.Tick + (bot.TicksPerDay / 4);
        }

        bool hungry = bot.Population > 0 && bot.Food < bot.FoodNeed * 3;
        foreach (EntityId own in bot.World.Buildings.Entities.ToArray())
        {
            Building b = bot.World.Buildings.Get(own);
            if (b.Settlement == Building.PlayerSettlement && b.State == BuildingState.Active && Construction.LevelOf(bot.Content, b).Work is { } work
                && !(hungry && work.Item is { } crop && bot.Content.TryGet(crop, out ItemDef cropDef) && cropDef.FoodValue == 0 && work.Job == "farm"))
            {
                bot.Staff(own, work.Slots);
                bot.KeepWorkshop(own);
            }
        }

        Grind(bot, "wood", 100);
    }

    private static double Sell(BotContext bot, string item) =>
        item == FoodSupply.TaxItem ? 1 : bot.Content.Trade.GoodOf(item) is { } good ? (double)good.Sell / good.Lot : 0; // wave 3: per lot

    private static double CostValue(BotContext bot, IReadOnlyList<ItemAmountDef> cost) => cost.Sum(c => c.Count * Sell(bot, c.Item));

    // Gold a day the level brings now (see the class remarks).
    private static double DailyValue(BotContext bot, BuildingDef def, BuildingLevelDef level, int free)
    {
        double day = bot.TicksPerDay;
        if (level.Capacity > 0)
        {
            return level.Capacity * bot.Content.Economy.TaxPerResidentPerDay * Math.Max(1, FoodSupply.CenterLevel(bot.Sim));
        }

        if (Construction.IsStorage(def) && !Outposts.IsOutpost(def))
        {
            return bot.StorageUsedPermille() >= 800 ? 1000 : 0;
        }

        if (level.Work is not { } work || free <= 0)
        {
            return 0;
        }

        int staff = Math.Min(work.Slots, free);
        if (work.Job is "farm" && work.CycleTicks is { } cycle && work.Yield is { } yield && work.Item is { } item)
        {
            return staff * (day / cycle) * yield * Sell(bot, item);
        }

        if (work.Job is "mine" && work.CycleTicks is { } mineCycle && work.Yield is { } ore)
        {
            return staff * (day / mineCycle) * ore * Sell(bot, "ore");
        }

        if (work.Job is "craft" && bot.Content.RecipeOf(def.Id) is { } recipe)
        {
            double margin = recipe.Outputs.Sum(o => o.Count * Sell(bot, o.Item)) - recipe.Inputs.Sum(i => i.Count * Sell(bot, i.Item));
            bool inputs = recipe.Inputs.All(i => bot.Stored(i.Item) >= i.Count * 5);
            return inputs ? margin * (day / recipe.CycleTicks) * (work.CraftSpeedPercent ?? 100) / 100.0 : 0;
        }

        return 0;
    }
}

/// <summary>
/// Strategy 5, "spam one building or unit": the least the target needs (camp; a house when residents are needed; two houses
/// and the town hall when the target needs the village era), then only the target, whenever it can be paid. The hero gathers
/// what the target lacks. The guards variant also buys every sword and bow the caravans bring and recruits everyone.
/// </summary>
internal sealed class SpamStrategy(string target, bool village, bool residents = true) : StrategyBase
{
    private static readonly string[] _weapons = ["sword", "bow"];

    public override string Name => "spam_" + target;

    public override string Description => target switch
    {
        "house" => "Спам домов: только костёр, склад и дома.",
        "field" => "Спам полей: костёр, склад, один дом, дальше только поля.",
        "storage" => "Спам складов: костёр, один дом, дальше только склады.",
        "tower" => "Спам башен: до деревни (2 дома, ратуша), дальше только башни.",
        "wall" => "Спам стен: до деревни, дальше только стены вплотную вокруг центра.",
        "guards" => "Спам стражников: до деревни, казармы, покупка мечей/луков у караванов, найм всех.",
        "sawmill" => "Спам лесопилок: до деревни, дальше только лесопилки.",
        _ => "Спам " + target,
    };

    protected override void Decide(BotContext bot)
    {
        KeepNaiveWants(bot); // wave 1b: a player who sets the wants once, a third each, like the old automatic pattern

        if (!FoundCamp(bot))
        {
            return;
        }

        HandInFood(bot);
        int houses = village ? 2 : residents ? 1 : 0;
        if (target != "house" && bot.Count("house") < houses)
        {
            KeepHousing(bot, spare: 2, maxHouses: houses);
            Grind(bot, "wood", 40);
            return;
        }

        if (village && bot.Era.Order < 2)
        {
            KeepTownHall(bot);
            GrindNeed(bot);
            return;
        }

        string building = target == "guards" ? "barracks" : target;
        bool placed = building switch
        {
            "wall" => bot.TryPlace("wall", 4, 40, pad: false),
            "house" => bot.TryPlace("house", 3, 40),
            _ => bot.TryPlace(building, 3, 40),
        };
        if (target == "guards")
        {
            foreach (string weapon in _weapons)
            {
                bot.Buy(weapon, 100);
            }

            SellSurplus(bot, new Dictionary<string, int>(StringComparer.Ordinal) { ["wood"] = 100, ["stone"] = 50, ["berries"] = 1000, ["vegetable"] = 1000 });
            Recruit(bot, 100, 100);
        }

        if (!placed)
        {
            GrindNeed(bot, 60, int.MaxValue, int.MaxValue);
        }
    }
}

/// <summary>
/// Strategy 6, "random player": in each decision, with a 40% chance, one command drawn from everything the player can order
/// (buildings at random spots near the center, upgrades, demolitions, moves, cancels, hero walks and gathering, deals, hires,
/// professions, priorities, filters, workshop orders and recipes, workers, recruits, garrisons, alarm and call to arms,
/// unit orders, gathering toggles, raid modes, travel), with random arguments from the bot's own seeded dice. Looks for
/// crashes and states the game does not expect.
/// </summary>
internal sealed class RandomStrategy : StrategyBase
{
    private static readonly string[] _professions = ["lumberjack", "farmer", "stonemason", "miner", "craftsman", "builder", "hunter"];
    private static readonly string[] _jobs = ["chop", "plant", "quarry", "forage", "farm", "craft", "mine", "train"];
    private static readonly string[] _gatherable = ["wood", "stone", "berries"];
    private static readonly string[] _limits = ["wood", "stone", "food", "wheat", "ore"];
    private static readonly string[] _modes = ["plunder", "destroy", "none"];

    public override string Name => "random";

    public override string Description => "Случайный игрок: 40% решений — одна случайная команда из всего списка с допустимыми случайными аргументами.";

    protected override void Decide(BotContext bot)
    {
        BotRandom rng = bot.Random;
        if (!bot.HasCenter && rng.Chance(30))
        {
            // A random player still lights a campfire sooner or later (the game's first prompt).
            FoundCamp(bot, withStorage: false);
        }

        if (!rng.Chance(400))
        {
            return;
        }

        List<EntityId> own = [.. bot.World.Buildings.Entities.ToArray().Where(e => bot.World.Buildings.Get(e).Settlement == Building.PlayerSettlement)];
        List<EntityId> residents = [.. bot.World.Residents.Entities.ToArray()];
        EntityId AnyOwn() => own.Count == 0 ? EntityId.None : rng.Pick(own);
        EntityId AnyResident() => residents.Count == 0 ? EntityId.None : rng.Pick(residents);
        (int X, int Y) RandomTile(int radius)
        {
            (int cx, int cy) = bot.CenterTile;
            return (Math.Clamp(cx + rng.Range(-radius, radius), 0, bot.World.Size - 1), Math.Clamp(cy + rng.Range(-radius, radius), 0, bot.World.Size - 1));
        }

        string Good() => rng.Pick(bot.Content.Trade.Goods).Item;
        switch (rng.Next(26))
        {
            case 0 or 1 or 2 or 3:
                BuildingDef def = rng.Pick([.. bot.Content.Buildings.Where(d => d.PlayerBuildable)]);
                for (int i = 0; i < 20; i++)
                {
                    (int x, int y) = RandomTile(24);
                    int rotation = def.Rotatable ? rng.Next(4) : 0;
                    if (Construction.CheckPlacement(bot.Sim, def.Id, x, y, rotation).IsOk)
                    {
                        bot.PlaceAt(def.Id, x, y, rotation);
                        break;
                    }
                }

                break;
            case 4:
                if (AnyOwn() is var up && up != EntityId.None)
                {
                    bot.Enqueue(new UpgradeBuildingCommand(up));
                }

                break;
            case 5:
                if (rng.Chance(300) && AnyOwn() is var down && down != EntityId.None)
                {
                    bot.Enqueue(new DemolishBuildingCommand(down));
                }

                break;
            case 6:
                if (AnyOwn() is var moved && moved != EntityId.None)
                {
                    (int x, int y) = RandomTile(20);
                    bot.Enqueue(new MoveBuildingCommand(moved, x, y, rng.Next(4)));
                }

                break;
            case 7:
                if (AnyOwn() is var cancel && cancel != EntityId.None)
                {
                    bot.Enqueue(new CancelBuildingCommand(cancel));
                }

                break;
            case 8 or 9:
                bot.GatherUntil(rng.Pick(_gatherable), bot.Backpack("wood") + rng.Range(5, 80));
                break;
            case 10:
                (int wx, int wy) = RandomTile(40);
                bot.Enqueue(new MoveHeroCommand(wx, wy, rng.Chance(500)));
                break;
            case 11:
                bot.DepositAll();
                break;
            case 12:
                bot.Enqueue(rng.Chance(500) ? new TradeSellCommand(Good(), rng.Range(1, 60)) : new TradeBuyCommand(Good(), rng.Range(1, 30)));
                break;
            case 13:
                bot.Enqueue(new HireSpecialistCommand(rng.Pick(bot.Content.Trade.Specialists).Profession));
                break;
            case 14:
                if (AnyResident() is var r1 && r1 != EntityId.None)
                {
                    bot.Enqueue(new SetProfessionCommand(r1, rng.Pick(_professions)));
                }

                break;
            case 15:
                if (AnyResident() is var r2 && r2 != EntityId.None)
                {
                    bot.Enqueue(new SetWorkPriorityCommand(r2, rng.Pick(_jobs), rng.Range(0, 4)));
                }

                break;
            case 16:
                if (AnyOwn() is var s && s != EntityId.None)
                {
                    bot.Enqueue(new SetStorageFilterCommand(s, rng.Next(ItemCategories.AllMask + 1)));
                }

                break;
            case 17:
                if (AnyOwn() is var w && w != EntityId.None)
                {
                    bot.Enqueue(rng.Chance(700) ? new SetWorkshopOrderCommand(w, rng.Range(-1, 30))
                        : new SetWorkshopRecipeCommand(w, rng.Pick(bot.Content.Recipes).Id));
                }

                break;
            case 18:
                if (AnyOwn() is var a && a != EntityId.None)
                {
                    bot.Enqueue(new AssignWorkerCommand(a, rng.Chance(700) ? 1 : -1));
                }

                break;
            case 19:
                if (AnyOwn() is var g && g != EntityId.None && AnyResident() is var r3 && r3 != EntityId.None)
                {
                    bot.Enqueue(rng.Chance(500) ? new RecruitSoldierCommand(g, r3, rng.Chance(500) ? "guard" : "archer")
                        : new SetGarrisonCommand(g, rng.Range(0, 8), rng.Chance(500)));
                }

                break;
            case 20:
                bot.Enqueue(rng.Next(3) switch
                {
                    0 => new SetAlarmCommand(rng.Chance(500)),
                    1 => new CallToArmsCommand(rng.Chance(500)),
                    _ => new HeroShelterCommand(rng.Chance(500)),
                });
                break;
            case 21:
                List<EntityId> fighters = bot.Fighters();
                if (fighters.Count > 0)
                {
                    var units = new UnitSelection(fighters.Where(_ => rng.Chance(600)));
                    (int fx, int fy) = RandomTile(30);
                    bot.Enqueue(rng.Next(4) switch
                    {
                        0 => new CommandMoveCommand(units, fx, fy),
                        1 => new CommandHoldCommand(units),
                        2 => new CommandFollowCommand(units),
                        _ => new CommandReleaseCommand(units),
                    });
                }

                break;
            case 22:
                bot.Enqueue(new SetStockLimitCommand(rng.Pick(_limits), rng.Chance(600) ? -1 : rng.Chance(500) ? 0 : 100));
                break;
            case 23:
                IReadOnlyList<SettlementRecord> all = StrategicSettlements.All(bot.World);
                if (all.Count > 0)
                {
                    bot.Enqueue(new SetRaidModeCommand(rng.Pick(all).Id, rng.Pick(_modes)));
                }

                break;
            case 24:
                (int tx, int ty) = RandomTile(120);
                bot.Enqueue(new TravelCommand(tx, ty, new UnitSelection(residents.Where(_ => rng.Chance(200)).Take(4))));
                break;
            default:
                if (AnyOwn() is var line && line != EntityId.None)
                {
                    bot.Enqueue(new UpgradeWallLineCommand(line));
                }

                break;
        }
    }
}

/// <summary>
/// "Arbitrage" (custom): a camp with houses and fields; at every partner it tries every buy-and-sell-back loop and the
/// caravan-to-market and market-to-caravan loops, and keeps a loop only while it earns: the run's gold shows whether any
/// price difference exists. Also notes what one round of each loop gave.
/// </summary>
internal sealed class ArbitrageStrategy : StrategyBase
{
    private readonly Dictionary<string, int> _boughtAt = new(StringComparer.Ordinal);
    private int _lastGold = -1;
    private long _lastPartnerTick = -1;

    public override string Name => "arbitrage";

    public override string Description => "Арбитраж: покупает у каравана/рынка и продаёт обратно или другому партнёру, если есть разница цен.";

    protected override void Decide(BotContext bot)
    {
        KeepNaiveWants(bot); // wave 1b: a player who sets the wants once, a third each, like the old automatic pattern

        if (!FoundCamp(bot))
        {
            return;
        }

        HandInFood(bot);
        KeepFood(bot);
        KeepHousing(bot, spare: 1, maxHouses: 4);
        if (bot.Partner is { Closed: TradeRefusal.None } partner)
        {
            if (_lastGold < 0)
            {
                // Seed money: sell 200 wood once.
                bot.Sell("wood", 200);
                _lastGold = bot.Gold;
            }
            else if (bot.Tick - _lastPartnerTick > StrategyRunner.DecisionTicks)
            {
                // Wave 3: what five cost and bring at the market's price now (it moves with each unit and remembers the deal).
                foreach (TradeGoodDef good in bot.Content.Trade.Goods)
                {
                    int lot = Math.Max(5, good.Lot);
                    if (_boughtAt.GetValueOrDefault(good.Item) == 0 && TradeRules.CheckBuy(bot.Sim, good.Item, lot, out int cost) == TradeRefusal.None
                        && bot.Gold >= cost)
                    {
                        _boughtAt[good.Item] = bot.Buy(good.Item, lot) > 0 ? cost : 0;
                    }
                    else if (_boughtAt.GetValueOrDefault(good.Item) > 0 && TradeRules.CheckSell(bot.Sim, good.Item, lot, out int brings) == TradeRefusal.None)
                    {
                        int paid = _boughtAt[good.Item];
                        bot.Sell(good.Item, lot);
                        if (brings >= paid)
                        {
                            bot.Note($"arbitrage: {good.Item} sells for {brings} and buys for {paid}: a free loop");
                        }

                        bot.Note(string.Create(CultureInfo.InvariantCulture,
                            $"arbitrage: bought {lot} {good.Item} for {paid}, sold back for {brings}: {brings - paid} gold per round"));
                        _boughtAt[good.Item] = -1;
                    }
                }
            }

            _lastPartnerTick = bot.Tick;
        }

        GrindNeed(bot);
    }
}

/// <summary>
/// "Treasure hunter" (custom; wave 4 with the places of power): camp, a house and fields, then the hero walks to every chest
/// and ruins it can find on the explored map (exploring towards the nearest unopened one it knows from the map) and opens them,
/// and takes the places of power whose guard it can beat alone (the estimate «easy» or «even» against the hero), rested
/// first. How much gold and which items does the map give compared with the hero's work in the forest (hero_solo)?
/// </summary>
internal sealed class PoiHunterStrategy : StrategyBase
{
    // The hero rests (works near the camp) until its health is back above this share (thousandths) before a fight.
    private const int RestedPermille = 900;

    private readonly HashSet<int> _given = [];

    public override string Name => "poi_hunter";

    public override string Description => "Охотник за сундуками: костёр, склад, дом, поле; герой обходит сундуки и руины карты и берёт места силы, охрана которых ему по силам.";

    protected override void Decide(BotContext bot)
    {
        KeepNaiveWants(bot); // wave 1b: a player who sets the wants once, a third each, like the old automatic pattern

        if (!FoundCamp(bot))
        {
            return;
        }

        HandInFood(bot);
        KeepFood(bot, heroForages: false);
        KeepHousing(bot, spare: 2, maxHouses: 3);
        if (bot.Task != HeroTaskKind.None || !bot.HeroFree)
        {
            return;
        }

        (int hx, int hy) = bot.HeroTile;
        bool rested = HeroHealthPermille(bot) >= RestedPermille;
        PointOfInterest? best = null;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < bot.World.Pois.Count; i++)
        {
            PointOfInterest poi = bot.World.Pois.Get(i);
            if (bot.World.Pois.IsOpened(i) || _given.Contains(i))
            {
                continue;
            }

            // Wave 4: a place of power only when the hero alone can beat its guard of today and has rested.
            if (poi.Kind == PoiKind.Lair && (!LairSites.IsLair(bot.Sim, i) || !rested
                || LairSites.Describe(bot.Sim, i).Estimate is not (LairEstimate.Easy or LairEstimate.Even)))
            {
                continue;
            }

            int d = Math.Max(Math.Abs(poi.X - hx), Math.Abs(poi.Y - hy));
            if (d < bestDistance)
            {
                bestDistance = d;
                best = poi;
            }
        }

        if (best is not { } target)
        {
            bot.Wait(rested ? "poi_all_opened" : "poi_hero_rests");
            GrindNeed(bot);
            return;
        }

        bot.World.Pois.TryFind(target.X, target.Y, out int index);
        int reach = target.Kind == PoiKind.Lair ? bot.Content.Loot.Lairs!.ApproachRange + 1 : 3;
        if (target.Kind != PoiKind.Lair && (bestDistance > reach || !bot.World.Fog.IsExplored(target.X, target.Y)))
        {
            int failures = bot.ExploreFailures;
            bot.ExploreTo(target.X, target.Y, 2);
            if (bot.Task == HeroTaskKind.None || bot.ExploreFailures > failures)
            {
                _given.Add(index);
            }

            return;
        }

        if (target.Kind == PoiKind.Lair && !bot.World.Fog.IsExplored(target.X, target.Y))
        {
            int failures = bot.ExploreFailures;
            bot.ExploreTo(target.X, target.Y, bot.Content.Loot.Lairs!.MaterializeTiles + 4);
            if (bot.Task == HeroTaskKind.None || bot.ExploreFailures > failures)
            {
                _given.Add(index);
            }

            return;
        }

        bot.Open(target.X, target.Y);
        if (target.Kind != PoiKind.Lair)
        {
            _given.Add(index);
        }
    }

    private static int HeroHealthPermille(BotContext bot)
    {
        EntityId hero = bot.World.HeroEntity;
        return bot.World.Combatants.TryGet(hero, out Core.Combat.Combatant c)
            ? c.Hp * 1000 / Math.Max(1, Core.Combat.Combatants.MaxHp(bot.Sim, hero))
            : 0;
    }
}
