using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Tests.Content;
using Game.Goals;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// "A novice who follows the hints" (wave 1a, docs/audit/03_plan.md §2.A "Как проверить"): the bot reads the goals panel
/// (<see cref="GoalBoard"/>, the same logic the game shows) and does only what its lines say — the "now" line first, then the
/// "next" one — the way a newcomer who knows nothing else would: a goal that names an item makes the hero gather it, a building
/// is placed near the center as soon as it can be (the hero gathers what the build menu says is missing), a free place means a
/// house, food a field, room a storage. Residents, eras, raids and soldiers it cannot make by hand; it waits for them. It never
/// looks at anything the panel does not name. The metric of wave 1a: the day it becomes a village.
/// </summary>
internal sealed class GuidedStrategy : StrategyBase
{
    private static readonly Lazy<GoalsFile> _data = new(() =>
        GoalsFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, GoalsFile.Folder, GoalsFile.FileName))));

    /// <summary>The goals of the data (the board the metrics of a run read the same way).</summary>
    internal static GoalsFile Data => _data.Value;

    private GoalBoard? _board;

    public override string Name => "novice_hints";

    public override string Description =>
        "Новичок по подсказкам (волна 1a): делает только то, что пишет панель целей — сначала строку «Сейчас», потом «Дальше»; герой добывает то, чего не хватает для названной постройки; остальное ждёт.";

    /// <summary>The goal the bot followed in its last decision (traces and tests).</summary>
    public string? Following { get; private set; }

    // Concept rework step 1 (Р5): the letter of a raid's end says «пошли следопыта» with its button «Пойти по следу»: the novice presses it.
    protected override bool FollowsTracks => true;

    protected override void Decide(BotContext bot)
    {
        _board ??= new GoalBoard(_data.Value);
        _board.Update(bot.Sim);
        Following = null;
        foreach (GoalState? goal in new[] { _board.ShortGoal, _board.MediumGoal })
        {
            if (goal is not null && Follow(bot, goal))
            {
                Following = goal.Def.Id;
                return;
            }
        }

        bot.Wait("hints_say_wait");
    }

    // Acts on the first unmet condition of the goal it can act on; false when there is nothing to do for it by hand.
    private bool Follow(BotContext bot, GoalState goal)
    {
        foreach (ConditionState c in goal.Conditions)
        {
            if (c.Met)
            {
                continue;
            }

            switch (c.Condition.Kind)
            {
                case GoalConditionKind.Item:
                    Grind(bot, c.Condition.Id!, (int)Math.Max(1, c.Target - c.Current));
                    return true;
                case GoalConditionKind.Building when c.Condition.Id == "mine":
                    // Concept rework 1b («iron_chain»): "a mine stands on an ore vein; beyond your land an outpost goes first" — the hint's
                    // words, done the way the design bot does them. A map without a vein in reach leaves the step to the next condition.
                    if (NearestVein(bot) is not { } vein || Math.Max(Math.Abs(vein.X - bot.CenterTile.X), Math.Abs(vein.Y - bot.CenterTile.Y)) > MineReach)
                    {
                        continue;
                    }

                    KeepMine(bot, MineReach, staff: true, postSoldier: false);
                    return true;
                case GoalConditionKind.Building:
                    // Wave 3: "town hall II" is the next level of the one that stands (the inspector's Upgrade), not a second hall.
                    return c.Condition.Level > 1 && bot.Count(c.Condition.Id!) > 0 ? UpgradeOne(bot, c.Condition.Id!) : Build(bot, c.Condition.Id!);
                case GoalConditionKind.FreePlaces:
                    return Build(bot, "house");
                case GoalConditionKind.FoodDays:
                    // "Food runs short — lay out a field": a field when there is none or the farmers outnumber two per field (the
                    // panel's title asks for one), then the hero picks berries and hands them in.
                    if (UnderConstruction(bot, "field") == 0 && bot.Count("field") < Math.Max(1, (bot.CountProfession("farmer") + 1) / 2)
                        && Build(bot, "field"))
                    {
                        return true;
                    }

                    HandInFood(bot, atLeast: 10);
                    Grind(bot, "berries", 20);
                    return true;
                case GoalConditionKind.Workers:
                    // "click the field and press +".
                    foreach (Core.Entities.EntityId building in bot.Own(c.Condition.Id!))
                    {
                        if (bot.Staff(building, 1))
                        {
                            return true;
                        }
                    }

                    bot.Wait("hint_no_free_worker");
                    return false;
                case GoalConditionKind.Places:
                    // "The farmers need more fields": the work place of the trade the hint names.
                    return Build(bot, c.Condition.Id == "farmer" ? "field" : c.Condition.Id!);
                case GoalConditionKind.Want:
                    // "Residents window → want": the count the panel names.
                    return bot.SetWant(c.Condition.Id!, (int)c.Target);
                case GoalConditionKind.StorageBelow:
                    return Build(bot, "storage");
                case GoalConditionKind.BelowLimit:
                    // Wave 3: "upgrade the houses": the era allows no more of them.
                    return UpgradeOne(bot, c.Condition.Id!);
                case GoalConditionKind.Harvest or GoalConditionKind.WinterFood:
                    // Wave 3: "more farmers in the residents window, and fields for them" — a farmer more while the fields have a free
                    // place, else a field while the era allows one; in winter the fields sleep and nothing helps by hand.
                    if (!Core.Economy.Seasons.FieldsGrow(bot.Sim))
                    {
                        continue;
                    }

                    int farmers = bot.CountProfession("farmer");
                    int places = bot.Own("field").Sum(bot.WorkSlots);
                    if (farmers < places && farmers >= Wants.WantOf(bot.Sim, bot.Content.Labor.WantIndexOf("farmer")) && bot.SetWant("farmer", farmers + 1))
                    {
                        return true;
                    }

                    if (farmers >= places && Build(bot, "field"))
                    {
                        return true;
                    }

                    continue;
                case GoalConditionKind.Firewood:
                    // Wave 3: "lumberjacks and a higher wood hold".
                    if (bot.CountProfession("lumberjack") == 0 && bot.SetWant("lumberjack", 1))
                    {
                        return true;
                    }

                    Grind(bot, "wood", (int)Math.Max(10, c.Target - c.Current));
                    return true;
                case GoalConditionKind.Ordered:
                    foreach (Core.Entities.EntityId shop in bot.Own(c.Condition.Id!))
                    {
                        bot.KeepWorkshop(shop);
                    }

                    return true;
                case GoalConditionKind.Militia:
                    // Concept rework 1b: "the orcs are at the walls — the raid panel's «Militia»", once per alarm.
                    CallMilitiaOnRaid(bot, atWarning: false);
                    return true;
                case GoalConditionKind.Guarded:
                    // Wave 3 (AO14): "one guard or archer is enough" after a raid that met no soldier.
                    return GetSoldier(bot, 1);
                case GoalConditionKind.Soldiers:
                    // Wave 3: "a fighter needs a weapon (a sword from the forge or a bow); recruit at the barracks with +" — the
                    // caravan sells no weapons before the town, so the novice makes a bow (boards in the forge).
                    return GetSoldier(bot, (int)(c.Target - c.Current));
                case GoalConditionKind.Scouted:
                    // Wave 4b (Г8): "a scout lodge and «Разведать» on a camp of the map" — or the hero walks to the camp.
                    if (ScoutACamp(bot))
                    {
                        return true;
                    }

                    continue;
                case GoalConditionKind.CharterChosen:
                    // Wave 4b (Г2): "the town hall's charters": the first of the list, free the first time.
                    if (Core.Buildings.CharterRules.Chosen(bot.Sim) is null
                        && Core.Buildings.CharterRules.WhyNot(bot.Sim, bot.Content.Charters.Charters[0].Id) is null)
                    {
                        bot.Enqueue(new Core.Buildings.ChooseCharterCommand(bot.Content.Charters.Charters[0].Id));
                        return true;
                    }

                    continue;
                case GoalConditionKind.CampTaken or GoalConditionKind.StrongholdTaken:
                    // Wave 4b (Г8): "take a camp with a campaign": six soldiers, then «Выступить» and «Штурм!» as the panel says.
                    if (GoalTargetsAnArmy(bot))
                    {
                        return true;
                    }

                    continue;
                case GoalConditionKind.Blueprint:
                    // Wave 4b (Г8): "the blueprint lies in the ruins, or a friend sells it": the hero opens ruins and chests.
                    if (SeekFame(bot, maxTiles: 400))
                    {
                        return true;
                    }

                    continue;
                default:
                    // Residents, an era, raids: nothing to do by hand; the next condition may still be.
                    continue;
            }
        }

        return false;
    }

    // Wave 4b (Г8, «scout_camp»): a scout lodge (the village era), then its scout to the nearest camp the map shows; a camp the fog still
    // hides is walked to by the hero (its sight counts as a report too). Concept rework step 1 (Р5, the panel's words): after a raid, «Пойти
    // по следу» first, and the raid's camp is waited for. False when nothing can be done now (no camp, no lodge yet).
    private bool ScoutACamp(BotContext bot)
    {
        if (Core.Raids.Scouting.TrackSource(bot.Sim) is var source and not 0)
        {
            FollowTheTrack(bot, source);
            bot.Wait("hint_track_out");
            return true;
        }

        if (!TryNearestCamp(bot, out Core.Factions.SettlementRecord camp))
        {
            return false;
        }

        if (bot.Count("scout_lodge") == 0)
        {
            return Build(bot, "scout_lodge");
        }

        if (Core.Raids.Scouting.IsKnownCamp(bot.Sim, camp.Id))
        {
            foreach (Core.Entities.EntityId lodge in bot.Own("scout_lodge"))
            {
                if (BotQueries.IsActive(bot, lodge) && Core.Raids.Scouting.WhyNot(bot.Sim, lodge, camp.Id) is null)
                {
                    bot.Enqueue(new Core.Raids.ScoutCommand(lodge, camp.Id));
                    return true;
                }
            }

            bot.Wait("hint_scout_out");
            return true;
        }

        if (bot.Task == HeroTaskKind.None && bot.HeroFree && !bot.AlarmOn)
        {
            bot.ExploreTo(camp.X, camp.Y, 20);
        }

        return true;
    }

    // Wave 4b (Г8, «take_warcamp», «take_stronghold»): a few soldiers, then the campaign of the first camp the player sees, one after another.
    private bool GoalTargetsAnArmy(BotContext bot)
    {
        if (bot.Soldiers() < 6)
        {
            return GetSoldier(bot, 6 - bot.Soldiers());
        }

        if (RaidState == RaidStage.Done && bot.Tick - RaidDoneTick >= bot.TicksPerDay)
        {
            ResetRaid();
        }

        RunCampaign(bot, CampaignTactic.Auto);
        return true;
    }

    // Upgrades the lowest-level finished building of the type whose next level the settlement may build; the hero gathers what is
    // missing for it. False when none can go up (the next era is what helps then).
    private static bool UpgradeOne(BotContext bot, string id)
    {
        Core.Content.BuildingDef def = bot.Def(id);
        Core.Entities.EntityId best = Core.Entities.EntityId.None;
        int bestLevel = int.MaxValue;
        foreach (Core.Entities.EntityId b in bot.Own(id))
        {
            Core.Buildings.Building building = bot.World.Buildings.Get(b);
            if (building.State == Core.Buildings.BuildingState.Active && building.Level < def.Levels.Count && building.Level < bestLevel
                && Core.Buildings.Construction.MeetsRequirements(bot.Sim, def.Levels[building.Level]))
            {
                (best, bestLevel) = (b, building.Level);
            }
        }

        if (best == Core.Entities.EntityId.None)
        {
            bot.Wait("hint_no_upgrade:" + id);
            return false;
        }

        if (bot.Upgrade(best))
        {
            return true;
        }

        string missing = bot.Missing(id, bestLevel + 1);
        if (missing.Length == 0 || missing == Core.Economy.FoodSupply.TaxItem)
        {
            bot.Wait("hint_upgrade_waits:" + id);
            return false;
        }

        // The Upgrade button names what is missing; boards and blocks come from the workshop the build menu says makes them.
        if (WorkshopOf(missing) is { } workshop)
        {
            return Make(bot, workshop);
        }

        Grind(bot, missing, def.Levels[bestLevel].Cost.First(c => c.Item == missing).Count - bot.Stock(missing) + 5);
        return true;
    }

    private static bool GetSoldier(BotContext bot, int missing)
    {
        if (bot.Count("barracks") == 0)
        {
            return Build(bot, "barracks");
        }

        Core.Entities.EntityId barracks = bot.Own("barracks")[0];
        if (bot.Stored("sword") > 0 && bot.Recruit(barracks, "guard"))
        {
            return true;
        }

        if (bot.Stored("bow") > 0 && bot.Recruit(barracks, "archer"))
        {
            return true;
        }

        if (bot.Count("forge") == 0)
        {
            return Build(bot, "forge");
        }

        if (bot.Stored("lumber") < 3)
        {
            return Make(bot, "sawmill");
        }

        foreach (Core.Entities.EntityId forge in bot.Own("forge"))
        {
            if (bot.World.Buildings.Get(forge).State == Core.Buildings.BuildingState.Active)
            {
                bot.Staff(forge, 1, planned: false);
                bot.KeepWorkshopUpTo(forge, "recipe_bow", Math.Max(1, missing - bot.Stored("bow"))); // the bows the line asks for, no more
            }
        }

        return true;
    }

    // How full the storages may be before the novice makes room for a workshop's product (the storage-full warning of the panel).
    private const int StorageFullPermille = 900;

    // The farthest vein (tiles from the center) the novice walks to for the mine of «iron_chain» (the design bot's reach).
    private const int MineReach = 220;

    private static string? WorkshopOf(string item) => item switch
    {
        "lumber" => "sawmill",
        "stone_block" => "stonecutter",
        _ => null,
    };

    // A workshop that stands gets a worker and an order; without one it is built first.
    private static bool Make(BotContext bot, string workshop)
    {
        if (bot.Count(workshop) == 0)
        {
            return Build(bot, workshop);
        }

        // The workshop puts what it makes into a storage: with the storages full the storage window says "build or upgrade one".
        if (StorageFill.Capture(bot.Sim) is { Capacity: > 0 } fill && fill.Permille >= StorageFullPermille && Build(bot, "storage"))
        {
            return true;
        }

        foreach (Core.Entities.EntityId shop in bot.Own(workshop))
        {
            if (bot.World.Buildings.Get(shop).State == Core.Buildings.BuildingState.Active)
            {
                bot.Staff(shop, 1, planned: false);
                bot.KeepWorkshop(shop);
            }
        }

        // The workshop's input (the wood of the boards, the stone of the blocks) must lie in a storage: the hero hands in what it
        // carries, or brings more while the stock is low.
        foreach (Core.Content.ItemAmountDef input in bot.Content.RecipesOf(workshop).Take(1).SelectMany(r => r.Inputs))
        {
            if (bot.Stored(input.Item) < input.Count * 10 && bot.Backpack(input.Item) > 0)
            {
                if (bot.Task == HeroTaskKind.None && bot.HeroFree)
                {
                    bot.DepositAll();
                }
            }
            else if (bot.Stock(input.Item) < input.Count * 10)
            {
                Grind(bot, input.Item, input.Count * 20);
            }
        }

        return true;
    }

    // Places the building when the build menu lets it; otherwise the hero gathers what the menu says is missing. A building under
    // construction is waited for (the goal ticks off once it stands).
    private static bool Build(BotContext bot, string id)
    {
        if (UnderConstruction(bot, id) > 0)
        {
            bot.Wait("hint_building:" + id);
            return true;
        }

        if (!bot.Meets(id))
        {
            bot.Wait("hint_requirement:" + id);
            return false;
        }

        // Wave 3: at the era's limit the build menu says so and the house panel says "upgrade".
        if (Core.Buildings.Construction.EraLimitOf(bot.Sim, bot.Def(id)) is >= 0 and var limit && Core.Buildings.Construction.CountOwned(bot.Sim, id) >= limit)
        {
            return UpgradeOne(bot, id);
        }

        if (!bot.CanAfford(id))
        {
            // The build menu names what is missing; boards and blocks come from the workshop it says makes them (concept rework 1b:
            // the chapel of the town's ladder asks for blocks).
            string missing = bot.Missing(id);
            if (WorkshopOf(missing) is { } workshop)
            {
                return Make(bot, workshop);
            }

            Grind(bot, missing, bot.Def(id).Levels[0].Cost.First(c => c.Item == missing).Count - bot.Stock(missing) + 5);
            return true;
        }

        bot.TryPlace(id, bot.HasCenter ? 3 : 2, bot.HasCenter ? 30 : 12, bot.HasCenter ? null : bot.HeroTile);
        return true;
    }
}
