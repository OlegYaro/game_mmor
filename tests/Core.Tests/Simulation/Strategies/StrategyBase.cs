using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.WorldGen;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Building blocks the strategies share (design audit, stage 1A): founding the camp with the hero's own hands, keeping
/// houses, food and storage room, workshops with workers and orders, a mine on the nearest vein (with an outpost when the
/// vein lies outside the territory), the garrison, a wall ring, trade at the caravan, the own raid. Each block gives at most
/// a few orders per decision and leaves the rest for later.
/// </summary>
internal abstract class StrategyBase : IStrategy
{
    // Wave 2b: the alarm (its start tick) the militia was last called for.
    private long _militiaAlarm = -1;

    public abstract string Name { get; }

    public abstract string Description { get; }

    /// <summary>
    /// Concept rework step 1 (Р5): true for a strategy that presses «Пойти по следу» when the letter of a raid's end offers it (every
    /// decision while the last raid's camp is still to be found and somebody can go).
    /// </summary>
    protected virtual bool FollowsTracks => false;

    /// <summary>
    /// Step 4, wave 4.10 (A3-19): the wagon train every campaign of the bots takes. Small: its three days of food are the supplies a campaign took
    /// before; the medium train's six days and hundred of stock took the town's stone and wood away longer and raised the design bot's gold of the
    /// quick gauge from 2527,8 to 2540,5 (the small 2534,3), see AX76.
    /// </summary>
    protected virtual Core.Raids.WagonSize CampaignWagon => Core.Raids.WagonSize.Small;

    /// <summary>Step 4, wave 4.11 (A3-05): the orders of the siege days given in the field camp before the first storm (none: the storm at once).</summary>
    protected virtual IReadOnlyList<string> SiegeDays => [];

    /// <summary>Step 4, wave 4.11: the orders of the siege days the bot gave over the run.</summary>
    protected int SiegeDaysOrdered { get; private set; }

    /// <summary>
    /// Step 4, wave 4.12 (A3-09): the engines of the siege platform a campaign on the orcs' stronghold builds by its field camp before its siege days
    /// (with the large train); empty: none, as before.
    /// </summary>
    protected virtual IReadOnlyList<string> StrongholdPlatform => [];

    /// <summary>Step 4, wave 4.12: the orders of the siege days before the storm of the stronghold when <see cref="StrongholdPlatform"/> is given.</summary>
    protected virtual IReadOnlyList<string> StrongholdSiegeDays => [];

    /// <summary>Step 4, wave 4.12: the platform's engines the bot ordered over the run.</summary>
    protected int PlatformOrdered { get; private set; }

    /// <summary>Step 4, wave 4.14 (A3-33): true for a strategy whose chief calls a stronghold's out in its hall (<see cref="CallTheChiefOut"/>).</summary>
    protected virtual bool ChiefDuel => false;

    /// <summary>
    /// Step 4, wave 4.15 (A3-04): true for a strategy that reads «что взять» before it calls a campaign (<see cref="Core.Raids.CampaignPlanRules.Advise"/>):
    /// it takes the train the advice names when that is larger than <see cref="CampaignWagon"/> and notes the advice.
    /// </summary>
    protected virtual bool ReadsAdvice => false;

    /// <summary>Step 4, wave 4.15: the campaigns whose train the advice made larger.</summary>
    protected int AdviceWagons { get; private set; }

    /// <summary>Step 4, wave 4.14: the duels the bot called over the run.</summary>
    protected int DuelsCalled { get; private set; }

    /// <summary>Step 3b, wave 3б.8: true for a strategy whose hero walks on from a found stand to its camp (<see cref="ScoutTheStandsCamp"/>).</summary>
    protected virtual bool ScoutsTheStandsCamp => false;

    /// <summary>
    /// Step 3b, wave 3б.14 (A2-07): true for a strategy that answers the scout at a fork «Решай сам» (the novice); the others name the stronger way
    /// themselves (<see cref="Core.Raids.TrackFork.Stronger"/>).
    /// </summary>
    protected virtual bool LeavesTheForkToTheScout => false;

    /// <summary>Step 3b, wave 3б.14: answers given at forks.</summary>
    public int ForksAnswered { get; private set; }

    private long _forkAnsweredTick = -1;

    public void Act(BotContext bot)
    {
        ChooseTalent(bot);
        if (FollowsTracks)
        {
            FollowTheTrack(bot, 0);
            AnswerTheFork(bot);
            if (ScoutsTheStandsCamp)
            {
                ScoutTheStandsCamp(bot);
            }
        }

        LeadTheStandCampaign(bot);
        Decide(bot);
    }

    // ------------------------------------------------------------ the stands (step 3b, wave 3б.9, A2-17)

    private int _standTarget;
    private long _standSince;
    private bool _standStormed;
    private readonly Dictionary<int, int> _standFailures = [];

    /// <summary>Step 3b, wave 3б.9: true while the bot's campaign on a stand is called or out (its own raid waits).</summary>
    protected bool StandCampaignOut => _standTarget != 0;

