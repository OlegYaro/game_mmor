using Core.Buildings;
using Core.Entities;
using Core.Factions;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Wave 4b (Г10, 05_progression §6.3): the new middle line of the ladder as a player works it — after the village's chores each decision
/// takes the next step of the chain that can be done now: the charter of the town, the scout lodge and the scouts' reports of the next
/// camp, the stable and its riders, the tavern's rumours and veterans, the catapult's blueprint (bought from a friend, or found in the
/// ruins the rumour names). Every step is cheap and idempotent; gold keeps its reserve for the soldiers' pay (the stable, the tavern and
/// the lodge are the stocks the plan wants the gold to flow into, P6 and P7).
/// </summary>
internal sealed partial class SettlerStrategy
{
    // Gold a decision leaves in the treasury after a purchase of the ladder: the soldiers' pay and an engine's materials.
    private const int LadderReserve = 120;

    // A report of the next camp older than this many days is scouted again before a campaign trusts it.
    private const int IntelStaleDays = 6;

    /// <summary>The scouts the bot sent to the camps.</summary>
    public int ScoutsSent { get; private set; }

    /// <summary>Riders the bot trained.</summary>
    public int RidersTrained { get; private set; }

    // The gold the ladder's purchases (riders, rumours, veterans) leave in the treasury: the soldiers' pay, and — until the fortress stands —
    // what the town hall III asks (a player saves for the center before he buys horses).
    private static int Reserve(BotContext bot)
    {
        int hall = bot.Count("town_hall") == 0 ? 0 : bot.World.Buildings.Get(bot.Own("town_hall")[0]).Level;
        int next = hall > 0 && hall < bot.Def("town_hall").Levels.Count
            ? bot.Def("town_hall").Levels[hall].Cost.FirstOrDefault(c => c.Item == Core.Economy.FoodSupply.TaxItem)?.Count ?? 0
            : 0;
        return LadderReserve + next;
    }

    private void Ladder(BotContext bot)
    {
        KeepStoneWalls(bot);
        if (_o.Charter is { } charter)
        {
            KeepCharter(bot, charter);
        }

        if (_o.Scouts)
        {
            KeepScouts(bot);
        }

        if (_o.Stable)
        {
            KeepStable(bot);
        }

        if (_o.Tavern)
        {
            KeepTavern(bot);
        }

        if (_o.Engines)
        {
            KeepBlueprint(bot);
        }
    }

    // The town era's stone (wall II, 3 blocks a segment): the first segment at once — a chief whose scouts saw stone walls takes the player's
    // castle for a threat (the Great Horde, HordeRules «Roused») — then the ring up as the blocks pile up beyond what the town hall III needs.
    private static void KeepStoneWalls(BotContext bot)
    {
        if (bot.Era.Order < 3 || bot.AlarmOn)
        {
            return;
        }

        int spare = bot.Stored("stone_block") - (bot.Era.Order < 4 ? 70 : 0);
        int upgraded = bot.Own("wall").Count(w => bot.World.Buildings.Get(w).Level >= 2);
        if (upgraded > 0 && spare < 30)
        {
            return;
        }

        foreach (EntityId wall in bot.Own("wall"))
        {
            Building building = bot.World.Buildings.Get(wall);
            if (building.State == BuildingState.Active && building.Level == 1 && bot.Upgrade(wall))
            {
                return;
            }
        }
    }

    // The first charter is free: chosen as soon as the era allows it (the town hall II).
    private static void KeepCharter(BotContext bot, string charter)
    {
        if (Core.Buildings.CharterRules.Chosen(bot.Sim) is not null)
        {
            return;
        }

        string id = charter == "auto" ? bot.Content.Charters.Charters[0].Id : charter;
        if (Core.Buildings.CharterRules.WhyNot(bot.Sim, id) is null)
        {
            bot.Enqueue(new Core.Buildings.ChooseCharterCommand(id));
            bot.Note($"charter {id} chosen on day {bot.Day}");
        }
    }