    /// <summary>
    /// Step 3b, wave 3б.13 (A2-24): the nearest found stand nobody watches gets a watcher — «Оставить наблюдать» — while a scout lodge has a scout to spare
    /// (never a resident on his own: he works) and no alarm is on. True when the order goes now.
    /// </summary>
    protected static bool WatchTheStand(BotContext bot)
    {
        if (bot.AlarmOn || !Core.Raids.Scouting.TrackFromLodge(bot.Sim))
        {
            return false;
        }

        foreach (SettlementRecord stand in Core.Raids.StandRules.Found(bot.Sim))
        {
            if (Core.Raids.CampWatch.WhyNot(bot.Sim, EntityId.None, stand.Id) is null)
            {
                bot.Enqueue(new Core.Raids.ScoutOrderCommand(EntityId.None, Core.Raids.ScoutOrder.Stay, stand.Id));
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Step 3b, wave 3б.9 (A2-17, P-314): the nearest stand the player knows (<see cref="Core.Raids.StandRules.Found"/>) is burnt when the card of a
    /// campaign of the default fighters for a stand (no engine, at most <c>standCampaignCap</c>) tells at least «равные силы» (as P-294: the army is
    /// up to its garrison by the estimate the player sees): «Выступить» with «сжечь», and «Штурм!» at the field camp (<see cref="LeadTheStandCampaign"/>).
    /// True when the campaign is called now; false when there is no such stand, the army is too weak, the hero is busy or another party is out.
    /// </summary>
    protected bool BurnTheStand(BotContext bot)
    {
        GameWorld world = bot.World;
        // Not while a raid is on its way (a stand is pitched as the raid sets out from it, before the warning: the army would leave the town
        // to the raid) — the stand is burnt between the raids.
        if (_standTarget != 0 || bot.AlarmOn || !bot.HeroFree || Core.Raids.PlayerRaidRules.HasParty(world) || Core.Raids.RaidDecision.RaidUnderway(world))
        {
            return false;
        }

        (int cx, int cy) = bot.CenterTile;
        SettlementRecord stand = Core.Raids.StandRules.Found(bot.Sim).Where(s => _standFailures.GetValueOrDefault(s.Id) < 2)
            .OrderBy(s => ((long)(s.X - cx) * (s.X - cx)) + ((long)(s.Y - cy) * (s.Y - cy))).ThenBy(s => s.Id).FirstOrDefault();
        if (stand.Id == 0)
        {
            return false;
        }

        List<EntityId> fighters = Core.Raids.CampaignRules.DefaultFighters(bot.Sim, stand.Id);
        if (fighters.Count == 0 || Core.Raids.CampaignEstimate.Of(bot.Sim, stand.Id, fighters) is not { } estimate || estimate.Band < Core.Raids.StrengthBand.Even)
        {
            bot.Wait("stand_army_weak");
            return false;
        }

        // Step 4, wave 4.13 (A3-21): «Разорить» — a stand plundered is ashes (StandRules.OnTaken), whoever the army is (before: «Сжечь» with a
        // fighter who could fell the chief's tent, «грабить» with archers only). After two campaigns that came home with the stand standing it
        // is left alone.
        string mode = FactionNames.AssaultModes[(int)AssaultMode.Plunder];
        if (Core.Raids.CampaignRules.WhyNot(bot.Sim, stand.Id, mode, default) is { } why)
        {
            bot.Wait("stand_" + why);
            return false;
        }

        bot.CancelTask();
        bot.Enqueue(new CampaignSetCommand(stand.Id, mode, default, Wagon: CampaignWagon)); // step 4, wave 4.10 (A3-19)
        (_standTarget, _standSince, _standStormed) = (stand.Id, bot.Tick, false);
        bot.Note($"stand: the campaign on stand {stand.Id} (camp {stand.Owner}) is called on day {bot.Day} with {fighters.Count} fighters, the card says {estimate.Band}");
        return true;
    }

    // The campaign on a stand, every decision while it is out: «Штурм!» once the field camp stands; done once it is home.
    private void LeadTheStandCampaign(BotContext bot)
    {
        if (_standTarget == 0)
        {
            return;
        }

        if (!Core.Raids.CampaignRules.TryGet(bot.World, out PartyRecord party) || party.Target != _standTarget)
        {
            if (bot.Tick - _standSince >= StrategyRunner.DecisionTicks * 2)
            {
                bool taken = StrategicSettlements.TryGet(bot.World, _standTarget, out SettlementRecord stand) && Core.Raids.StandRules.IsTaken(stand);
                bot.Note($"stand: the campaign on stand {_standTarget} is home on day {bot.Day}, the stand {(taken ? "taken" : "stands")} ({LastRaidEnd(bot.World)})");
                if (!taken)
                {
                    _standFailures[_standTarget] = _standFailures.GetValueOrDefault(_standTarget) + 1;
                }

                _standTarget = 0;
            }

            return;
        }

        if (party.Phase != CampaignPhase.Muster)
        {
            bot.CancelTask(); // the campaign leads the hero
        }

        if (party.Phase == CampaignPhase.Camp && !_standStormed)
        {
            bot.Enqueue(new CampaignOrderCommand(Core.Raids.CampaignRules.AssaultOrder));
            _standStormed = true;
        }
    }

    /// <summary>
    /// Step 3b, wave 3б.8 (A2-17): the track of a raid from a stand finds the stand, not its camp, and the bots do not march on a stand yet; once
    /// the stand is found the free hero walks on to its camp (as the player follows the clan's path further), so a campaign on the camp finds it
    /// explored when its garrison is low — as when the track found the camp itself.
    /// </summary>
    private static void ScoutTheStandsCamp(BotContext bot)
    {
        GameWorld world = bot.World;
        if (bot.AlarmOn || !bot.HeroFree || world.Factions.LastRaid is not { } last || !StrategicSettlements.TryGet(world, last.Source, out SettlementRecord stand)
            || !stand.IsStand || !Core.Raids.Scouting.IsFound(world, stand) || !StrategicSettlements.TryGet(world, stand.Owner, out SettlementRecord camp)
            || camp.State == SettlementState.Destroyed || Core.Raids.Scouting.IsFound(world, camp))
        {
            return;
        }

        bot.ExploreTo(camp.X, camp.Y, 20);
    }

    // Wave 5a: the chests and ruins the hero gave up on (unreachable) or opened, per bot.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BotContext, HashSet<int>> _sought = [];

    /// <summary>
    /// Wave 5a (the fame gate of an era): the hero, free, explores for fame — it goes to the nearest unopened chest or ruins (through
    /// the fog) and opens it. False when it is busy, none is left within <paramref name="maxTiles"/> of the center, the food is short
    /// or a raid is announced (then a walk out is called off: the chief stays home).
    /// </summary>
    protected static bool SeekFame(BotContext bot, int maxTiles = 160)
    {
        // Not while the settlement needs its chief at home: food short (the hero forages), a raid announced or on the map.
        Core.Raids.RaidForecast threat = Core.Raids.RaidForecast.Of(bot.Sim);
        if (bot.AlarmOn || threat.Outlook is Core.Raids.RaidOutlook.Coming or Core.Raids.RaidOutlook.OnMap
            || (bot.Population > 0 && bot.Food < bot.FoodNeed * 3))
        {
            if (bot.Task is HeroTaskKind.Explore or HeroTaskKind.Open)
            {
                bot.CancelTask();
            }

            return false;
        }

        if (bot.Task is HeroTaskKind.Explore or HeroTaskKind.Open)
        {
            return true;
        }

        // The chief's fame comes first: gathering (a fifth of a resident's yield since wave 5a) waits.
        if (bot.Task == HeroTaskKind.Gather)
        {
            bot.CancelTask();
        }

        if (bot.Task != HeroTaskKind.None || !bot.HeroFree)
        {
            return false;
        }

        HashSet<int> given = _sought.GetValue(bot, _ => []);
        (int hx, int hy) = bot.HeroTile;
        (int cx, int cy) = Core.Buildings.Construction.GetTerritory(bot.Sim) is { } land ? (land.CenterX, land.CenterY) : (hx, hy);
        int best = -1;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < bot.World.Pois.Count; i++)
        {
            Core.WorldGen.PointOfInterest poi = bot.World.Pois.Get(i);
            if (bot.World.Pois.IsOpened(i) || given.Contains(i) || poi.Kind == Core.WorldGen.PoiKind.Lair
                || Math.Max(Math.Abs(poi.X - cx), Math.Abs(poi.Y - cy)) > maxTiles)
            {
                continue;
            }

            int d = Math.Max(Math.Abs(poi.X - hx), Math.Abs(poi.Y - hy));
            if (d < bestDistance)
            {
                (best, bestDistance) = (i, d);
            }
        }

        if (best < 0)
        {
            return false;
        }

        Core.WorldGen.PointOfInterest target = bot.World.Pois.Get(best);
        if (bestDistance > 3 || !bot.World.Fog.IsExplored(target.X, target.Y))
        {
            int failures = bot.ExploreFailures;
            bot.ExploreTo(target.X, target.Y, 2);
            if (bot.ExploreFailures > failures)
            {
                given.Add(best);
            }

            return true;
        }

        bot.Open(target.X, target.Y);
        given.Add(best);
        return true;
    }

    /// <summary>
    /// Wave 5a: true when the next center of the settlement waits for the chief's fame alone — its other requirements hold (the
    /// residents are there) and the chief's level is short of what it asks.
    /// </summary>
    protected static bool WaitsForFame(BotContext bot)
    {
        Core.Content.BuildingDef hall = bot.Def("town_hall");
        int next = bot.Count("town_hall") == 0 ? 0 : bot.World.Buildings.Get(bot.Own("town_hall")[0]).Level;
        if (next >= hall.Levels.Count)
        {
            return false;
        }

        // Only the fame is short: every other requirement of the next center level holds (the residents are there).
        Core.Content.BuildingLevelDef target = hall.Levels[next];
        Core.Content.RequirementDef? level = target.Requirements.FirstOrDefault(r => r.Kind == Core.Buildings.Construction.HeroLevelRequirement);
        return level is not null && Core.Heroes.ChiefRules.Level(bot.Sim) < (level.Count ?? 1)
            && Core.Buildings.Construction.FirstUnmetRequirement(bot.Sim, target with { Requirements = [.. target.Requirements.Where(r => r != level)] }) is null;
    }

    /// <summary>Takes the first talent offered (none without an offer).</summary>
    protected static void ChooseTalent(BotContext bot)
    {
        IReadOnlyList<Core.Content.TalentDef> offer = Core.Heroes.ChiefRules.Offer(bot.Sim);
        if (offer.Count == 0)
        {
            return;
        }

        bot.Enqueue(new Core.Sim.ChooseTalentCommand(offer[0].Id));
    }

    protected abstract void Decide(BotContext bot);

    // ------------------------------------------------------------ founding

    /// <summary>
    /// The start every settler makes by hand: the hero fells trees for the campfire (5 wood), then the storage (30). True once
    /// both stand (the storage may still be building).
    /// </summary>
    protected static bool FoundCamp(BotContext bot, bool withStorage = true)
    {
        if (!bot.HasCenter)
        {
            if (bot.Stock("wood") >= bot.Def("campfire").Levels[0].Cost[0].Count)
            {
                bot.TryPlace("campfire", 2, 12, bot.HeroTile);
            }
            else
            {
                Grind(bot, "wood", 60);
            }

            return false;
        }

        if (withStorage && bot.Count("storage") == 0)
        {
            if (!bot.TryPlace("storage", 3, 16))
            {
                Grind(bot, "wood", 40);
            }

            return false;
        }

        return true;
    }

    /// <summary>The hero gathers <paramref name="amount"/> more <paramref name="item"/> when it has no task.</summary>
    protected static void Grind(BotContext bot, string item, int amount)
    {
        if (bot.Task == HeroTaskKind.None && bot.HeroFree && item is "wood" or "stone" or "berries")
        {
            bot.GatherUntil(item, bot.Backpack(item) + amount);
        }
    }

    /// <summary>The hero's default work: the item a build of this decision missed, else wood or stone up to the caps; above both it rests.</summary>
    protected static void GrindNeed(BotContext bot, int amount = 60, int woodCap = 1500, int stoneCap = 600)
    {
        string? item = bot.ShortItems.FirstOrDefault(i => i is "wood" or "stone");
        if (item is null)
        {
            // Nothing short: keep stocks up to the caps, stone first when it is the scarcer; above both the hero rests. Wave 1b:
            // never above the settlement's "hold N" (the residents gather up to it; more only fills the storage).
            woodCap = CapAtHold(bot.Hold("wood"), woodCap);
            stoneCap = CapAtHold(bot.Hold("stone"), stoneCap);
            item = bot.Stock("stone") < stoneCap && bot.Stock("stone") * 3 < bot.Stock("wood") ? "stone"
                : bot.Stock("wood") < woodCap ? "wood"
                : bot.Stock("stone") < stoneCap ? "stone"
                : null;
        }

        if (item is null)
        {
            bot.Wait("hero_rests_stock_full");
            return;
        }

        Grind(bot, item, item == "stone" ? amount / 2 : amount);
    }

    private static int CapAtHold(int hold, int cap) => hold < 0 ? cap : Math.Min(hold, cap);

    /// <summary>Hands berries (and anything else) in once the hero carries some: food in the backpack feeds nobody.</summary>
    protected static void HandInFood(BotContext bot, int atLeast = 15)
    {
        if (bot.Task == HeroTaskKind.None && bot.HeroFree && bot.Backpack("berries") >= atLeast && bot.Count("storage") > 0)
        {
            bot.DepositAll();
        }
    }

    // ------------------------------------------------------------ settlement

    protected static int UnderConstruction(BotContext bot, string id) =>
        bot.Own(id).Count(b => bot.World.Buildings.Get(b).State == BuildingState.Constructing);

    /// <summary>Builds a house whenever fewer than <paramref name="spare"/> places are free (one at a time).</summary>
    protected static bool KeepHousing(BotContext bot, int spare = 2, int maxHouses = int.MaxValue)
    {
        if (bot.FreePlaces >= spare || bot.Population >= bot.Content.Economy.MaxResidents || bot.Count("house") >= maxHouses
            || UnderConstruction(bot, "house") > 0)
        {
            return false;
        }

        // Wave 3 (MOT-003): at the era's house limit a player upgrades the lowest house instead (one more place each level).
        if (Construction.EraLimitOf(bot.Sim, bot.Def("house")) is >= 0 and var limit && Construction.CountOwned(bot.Sim, "house") >= limit)
        {
            EntityId lowest = EntityId.None;
            int level = int.MaxValue;
            foreach (EntityId h in bot.Own("house"))
            {
                Building b = bot.World.Buildings.Get(h);
                if (b.State == BuildingState.Active && b.Level < bot.Def("house").Levels.Count && b.Level < level)
                {
                    (lowest, level) = (h, b.Level);
                }
            }

            return lowest != EntityId.None && bot.Upgrade(lowest);
        }

        return bot.TryPlace("house", 3, 30);
    }

    /// <summary>One field for every two farmers (at least one once there is a farmer); berries by hand when food runs short.</summary>
    protected static void KeepFood(BotContext bot, string field = "field", int perField = 2, bool heroForages = true)
    {
        int farmers = bot.CountProfession("farmer");
        int wanted = farmers == 0 ? 0 : Math.Max(1, (farmers + perField - 1) / perField);
        if (bot.Count(field) < wanted && UnderConstruction(bot, field) == 0)
        {
            bot.TryPlace(field, 4, 30);
        }

        if (heroForages && bot.Population > 0 && bot.Food < bot.FoodNeed * 2 && bot.Task == HeroTaskKind.None && bot.HeroFree)
        {
            bot.Wait("food_low");
            Grind(bot, "berries", 20);
        }
    }

    /// <summary>A new storage once the storages are three quarters full.</summary>
    protected static void KeepStorage(BotContext bot, int fullPermille = 750)
    {
        if (bot.StorageUsedPermille() >= fullPermille && UnderConstruction(bot, "storage") == 0)
        {
            bot.TryPlace("storage", 4, 30);
        }
    }

    /// <summary>The town hall replaces the campfire once the population allows it (village era).</summary>
    protected static void KeepTownHall(BotContext bot)
    {
        if (bot.Count("town_hall") == 0)
        {
            if (bot.Meets("town_hall"))
            {
                bot.TryPlace("town_hall", 2, 14);
            }

            return;
        }

        EntityId hall = bot.Own("town_hall")[0];
        Building b = bot.World.Buildings.Get(hall);

        // Step 3a, wave 3а.3 (A1-09): the next level waits for the town's prosperity alone — a player lifts it the way the advisor says
        // (a well, a road to a house without one, a market…), one thing a decision.
        if (b.State == BuildingState.Active && WaitsForProsperity(bot))
        {
            LiftProsperity(bot);
            bot.Wait("prosperity:town_hall_up");
            return;
        }

        if (b.State == BuildingState.Active && b.Level < bot.Def("town_hall").Levels.Count && bot.Meets("town_hall", b.Level + 1))
        {
            if (!bot.Upgrade(hall))
            {
                bot.Wait("materials:town_hall_up");

                // Wave 5a: a player who saves up for the next center raises the holds "hold N" its cost needs (the castle's boards).
                foreach (Core.Content.ItemAmountDef c in bot.Def("town_hall").Levels[b.Level].Cost)
                {
                    int index = bot.Content.Labor.LimitIndexOf(c.Item);
                    if (index >= 0 && bot.World.StockHolds[index] >= 0 && bot.World.StockHolds[index] < c.Count)
                    {
                        bot.SetHold(c.Item, c.Count);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): true when the next level of the center waits for the town's prosperity alone (the advisor's
    /// «мало достатка» stands: its residents are there).
    /// </summary>
    protected static bool WaitsForProsperity(BotContext bot)
    {
        (long current, long target, bool alone) = Game.Advice.Advisor.ProsperityFor(bot.Sim);
        return alone && current < target;
    }

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): one step that lifts the town's prosperity, the advisor's «Исправить» of «мало достатка»
    /// (<see cref="Game.Advice.AdvisorFixes.LiftProsperity"/>): the building it names is placed, the road it lays is laid. False when it has
    /// nothing to do now.
    /// </summary>
    protected static bool LiftProsperity(BotContext bot)
    {
        Game.Advice.FixAction action = Game.Advice.AdvisorFixes.LiftProsperity(bot.Sim);
        switch (action.Intent)
        {
            case Game.Advice.FixIntent.Command:
                bot.Enqueue(action.Command!);
                return true;
            case Game.Advice.FixIntent.Place:
                return UnderConstruction(bot, action.Id!) == 0 && bot.TryPlace(action.Id!, 3, 14);
            default:
                return false;
        }
    }

    /// <summary>At least <paramref name="count"/> buildings of <paramref name="id"/> (one placed per decision).</summary>
    protected static bool Ensure(BotContext bot, string id, int count = 1, int minDistance = 5, int maxDistance = 34)
    {
        if (bot.Count(id) >= count || UnderConstruction(bot, id) > 0)
        {
            return false;
        }

        return bot.TryPlace(id, minDistance, maxDistance);
    }

    /// <summary>Every finished building of <paramref name="id"/> gets an unlimited order of <paramref name="recipe"/> and, with <paramref name="staff"/>, a worker by the building's "+".</summary>
    protected static void RunWorkshops(BotContext bot, string id, string? recipe = null, bool staff = true)
    {
        foreach (EntityId w in bot.Own(id))
        {
            if (bot.World.Buildings.Get(w).State != BuildingState.Active)
            {
                continue;
            }

            if (staff)
            {
                bot.Staff(w, 1);
            }

            bot.KeepWorkshop(w, recipe);
        }
    }

    /// <summary>
    /// Step 2 wave 2.3в: no "want N" any more; the lumberjacks, farmers and stonemasons come by themselves (the automatic wants).
    /// A planning player who wants more farmers than they give pins free hands to the fields by their "+" (one per decision)
    /// while the farmers are fewer than <paramref name="farmers"/>; the miners come from the mines' "+" (<see cref="KeepMine"/>).
    /// True when a command went out.
    /// </summary>
    protected static bool KeepFarmers(BotContext bot, int farmers)
    {
        if (bot.CountProfession("farmer") >= farmers)
        {
            return false;
        }

        foreach (string id in new[] { "field", "wheat_field" })
        {
            foreach (EntityId field in bot.Own(id))
            {
                if (bot.Staff(field, bot.WorkSlots(field), planned: false))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Iteration 2 (Б23): «Доверить командиру» for the city's defence as soon as its battle opens (the raid's warning): the alarm's posts
    /// and the defence's commander hold it, the bot gives no order of the fight.
    /// </summary>
    protected static void DelegateDefence(BotContext bot)
    {
        if (Core.Battle.BattleRules.CityTheatre(bot.World) is { Delegated: false } theatre)
        {
            bot.Enqueue(new BattleDelegateCommand(theatre.Id));
        }
    }

    /// <summary>
    /// Wave 2b: calls the militia once raiders are on the map, unless one stands or the price says it cannot be called. It goes home
    /// by itself with the alarm. (The call at the raid's warning went with the bot defend_militia, step 2 wave 2.8.)
    /// </summary>
    protected void CallMilitiaOnRaid(BotContext bot)
    {
        GameWorld world = bot.World;
        if (world.Combat.Militia is not null || !world.Combat.Alarm.On)
        {
            return;
        }

        bool due = world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement && p.State == PartyState.Engaged);
        if (due && Core.Raids.AlarmRules.QuoteMilitia(bot.Sim).Refusal is null && _militiaAlarm != world.Combat.Alarm.SinceTick)
        {
            // One call per alarm: a militia that went home (all wounded) is not called again into the same fight.
            _militiaAlarm = world.Combat.Alarm.SinceTick;
            bot.Enqueue(new CallMilitiaCommand(true));
        }
    }

    /// <summary>Active workshops of the given types.</summary>
    protected static int ActiveCount(BotContext bot, params string[] ids) =>
        ids.Sum(id => bot.Own(id).Count(b => bot.World.Buildings.Get(b).State == BuildingState.Active));

    // ------------------------------------------------------------ mine

    /// <summary>
    /// The vein (with stock) nearest to the center, or null; wave 4: only one farther than <paramref name="beyond"/> tiles when
    /// asked (a mine behind an outpost even once the town's land has grown).
    /// </summary>
    protected static Vein? NearestVein(BotContext bot, int beyond = 0)
    {
        (int cx, int cy) = bot.CenterTile;
        Vein? best = null;
        int bestDistance = int.MaxValue;
        foreach (Vein v in bot.World.Map.Veins)
        {
            int d = Math.Max(Math.Abs(v.X - cx), Math.Abs(v.Y - cy));
            if (d > beyond && d < bestDistance)
            {
                bestDistance = d;
                best = v;
            }
        }

        return best;
    }

    /// <summary>
    /// A mine on the nearest vein, staffed with miners: the hero explores the vein first; outside the territory an outpost
    /// goes next to it first (village era). False while it is not there yet.
    /// </summary>
    protected static bool KeepMine(BotContext bot, int maxDistance = 220, int beyond = 0)
    {
        // The crew by the mine's "+" (step 2 wave 2.3в: the only way to miners, no residents window's want). Step 2 wave 2.4б: an
        // outpost's cart takes the ore home once a day by itself, no garrison needed.
        foreach (EntityId mine in bot.Own("mine"))
        {
            bot.Staff(mine, bot.WorkSlots(mine));
        }

        if (bot.Count("mine") > 0)
        {
            return true;
        }

        if ((beyond > 0 ? NearestVein(bot, beyond) ?? NearestVein(bot) : NearestVein(bot)) is not { } vein)
        {
            bot.Note("mine: the map has no vein");
            return false;
        }

        (int cx, int cy) = bot.CenterTile;
        int distance = Math.Max(Math.Abs(vein.X - cx), Math.Abs(vein.Y - cy));
        if (distance > maxDistance)
        {
            bot.Note($"mine: the nearest vein is {distance} tiles away");
            bot.Wait("mine_far");
            return false;
        }

        if (!bot.World.Fog.IsExplored(vein.X, vein.Y))
        {
            if (bot.HeroFree && bot.Task != HeroTaskKind.Explore)
            {
                bot.ExploreTo(vein.X, vein.Y, 3);
            }

            bot.Wait("mine_explore");
            return false;
        }

        if (Construction.IsInTerritory(bot.Sim, vein.X, vein.Y, 1, 1))
        {
            if (!bot.TryPlace("mine", 0, vein.Radius + 2, (vein.X, vein.Y), pad: false))
            {
                bot.Wait("mine_place");
            }

            return false;
        }

        if (bot.Count("outpost") == 0)
        {
            if (!bot.Meets("outpost"))
            {
                bot.Wait("mine_needs_village");
                return false;
            }

            bot.Note($"mine: the vein is outside the territory ({distance} tiles), an outpost goes first");
            bot.TryPlace("outpost", vein.Radius + 1, vein.Radius + 8, (vein.X, vein.Y));
            return false;
        }

        bot.Wait("mine_outpost_building");
        return false;
    }

    // ------------------------------------------------------------ military

    /// <summary>
    /// Recruits into every barracks while weapons last: <paramref name="guards"/> swordsmen and <paramref name="archers"/> archers at most, and
    /// <paramref name="most"/> recruits at most in this call.
    /// </summary>
    protected static void Recruit(BotContext bot, int guards, int archers, int most = int.MaxValue)
    {
        if (bot.AlarmOn)
        {
            return; // a recruit in the middle of a fight walks straight into it
        }

        foreach (EntityId barracks in bot.Own("barracks"))
        {
            if (most > 0 && bot.CountProfession("guard") < guards && bot.Recruit(barracks, "guard"))
            {
                most--;
            }

            if (most > 0 && bot.CountProfession("archer") < archers && bot.Recruit(barracks, "archer"))
            {
                most--;
            }
        }
    }

    private readonly HashSet<EntityId> _stationed = [];

    /// <summary>Sends the archers up the towers (two per tower), as the player does with a right click on a tower.</summary>
    protected void ManTowers(BotContext bot)
    {
        if (bot.AlarmOn)
        {
            return;
        }

        DefId archer = bot.Id("archer");
        List<EntityId> free = [.. bot.Fighters().Where(f => bot.World.Residents.TryGet(f, out Core.Residents.Resident r) && r.Profession == archer && !_stationed.Contains(f))];
        foreach (EntityId tower in bot.Own("tower"))
        {
            if (free.Count == 0)
            {
                return;
            }

            if (bot.World.Buildings.Get(tower).State != BuildingState.Active || _stationed.Contains(tower))
            {
                continue;
            }

            List<EntityId> up = [.. free.Take(2)];
            free.RemoveAll(up.Contains);
            bot.Enqueue(new CommandStationCommand(new UnitSelection(up), tower));
            _stationed.Add(tower);
            foreach (EntityId a in up)
            {
                _stationed.Add(a);
            }
        }
    }

    private int _ringRadius;

    /// <summary>
    /// A square wall ring around the center with towers at the corners and a gate on the south side: radius = the farthest
    /// building + 3 when it starts; a few segments per decision as wood allows. Step 3a (A1-16): a piece on a tree or a rock is
    /// placed as any other, its site waits while the residents clear it (the hero no longer clears the gaps); tiles that cannot take
    /// a wall (water, slopes, veins) stay open. Returns the ring radius (0 before the village era).
    /// </summary>
    protected int BuildWallRing(BotContext bot, int segmentsPerDecision = 6, bool ring = false)
    {
        if (!bot.Meets("wall") || bot.ShortItems.Contains("wood"))
        {
            return 0; // a wall waits while a house or a field of this decision lacks wood
        }

        // Step 3a, wave 3а.5 (A1-27): the whole ring in one order (towers, gate and walls of the same square, as one blueprint); once its sites
        // have left the queue the segments below only fill the gaps the ring left.
        if (ring && !_ringOrdered && TryOrderRing(bot))
        {
            return _ringRadius;
        }

        if (ring && _ringOrdered && Blueprints.SitesOfRing(bot.World, 1).Count > 0)
        {
            return _ringRadius;
        }

        (int cx, int cy) = bot.CenterTile;
        if (_ringRadius == 0)
        {
            int far = 6;
            foreach (Building b in bot.World.Buildings.Values)
            {
                // The settlement's own cluster: a mine at a far outpost stays outside the ring.
                if (b.Settlement == Building.PlayerSettlement && Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Y - cy)) <= 40)
                {
                    (int w, int h) = Construction.FootprintOf(Construction.DefOf(bot.Content, b), b.Rotation);
                    far = Math.Max(far, Math.Max(Math.Max(Math.Abs(b.X - cx), Math.Abs(b.X + w - 1 - cx)), Math.Max(Math.Abs(b.Y - cy), Math.Abs(b.Y + h - 1 - cy))));
                }
            }

            _ringRadius = Math.Min(far + 3, bot.Era.TerritoryRadius - 2);
        }

        int r = _ringRadius;
        foreach ((int x, int y) in new[] { (cx - r - 1, cy - r - 1), (cx + r, cy - r - 1), (cx - r - 1, cy + r), (cx + r, cy + r) })
        {
            if (bot.World.Tiles.GetOccupant(x, y) == EntityId.None && bot.CanBuild("tower") && IsPaidOrder(bot, "tower", x, y))
            {
                bot.PlaceAt("tower", x, y);
                return r;
            }
        }

        int placed = 0;
        for (int i = -r; i <= r && placed < segmentsPerDecision; i++)
        {
            foreach ((int x, int y) in new[] { (cx + i, cy - r), (cx + i, cy + r), (cx - r, cy + i), (cx + r, cy + i) })
            {
                bool gate = y == cy + r && (x == cx || x == cx + 1);
                if (gate || placed >= segmentsPerDecision || bot.World.Tiles.IsOccupied(x, y))
                {
                    continue;
                }

                if (!bot.CanBuild("wall"))
                {
                    bot.Wait("materials:wall:" + bot.Missing("wall"));
                    return r;
                }

                if (IsPaidOrder(bot, "wall", x, y))
                {
                    bot.PlaceAt("wall", x, y);
                    placed++;
                }
            }
        }

        if (placed == 0 && bot.Count("gate") == 0 && bot.CanBuild("gate") && IsPaidOrder(bot, "gate", cx, cy + r))
        {
            bot.PlaceAt("gate", cx, cy + r);
        }

        return r;
    }

    private bool _ringOrdered;

    // Step 3a, wave 3а.5 (A1-27): the ring of BuildWallRing's square as one order as soon as the walls are due (its blueprints take the wood as it
    // comes); true when it was sent. A ring Core refuses (its size: a square wider than the data's longest side) leaves the segments to it.
    private bool TryOrderRing(BotContext bot)
    {
        (int cx, int cy) = bot.CenterTile;
        if (_ringRadius == 0)
        {
            int far = 6;
            foreach (Building b in bot.World.Buildings.Values)
            {
                if (b.Settlement == Building.PlayerSettlement && Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Y - cy)) <= 40)
                {
                    (int w, int h) = Construction.FootprintOf(Construction.DefOf(bot.Content, b), b.Rotation);
                    far = Math.Max(far, Math.Max(Math.Max(Math.Abs(b.X - cx), Math.Abs(b.X + w - 1 - cx)), Math.Max(Math.Abs(b.Y - cy), Math.Abs(b.Y + h - 1 - cy))));
                }
            }

            _ringRadius = Math.Min(far + 3, bot.Era.TerritoryRadius - 2);
        }

        int r = _ringRadius;
        RingPlan plan = Rings.Plan(bot.Sim, cx - r, cy - r, cx + r, cy + r);
        if (plan.Reason != BuildResult.Ok)
        {
            bot.Wait("ring:" + Construction.NameOf(plan.Reason));
            return false;
        }

        bot.Enqueue(new PlaceRingCommand(cx - r, cy - r, cx + r, cy + r));
        bot.Note($"ring: {plan.Walls} walls, {plan.Towers} towers, {plan.Gates} gates, {plan.Refused} gaps at radius {r}");
        _ringOrdered = true;
        return true;
    }

    // Step 3a (A1-16): Core takes the order and its materials are there — on clear ground the site starts at once, on trees and rocks
    // it waits for the clearing (no blueprint short of materials: the ring is built as the wood allows).
    private static bool IsPaidOrder(BotContext bot, string id, int x, int y) => Construction.CheckOrder(bot.Sim, id, x, y, 0) is { IsOk: true, Waits: false };

    // ------------------------------------------------------------ trade

    /// <summary>Sells everything above <paramref name="keep"/> (per item; items not listed keep nothing) to the partner.</summary>
    protected static int SellSurplus(BotContext bot, IReadOnlyDictionary<string, int> keep, IReadOnlySet<string>? only = null)
    {
        if (bot.Partner is null)
        {
            return 0;
        }

        int sold = 0;
        foreach (TradeGoodDef good in bot.Content.Trade.Goods)
        {
            if (good.Sell <= 0 || (only is not null && !only.Contains(good.Item)))
            {
                continue;
            }

            int surplus = bot.Stock(good.Item) - keep.GetValueOrDefault(good.Item);
            if (surplus > 0)
            {
                sold += bot.Sell(good.Item, surplus);
            }
        }

        return sold;
    }

    // ------------------------------------------------------------ the own raid

    private RaidStage _raid;
    private int _raidCamp = -1;
    private long _raidSince;

    /// <summary>Where the own raid stands (the strategies' report).</summary>
    protected RaidStage RaidState => _raid;

    /// <summary>Tick the last own raid was done (the fighters back home and released); -1 before the first.</summary>
    protected long RaidDoneTick { get; private set; } = -1;

    /// <summary>
    /// The player's own raid on the nearest orc camp (FR-WAR-09/10): every fighter follows the hero, the raid sets out
    /// («Разорить»: wave 5b destroyed a camp still plundered from the raid before — «ослабить, потом штурм», the goal's milestones; step 4
    /// wave 4.13 the same aim does it, <see cref="Core.Raids.PlunderRules.Burns"/>), the hero walks to the camp through the fog; afterwards the
    /// hero walks home and the fighters are released. Call it every decision once the strategy wants to raid.
    /// </summary>
    protected void RunRaid(BotContext bot, bool ram = false, bool ladders = false)
    {
        GameWorld world = bot.World;
        switch (_raid)
        {
            case RaidStage.None:
                if (!TryNearestCamp(bot, out SettlementRecord camp))
                {
                    bot.Note("raid: no orc camp left on the map");
                    _raid = RaidStage.Done;
                    RaidDoneTick = bot.Tick;
                    return;
                }

                if (bot.AlarmOn || !bot.HeroFree)
                {
                    return;
                }

                // Wave 5b-1: a ram first, built at the barracks while the wood and the lumber are there (a day at most, then without).
                if (ram && !PrepareRam(bot))
                {
                    return;
                }

                _siegeOrdered = false;

                List<EntityId> fighters = bot.Fighters();
                if (fighters.Count == 0)
                {
                    bot.Wait("raid_no_fighters");
                    return;
                }

                bot.CancelTask();
                bot.Enqueue(UnitOrderCommand.Follow(new UnitSelection(fighters.Take(bot.Content.Factions.PlayerRaidFighters))));
                bot.Enqueue(CampaignSetCommand.Raid(camp.Id, "plunder"));
                _raidCamp = camp.Id;
                _raid = RaidStage.Marching;
                _raidSince = bot.Tick;
                return;
            case RaidStage.Marching or RaidStage.Assault:
                if (!Core.Raids.PlayerRaidRules.HasParty(world))
                {
                    if (bot.Tick - _raidSince < StrategyRunner.DecisionTicks * 2)
                    {
                        return; // the order executes in the next tick
                    }

                    _raid = RaidStage.Home;
                    bot.Note($"raid: ended on day {bot.Day} ({LastRaidEnd(world)})");
                    return;
                }

                if (!StrategicSettlements.TryGet(world, _raidCamp, out SettlementRecord target))
                {
                    _raid = RaidStage.Home;
                    return;
                }

                MarchWithTheSquad(bot, target);
                if (_raid == RaidStage.Assault && !_siegeOrdered && (ram || ladders))
                {
                    OrderTheStorm(bot, target, ram, ladders);
                }

                if (bot.Tick - _raidSince > bot.TicksPerDay * 3)
                {
                    bot.Note("raid: called off after three days");
                    bot.Enqueue(CampaignSetCommand.Raid(_raidCamp, "none"));
                    _raid = RaidStage.Home;
                }

                return;
            case RaidStage.Home:
                if (!bot.HeroFree)
                {
                    return;
                }

                (int cx, int cy) = bot.CenterTile;
                (int hx, int hy) = bot.HeroTile;
                if (Math.Max(Math.Abs(hx - cx), Math.Abs(hy - cy)) > 8)
                {
                    if (bot.Task != HeroTaskKind.Explore)
                    {
                        bot.ExploreTo(cx, cy, 6);
                    }

                    return;
                }

                List<EntityId> back = bot.Fighters();
                if (back.Count > 0)
                {
                    bot.Enqueue(UnitOrderCommand.Release(new UnitSelection(back)));
                }

                _raid = RaidStage.Done;
                RaidDoneTick = bot.Tick;
                return;
        }
    }

    private int _waited;
    private bool _siegeOrdered;
    private long _ramWaitSince = -1;

    /// <summary>Wave 5b-1: rams the bot built for its raids.</summary>
    protected int RamsBuilt { get; private set; }

    /// <summary>Wave 5b-1: ladder orders the bot gave at a camp's wall.</summary>
    protected int LadderOrders { get; private set; }

    // Wave 5b-1: a ram of the player stands (true: march), or one is on order or is ordered now (false: wait for it); without wood,
    // lumber or a barracks, or after a day of waiting, the raid goes without one (true).
    private bool PrepareRam(BotContext bot)
    {
        GameWorld world = bot.World;
        if (world.Combatants.Entities.ToArray().Any(e => Core.Siege.SiegeWorks.IsEngine(bot.Sim, e) && world.Combatants.Get(e).Faction == FactionIds.Player))
        {
            _ramWaitSince = -1;
            return true;
        }

        _ramWaitSince = _ramWaitSince < 0 ? bot.Tick : _ramWaitSince;
        if (bot.Tick - _ramWaitSince > bot.TicksPerDay)
        {
            return true;
        }

        EntityId barracks = world.Buildings.Entities.ToArray().FirstOrDefault(b => world.Buildings.Get(b) is { Settlement: Building.PlayerSettlement, State: BuildingState.Active } bb
            && Construction.DefOf(bot.Content, bb).Id == "barracks");
        if (barracks == EntityId.None)
        {
            return true;
        }

        if (Core.Siege.SiegeWorks.TryGetOrder(world, barracks, out _))
        {
            bot.Wait("raid_ram_building");
            return false;
        }

        if (Core.Siege.SiegeWorks.WhyNotBuild(bot.Sim, barracks, "orc_ram") is null)
        {
            bot.Enqueue(new BuildEngineCommand(barracks, "orc_ram"));
            RamsBuilt++;
            bot.Note($"raid: a ram is ordered at the barracks on day {bot.Day}");
            return false;
        }

        return true;
    }

    private long _enginesWaitSince = -1;

    /// <summary>Wave 4a (Б13, 06_plan 4a-4): engines the bot ordered for its campaigns (ram, mantlets, ballistas).</summary>
    protected int EnginesOrdered { get; private set; }

    /// <summary>
    /// Wave 4a (Б13, P9/P10): the campaign waits for its engines — the barracks' ram and the workshop's mantlets and ballistas the bot wants
    /// (the engines of the earlier campaigns that came home count). True when they all stand, or after two days of waiting (the campaign
    /// goes without what is missing); false while one is on order or ordered now. A building or a reason the bot cannot help
    /// (the era, no blueprint) does not hold the campaign up.
    /// </summary>
    protected bool PrepareEngines(BotContext bot, int rams, int mantlets, int ballistas, int catapults = 0)
    {
        GameWorld world = bot.World;
        _enginesWaitSince = _enginesWaitSince < 0 ? bot.Tick : _enginesWaitSince;
        bool waiting = false;
        foreach ((string unit, int wanted, string site) in new[]
        {
            ("orc_ram", rams, "barracks"), ("siege_mantlet", mantlets, "siege_workshop"), ("siege_ballista", ballistas, "siege_workshop"),
            ("siege_catapult", catapults, "siege_workshop"),
        })
        {
            if (wanted <= 0 || Core.Siege.SiegeWorks.CountEngines(bot.Sim, bot.Id(unit)) >= wanted)
            {
                continue;
            }

            EntityId building = bot.Own(site).FirstOrDefault(b => BotQueries.IsActive(bot, b));
            if (building == EntityId.None)
            {
                continue;
            }

            if (Core.Siege.SiegeWorks.TryGetOrder(world, building, out _))
            {
                waiting = true;
                continue;
            }

            string? why = Core.Siege.SiegeWorks.WhyNotBuild(bot.Sim, building, unit);
            if (why is null)
            {
                bot.Enqueue(new BuildEngineCommand(building, unit));
                EnginesOrdered++;
                bot.Note($"campaign: a {unit} is ordered at the {site} on day {bot.Day}");
                waiting = true;
            }
            else if (why == Core.Siege.SiegeWorks.NoMaterials)
            {
                bot.Wait("engine_materials");
                waiting = true;
            }
        }

        if (!waiting || bot.Tick - _enginesWaitSince > 2 * bot.TicksPerDay)
        {
            _enginesWaitSince = -1;
            return true;
        }

        return false;
    }

    // Wave 5b-1: at the camp the ram storms the gate and half the swordsmen carry a ladder to the weakest stretch of wall.
    private void OrderTheStorm(BotContext bot, SettlementRecord camp, bool ram, bool ladders)
    {
        _siegeOrdered = true;
        GameWorld world = bot.World;
        List<EntityId> members = Core.Raids.PlayerRaidRules.Members(world);
        EntityId engine = world.Combatants.Entities.ToArray().FirstOrDefault(e => Core.Siege.SiegeWorks.IsEngine(bot.Sim, e) && world.Combatants.Get(e).Faction == FactionIds.Player
            && bot.Sim.Positions.TryGet(e, out Position p) && Math.Max(Math.Abs(p.TileX - camp.X), Math.Abs(p.TileY - camp.Y)) <= 40);
        EntityId gate = SettlementMaterializer.BuildingsOf(world, camp.Id).FirstOrDefault(b => Construction.DefOf(bot.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        if (ram && engine != EntityId.None && gate != EntityId.None)
        {
            bot.Enqueue(new CommandBreachCommand(new UnitSelection([engine]), gate));
        }

        List<EntityId> swords = [.. members.Where(m => m != world.HeroEntity && world.Combatants.TryGet(m, out Combatant c)
            && bot.Content.Get<UnitDef>(c.Unit) is { IsRanged: false, Engine: null })];
        if (ladders && swords.Count >= 2 && bot.Sim.Positions.TryGet(world.HeroEntity, out Position hero))
        {
            int wall = world.SiegeHooks.WeakestWall(bot.Sim, camp.Id, (hero.TileY * world.Size) + hero.TileX);
            if (wall >= 0 && CommandOrders.WhyNotLadder(bot.Sim, new UnitSelection(swords.Take(swords.Count / 2)), wall) is null)
            {
                bot.Enqueue(new CommandLadderCommand(new UnitSelection(swords.Take(swords.Count / 2)), wall));
                LadderOrders++;
            }
        }
    }

    /// <summary>Hops the hero waited for the squad to catch up during the own raid.</summary>
    protected int SquadWaits { get; private set; }

    // The march as a careful player leads it: the hero (2 ticks a tile) is faster than the residents (3), so after each hop it
    // waits until every member is within 8 tiles; it stops 30 tiles from the camp until the squad stands around it, then
    // steps into the assault radius (the raid engages) and stays at its edge while the fighters storm.
    private void MarchWithTheSquad(BotContext bot, SettlementRecord camp)
    {
        if (!bot.HeroFree || !Core.Raids.PlayerRaidRules.TryGetParty(bot.World, out PartyRecord party))
        {
            return;
        }

        (int hx, int hy) = bot.HeroTile;
        int lag = 0;
        foreach (EntityId member in Core.Raids.PlayerRaidRules.Members(bot.World))
        {
            if (member != bot.World.HeroEntity && bot.Sim.Positions.TryGet(member, out Position p))
            {
                lag = Math.Max(lag, Math.Max(Math.Abs(p.TileX - hx), Math.Abs(p.TileY - hy)));
            }
        }

        int toCamp = Math.Max(Math.Abs(camp.X - hx), Math.Abs(camp.Y - hy));
        if (party.State == PartyState.Engaged)
        {
            _raid = RaidStage.Assault;
            return; // the hero stays at the edge; the fighters storm
        }

        // A member stuck behind an obstacle does not hold the raid up for more than 20 decisions (100 s) per stop.
        if ((lag > 8 || (toCamp <= 31 && lag > 5)) && _waited < 20)
        {
            _waited++;
            if (bot.Task == HeroTaskKind.Explore)
            {
                bot.CancelTask();
                SquadWaits++;
            }

            return;
        }

        _waited = 0;

        if (bot.Task == HeroTaskKind.None)
        {
            bot.ExploreTo(camp.X, camp.Y, toCamp > 31 ? 30 : 20);
        }
    }

    /// <summary>Starts a new raid later (after <see cref="RaidStage.Done"/>).</summary>
    protected void ResetRaid() => _raid = RaidStage.None;

    private long _trackSentTick = -1;

    /// <summary>Concept rework step 1 (Р5): times the bot sent somebody on a raid's track («Пойти по следу»).</summary>
    public int TracksFollowed { get; private set; }

    /// <summary>
    /// Concept rework step 1 (Р5, «Пойти по следу»): while the last raid's camp is still to be found, sends somebody on its track when the
    /// letter's button would (no refusal). True when <paramref name="camp"/> is that camp and it is not found yet: the bot waits for the scout
    /// or the hunters' word instead of walking the hero there (a player does not know where it is).
    /// </summary>
    protected bool FollowTheTrack(BotContext bot, int camp)
    {
        int source = Core.Raids.Scouting.TrackSource(bot.Sim);
        if (source == 0)
        {
            return false;
        }

        if (Core.Raids.Scouting.WhyNotTrack(bot.Sim) is null && _trackSentTick != bot.Tick)
        {
            _trackSentTick = bot.Tick; // the order goes with the next tick: once per decision
            bot.Enqueue(new Core.Raids.TrackRaidCommand());
            TracksFollowed++;
            bot.Note($"track: somebody went on the track of camp {source} on day {bot.Day}");
        }

        // Step 3b, wave 3б.8: a raid of the camp's stand leaves the stand's track; the bot waits for it all the same.
        return source == camp || StrategicSettlements.HomeOf(bot.World, source) == camp;
    }

    // Step 3b, wave 3б.14 (A2-07): the letter of a scout at a fork is answered at once — «Решай сам», or the stronger way named (once per decision).
    private void AnswerTheFork(BotContext bot)
    {
        if (_forkAnsweredTick == bot.Tick || Core.Raids.TrackFork.Waiting(bot.World) is not { } trip
            || !bot.World.Factions.Trails.TryGet(trip.TrailId, out Core.Raids.RaidTrail trail))
        {
            return;
        }

        int way = LeavesTheForkToTheScout ? Core.Raids.TrackFork.Self : Core.Raids.TrackFork.Stronger(bot.Sim, trail);
        if (Core.Raids.TrackFork.WhyNot(bot.Sim, trip.Scout, way) is null)
        {
            _forkAnsweredTick = bot.Tick;
            bot.Enqueue(new Core.Raids.ScoutOrderCommand(trip.Scout, Core.Raids.ScoutOrder.Branch, way));
            ForksAnswered++;
            bot.Note($"track: answered the fork of trail {trail.Id} with way {way} on day {bot.Day}");
        }
    }

    // ------------------------------------------------------------ the campaign (wave 5b-2, ADR 0029)

    private bool _stormOrdered;

    // Step 4, wave 4.11: the next order of SiegeDays for this campaign.
    private int _siegeDay;
    private bool _fellBack;

    // Step 4, wave 4.12: this campaign goes for the stronghold with the platform; the next engine of StrongholdPlatform to order.
    private bool _platformCampaign;
    private int _platformWork;

    // Step 4, wave 4.12: the orcs' settlement of their top level (the stronghold).
    private static bool IsStronghold(BotContext bot, SettlementRecord camp) =>
        FactionIds.TryOfRace(bot.Content, "orc", out byte orc) && camp.Faction == orc && camp.Level == FactionIds.RaceOf(bot.Content, orc).SettlementLevels.Count - 1;

    /// <summary>Wave 5b-2: «в лагерь» orders the kiting campaign gave (a strike, back to heal, again).</summary>
    protected int KiteCycles { get; private set; }

    /// <summary>
    /// Wave 5b-2: the player's campaign on the nearest orc camp «одним действием» (06_siege_research §3, 07_critic_siege С22): the hero
    /// scouts the camp first when it is still unknown, then the campaign is called with the default fighters («Разорить», which burns the
    /// camp still plundered from the campaign before; «Взять» with <paramref name="take"/>, step 4 wave 4.13) and, once the field camp stands,
    /// the storm is sounded the <paramref name="tactic"/>'s way; the campaign comes home by itself. Uses the raid's stages (<see cref="RaidState"/>).
    /// </summary>
    protected void RunCampaign(BotContext bot, CampaignTactic tactic, bool take = false)
    {
        GameWorld world = bot.World;
        switch (_raid)
        {
            case RaidStage.None:
                if (!TryNearestCamp(bot, SparesStronghold, out SettlementRecord camp))
                {
                    bot.Note("campaign: no orc camp left on the map (" + string.Join(' ', world.Factions.Settlements.Where(s => FactionIds.IsAi(bot.Content, s.Faction))
                        .Select(s => $"#{s.Id}:L{s.Level}:{s.State}{(s.IsSubjugated ? ":sub" : string.Empty)}")) + ")");
                    _raid = RaidStage.Done;
                    RaidDoneTick = bot.Tick;
                    return;
                }

                if (bot.AlarmOn || !bot.HeroFree)
                {
                    return;
                }

                // Concept rework step 1 (Р5): the camp of the last raid is found on its track — «Пойти по следу» as the letter offers it; a
                // campaign on that camp waits for the scout (or the hunters' word) instead of the hero's walk.
                if (FollowTheTrack(bot, camp.Id))
                {
                    bot.Wait("campaign_track");
                    return;
                }

                if (world.Fog.GetState(camp.X, camp.Y) == Core.Fog.FogState.Unknown)
                {
                    bot.ExploreTo(camp.X, camp.Y, 20); // a campaign goes for an explored camp: the hero scouts it first
                    bot.Wait("campaign_scouting");
                    return;
                }

                string mode = Core.Factions.FactionNames.AssaultModes[(int)(take ? AssaultMode.Take : AssaultMode.Plunder)];
                if (Core.Raids.CampaignRules.WhyNot(bot.Sim, camp.Id, mode, default) is { } why)
                {
                    bot.Wait("campaign_" + why);
                    return;
                }

                bot.CancelTask();
                // Step 4, wave 4.12 (A3-09): against the stronghold the large train, for the platform's timber.
                _platformCampaign = StrongholdPlatform.Count > 0 && IsStronghold(bot, camp);
                Core.Raids.WagonSize wagon = _platformCampaign ? Core.Raids.WagonSize.Large : CampaignWagon;
                if (ReadsAdvice && Core.Raids.CampaignPlanRules.Advise(bot.Sim, camp.Id, Core.Raids.CampaignRules.DefaultFighters(bot.Sim, camp.Id)) is { } advice)
                {
                    // Step 4, wave 4.15 (A3-04): «что взять» — the train it names when larger, and a note of the rest.
                    bot.Note($"campaign advice on #{camp.Id}: detail {advice.Mockup.Detail}, {string.Join(' ', advice.Items)}, ladders {advice.Ladders}, train {advice.Wagon}");
                    if (advice.Wagon > wagon)
                    {
                        wagon = advice.Wagon;
                        AdviceWagons++;
                    }
                }

                bot.Enqueue(new CampaignSetCommand(camp.Id, mode, default, Wagon: wagon)); // step 4, wave 4.10 (A3-19)
                _raidCamp = camp.Id;
                _raid = RaidStage.Marching;
                _raidSince = bot.Tick;
                _stormOrdered = false;
                _fellBack = false;
                _siegeDay = 0;
                _platformWork = 0;
                return;
            case RaidStage.Marching or RaidStage.Assault:
                if (!Core.Raids.CampaignRules.TryGet(world, out PartyRecord party))
                {
                    if (bot.Tick - _raidSince < StrategyRunner.DecisionTicks * 2)
                    {
                        return; // the call executes in the next tick
                    }

                    _raid = RaidStage.Done;
                    RaidDoneTick = bot.Tick;
                    bot.Note($"campaign: home on day {bot.Day} ({LastRaidEnd(world)})");
                    return;
                }

                if (party.Phase != CampaignPhase.Muster)
                {
                    bot.CancelTask(); // the campaign leads the hero; the bot's chores wait
                }

                if (party.Phase == CampaignPhase.Camp)
                {
                    StormFromTheCamp(bot, party, tactic);
                }
                else if (party.Phase == CampaignPhase.Assault)
                {
                    _raid = RaidStage.Assault;
                    if (ChiefDuel)
                    {
                        CallTheChiefOut(bot, party);
                    }

                    if (tactic == CampaignTactic.Kite && TooManyWounded(bot, party, 400) && bot.Tick - party.PhaseTick >= 300)
                    {
                        bot.Enqueue(new CampaignOrderCommand(Core.Raids.CampaignRules.CampOrder));
                        _fellBack = true;
                        KiteCycles++;
                    }
                }

                return;
        }
    }

    // Step 4, wave 4.14 (A3-33): in the storm of a stronghold whose hall is surrounded, «Поединок» once the chief's chance is at least the data's
    // botDuelPermille (the bot does not walk its fighters round the hall; the storm does).
    private void CallTheChiefOut(BotContext bot, PartyRecord party)
    {
        GameWorld world = bot.World;
        if (Core.Factions.ChiefHallRules.Def(bot.Sim) is not { } hall || Core.Raids.CampaignRules.WhyNotOrder(bot.Sim, Core.Factions.ChiefHallRules.DuelOrder, -1) is not null
            || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord target))
        {
            return;
        }

        EntityId chief = Core.Factions.ChiefHallRules.ChiefOf(bot.Sim, world, target);
        int chance = chief == EntityId.None ? 0 : Core.Factions.ChiefHallRules.DuelChance(bot.Sim, world, chief);
        if (chance >= hall.BotDuelPermille)
        {
            bot.Enqueue(new CampaignOrderCommand(Core.Factions.ChiefHallRules.DuelOrder));
            DuelsCalled++;
            bot.Note($"campaign: the chief calls the chief of settlement {target.Id} out on day {bot.Day} (chance {chance})");
        }
    }

    // In the field camp: the first storm, the ladders first for «campaign_ladders»; the kiting one storms again once healed (or hungry, or
    // after half a day).
    private void StormFromTheCamp(BotContext bot, PartyRecord party, CampaignTactic tactic)
    {
        GameWorld world = bot.World;
        if (_stormOrdered && !(tactic == CampaignTactic.Kite && _fellBack))
        {
            return;
        }

        if (_fellBack && !TooManyWounded(bot, party, 100) && party.HungryTick == FactionTable.Never && bot.Tick - party.PhaseTick < bot.TicksPerDay / 2)
        {
            return; // healing in the camp
        }

        // Step 4, wave 4.12 (A3-09): before the stronghold the platform's engines first, one a decision; the siege days wait until they stand.
        if (!_stormOrdered && _platformCampaign && (_platformWork < StrongholdPlatform.Count || Core.Raids.SiegePlatformRules.Sites(bot.Sim).Any(s => !s.Built)))
        {
            if (_platformWork < StrongholdPlatform.Count)
            {
                string unit = StrongholdPlatform[_platformWork++];
                int site = Core.Raids.SiegePlatformRules.SiteFor(bot.Sim, unit);
                if (Core.Raids.SiegePlatformRules.WhyNot(bot.Sim, unit, site) is null)
                {
                    bot.Enqueue(new BuildEngineCommand(EntityId.None, unit, site));
                    PlatformOrdered++;
                }
            }

            return;
        }

        // Step 4, wave 4.11 (A3-05): the siege days first — one order a siege day; the storm waits for the day of the last one to end.
        IReadOnlyList<string> days = _platformCampaign ? StrongholdSiegeDays : SiegeDays;
        if (!_stormOrdered && Core.Raids.SiegeDayRules.Of(bot.Sim) is { } siege && (_siegeDay < days.Count || siege.Order != Core.Raids.SiegeOrder.None))
        {
            if (siege.Order == Core.Raids.SiegeOrder.None && _siegeDay < days.Count)
            {
                string order = days[_siegeDay++];
                if (Core.Raids.SiegeDayRules.WhyNot(bot.Sim, order) is null)
                {
                    bot.Enqueue(new CampaignOrderCommand(order));
                    SiegeDaysOrdered++;
                }
            }

            return;
        }

        // Iteration 2 (Б23): «Доверить командиру» — the battle of the approaches goes to the commander, who sounds the storm himself (or
        // takes a broken army home); without a battle to give, the storm as «Выступить» and «Штурм!» alone.
        if (tactic == CampaignTactic.Delegate && Core.Battle.BattleRules.AssaultTheatre(world, party.Target) is { } theatre)
        {
            if (!theatre.Delegated)
            {
                bot.Enqueue(new BattleDelegateCommand(theatre.Id));
            }

            _stormOrdered = true;
            return;
        }

        if (tactic == CampaignTactic.Ladders && !_stormOrdered && StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp)
            && bot.Sim.Positions.TryGet(world.HeroEntity, out Position hero))
        {
            // 06_siege_research §7.3 campaign_ladders as a player plays it (the way of assault_ladders, wave 5b-1): half the swordsmen up a
            // ladder at the weakest stretch, the rest storm the gate — the ladder splits the defence (all of them up one ladder is a trap).
            List<EntityId> swords = [.. Core.Raids.PlayerRaidRules.Members(world).Where(m => m != world.HeroEntity && world.Combatants.TryGet(m, out Combatant c)
                && CombatRules.IsAlive(bot.Sim, m) && bot.Content.Get<UnitDef>(c.Unit) is { IsRanged: false, Engine: null })];
            int wall = world.SiegeHooks.WeakestWall(bot.Sim, camp.Id, (hero.TileY * world.Size) + hero.TileX);
            var half = new UnitSelection(swords.Take(Math.Max(1, swords.Count / 2)));
            if (swords.Count >= 2 && wall >= 0 && CommandOrders.WhyNotLadder(bot.Sim, half, wall) is null)
            {
                bot.Enqueue(new CommandLadderCommand(half, wall));
                LadderOrders++;
            }
        }

        bot.Enqueue(new CampaignOrderCommand(Core.Raids.CampaignRules.AssaultOrder));
        _stormOrdered = true;
        _fellBack = false;
    }

    // True when at least `permille` of the campaign's fighters on the map have less than half their health.
    private static bool TooManyWounded(BotContext bot, PartyRecord party, int permille)
    {
        GameWorld world = bot.World;
        int count = 0;
        int wounded = 0;
        foreach (EntityId member in Core.Raids.RaidTactics.MembersOf(world, party.Id))
        {
            if (member == world.HeroEntity || !CombatRules.IsAlive(bot.Sim, member) || !bot.Sim.Positions.Has(member))
            {
                continue;
            }

            count++;
            Combatant c = world.Combatants.Get(member);
            wounded += (long)c.Hp * 2 < Combatants.MaxHp(bot.Sim, member) ? 1 : 0;
        }

        return count > 0 && (long)wounded * 1000 >= (long)permille * count;
    }

    private static string LastRaidEnd(GameWorld world) =>
        world.FactionEvents.LastOrDefault(e => e.Kind == FactionEventKind.PlayerRaidEnded)?.Reason ?? "?";

    /// <summary>The orc camp nearest to the center that is not destroyed.</summary>
    protected static bool TryNearestCamp(BotContext bot, out SettlementRecord camp) => TryNearestCamp(bot, false, out camp);

    /// <summary>Wave 4b (Г10): the day from which a bot that spares the stronghold (<see cref="SparesStronghold"/>) storms it without waiting for the Horde.</summary>
    protected const int StrongholdSparedUntilDay = 75;

    /// <summary>
    /// Wave 4b (Г10): the campaigns of this bot leave the orcs' stronghold (a camp of the race's last level) alone until the Great Horde is
    /// beaten off (or <see cref="StrongholdSparedUntilDay"/> passes): a stronghold burnt before the Horde is declared leaves the chief
    /// without a place to declare it from (<c>HordeRules</c>), and the final of the ladder never comes.
    /// </summary>
    protected bool SparesStronghold { get; set; }

    /// <summary>The nearest orc camp, leaving the stronghold out while <paramref name="spareStronghold"/> holds and the Horde is not beaten.</summary>
    protected static bool TryNearestCamp(BotContext bot, bool spareStronghold, out SettlementRecord camp)
    {
        camp = default;
        if (!FactionIds.TryOfRace(bot.Content, "orc", out byte orc))
        {
            return false;
        }

        // Only the last free stronghold is spared: while another stands, the chief still has a place to declare the Horde from.
        int top = FactionIds.RaceOf(bot.Content, orc).SettlementLevels.Count - 1;
        bool IsFreeStronghold(SettlementRecord s) => s.Faction == orc && s.Level == top && s.State is SettlementState.Strategic or SettlementState.Active && !s.IsSubjugated;
        bool spare = spareStronghold && !HordeRules.IsBeaten(bot.Sim) && bot.Day < StrongholdSparedUntilDay
            && bot.World.Factions.Settlements.Count(IsFreeStronghold) <= 1;
        (int cx, int cy) = bot.CenterTile;
        return StrategicSettlements.TryGetNearest(bot.World, orc, cx, cy, out camp,
            s => s.State != SettlementState.Destroyed && !s.IsSubjugated && !s.IsStand && !(spare && IsFreeStronghold(s))); // step 3b, wave 3б.8: no bot marches on a stand yet
    }

    // ------------------------------------------------------------ the living world (wave 6, ADR 0030)

    /// <summary>
    /// Wave 6 (К18): sets free or ransoms every captive the player holds (a ransom the faction cannot pay becomes a release); step 3b, wave 3б.6
    /// (A2-21): <see cref="CaptivePolicy.Follow"/> sets the first one free with a scout behind it once a scout can go — it is kept while the refusal
    /// passes by itself (the alarm, a scout out already, nobody free) and set free plainly when it does not (the camp found or gone) — the others as
    /// before. A captive whose answer is still to come is left alone.
    /// </summary>
    protected static void HandleCaptives(BotContext bot, CaptivePolicy policy)
    {
        bool first = true;
        foreach (CaptiveRecord captive in Core.Raids.CaptiveRules.Held(bot.World).ToList())
        {
            if (captive.Answering)
            {
                continue;
            }

            Core.Raids.CaptiveOrder order = Core.Raids.CaptiveOrder.Release;
            if (policy == CaptivePolicy.Ransom && Core.Raids.CaptiveRules.WhyNotRansom(bot.Sim, captive.Id) is null)
            {
                order = Core.Raids.CaptiveOrder.Ransom;
            }
            else if (policy == CaptivePolicy.Follow && first)
            {
                first = false;
                string? why = Core.Raids.CaptiveFollow.WhyNot(bot.Sim, captive.Id);
                if (why is Core.Raids.Scouting.InAlarm or Core.Raids.Scouting.AlreadyOut or Core.Raids.Scouting.NoScout)
                {
                    continue; // kept for the scout: asked again on the next decision
                }

                order = why is null ? Core.Raids.CaptiveOrder.ReleaseFollow : Core.Raids.CaptiveOrder.Release;
            }

            bot.Enqueue(new Core.Sim.CaptiveOrderCommand(captive.Id, order));
        }
    }
}

/// <summary>How a campaign bot storms (wave 5b-2, 06_siege_research §7.3, 07_critic_siege С22, С27).</summary>
internal enum CampaignTactic
{
    /// <summary>No campaign: the raid of slice C6 (<see cref="StrategyBase.RunRaid"/>).</summary>
    None,

    /// <summary>«Выступить» and «Штурм!» only, the default roles (С22).</summary>
    Auto,

    /// <summary>Half the swordsmen carry a ladder to the weakest stretch of wall and climb it, the rest storm the gate.</summary>
    Ladders,

    /// <summary>Strike, fall back to the field camp to heal, strike again (С27).</summary>
    Kite,

    /// <summary>Iteration 2 (Б23): at the field camp the battle goes to the commander («Доверить командиру»), who storms by himself.</summary>
    Delegate,
}

/// <summary>Stages of the own raid (<see cref="StrategyBase.RunRaid"/>).</summary>
internal enum RaidStage
{
    None,
    Marching,
    Assault,
    Home,
    Done,
}