    // A lodge once the village stands and the gold is there; its scouts go to the nearest camp that is not destroyed or paying tribute
    // whenever the player's report of it is missing or stale (a lost scout is sent again at the next decision).
    private void KeepScouts(BotContext bot)
    {
        // Concept rework step 1 (Р5): the last raid's track is followed from the letter (StrategyBase.Act, FollowsTracks), with the lodge's
        // scout or, without a lodge, by a resident.
        if (bot.Count("scout_lodge") == 0)
        {
            if (bot.Count("barracks") > 0 && bot.Gold >= bot.Def("scout_lodge").Levels[0].Cost.First(c => c.Item == Core.Economy.FoodSupply.TaxItem).Count + 40)
            {
                Ensure(bot, "scout_lodge");
            }

            return;
        }

        if (!TryNearestCamp(bot, SparesStronghold, out SettlementRecord camp))
        {
            return;
        }

        if (!Core.Raids.Scouting.IsKnownCamp(bot.Sim, camp.Id))
        {
            // The scouts walk to known camps only: the chief goes himself to see the nearest one (between the chores, with food in the
            // stores and no raid on the way), as the novice's hint says.
            bool calm = Core.Raids.RaidForecast.Of(bot.Sim).Outlook is not (Core.Raids.RaidOutlook.Coming or Core.Raids.RaidOutlook.OnMap);
            if (_o.HeroWorks && calm && !bot.AlarmOn && bot.Task == HeroTaskKind.None && bot.HeroFree && bot.Food >= bot.FoodNeed * 3
                && RaidState is RaidStage.None or RaidStage.Done)
            {
                bot.ExploreTo(camp.X, camp.Y, 24);
            }

            return;
        }

        if (bot.World.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out Core.Raids.IntelRecord intel)
            && bot.Tick - Math.Max(intel.SeenTick, intel.WatchedTick) < IntelStaleDays * bot.TicksPerDay)
        {
            return;
        }

        foreach (EntityId lodge in bot.Own("scout_lodge"))
        {
            if (BotQueries.IsActive(bot, lodge) && Core.Raids.Scouting.WhyNot(bot.Sim, lodge, camp.Id) is null)
            {
                bot.Enqueue(new Core.Raids.ScoutCommand(lodge, camp.Id));
                ScoutsSent++;
                bot.Note($"scout sent to camp {camp.Id} on day {bot.Day}");
                return;
            }
        }
    }

    // A stable once the town hall II stands and the barracks drill swordsmen; riders from the swordsmen while the gold keeps its reserve.
    private void KeepStable(BotContext bot)
    {
        if (bot.Count("stable") == 0)
        {
            if (bot.Count("barracks") > 0 && bot.Meets("stable") && bot.Gold >= 150 + LadderReserve)
            {
                Ensure(bot, "stable");
            }

            return;
        }

        int price = bot.Content.Combat.Riders?.GoldCost ?? int.MaxValue;
        foreach (EntityId stable in bot.Own("stable"))
        {
            if (!BotQueries.IsActive(bot, stable) || bot.Gold < price + Reserve(bot))
            {
                continue;
            }

            foreach (EntityId swordsman in Core.Buildings.Stables.Candidates(bot.Sim, stable))
            {
                if (Core.Buildings.Stables.WhyNot(bot.Sim, stable, swordsman) is null)
                {
                    bot.Enqueue(new Core.Buildings.TrainRiderCommand(stable, swordsman));
                    RidersTrained++;
                    return;
                }
            }
        }
    }

    // Rumours while ruins stay unknown (the engine's blueprint and the fame lie there) and a veteran whenever the barracks has a place;
    // each only while the treasury keeps its reserve.
    private static void KeepTavern(BotContext bot)
    {
        foreach (EntityId tavern in bot.Own("tavern"))
        {
            if (!BotQueries.IsActive(bot, tavern) || Core.Economy.TavernRules.OffersOf(bot.Sim, tavern) is not { } offers)
            {
                continue;
            }

            if (bot.Gold >= offers.RumourGold + Reserve(bot) && Core.Economy.TavernRules.WhyNotRumour(bot.Sim, tavern) is null)
            {
                bot.Enqueue(new Core.Economy.BuyRumourCommand(tavern));
                return;
            }

            if (bot.Gold >= Core.Economy.TavernRules.VeteranGold(bot.Sim, tavern) + Reserve(bot)
                && Core.Economy.TavernRules.WhyNotVeteran(bot.Sim, tavern) is null)
            {
                bot.Enqueue(new Core.Economy.HireVeteranCommand(tavern));
                return;
            }
        }
    }

    // The catapult's blueprint: bought from a friend when one sells it, else the hero goes to the ruins (a rumour or the fog shows them),
    // between the campaigns.
    private void KeepBlueprint(BotContext bot)
    {
        if (Core.Siege.Engines.EngineRules.KnowsBlueprint(bot.Sim, "siege_catapult"))
        {
            return;
        }

        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(bot.Content); faction++)
        {
            if (Core.Siege.Engines.EngineBlueprints.WhyNotBuy(bot.Sim, "siege_catapult", faction) is null)
            {
                bot.Enqueue(new Core.Siege.Engines.BuyEngineBlueprintCommand("siege_catapult", faction));
                bot.Note($"the catapult's blueprint bought on day {bot.Day}");
                return;
            }
        }

        bool raiding = RaidState is not RaidStage.None and not RaidStage.Done;
        if (!raiding && _o.HeroWorks && bot.Era.Order >= 3 && !bot.AlarmOn)
        {
            SeekFame(bot, maxTiles: 400);
        }
    }
}
