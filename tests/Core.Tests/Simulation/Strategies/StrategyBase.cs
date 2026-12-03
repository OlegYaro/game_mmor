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
    /// Wave 5a: the talent branch this strategy prefers (null: the first talent offered); the bot takes a talent as soon as a level
    /// offers one, the preferred branch when it is in the offer.
    /// </summary>
    protected virtual string? TalentBranch => null;

    /// <summary>
    /// Concept rework step 1 (Р5): true for a strategy that presses «Пойти по следу» when the letter of a raid's end offers it (every
    /// decision while the last raid's camp is still to be found and somebody can go).
    /// </summary>
    protected virtual bool FollowsTracks => false;

    public void Act(BotContext bot)
    {
        ChooseTalent(bot, TalentBranch);
        if (FollowsTracks)
        {
            FollowTheTrack(bot, 0);
        }

        Decide(bot);
    }

    /// <summary>
    /// Wave 5a (AP11): orders the first blueprint's gear the forge takes now, while the storages keep twice its ingots over (the
    /// soldiers' weapons come first) and the treasury its gold and a reserve of 100.
    /// </summary>
    protected static void ForgeGear(BotContext bot)
    {
        Core.Sim.GameWorld world = bot.World;
        if (world.Chief.ForgeOrders.Count > 0)
        {
            return;
        }

        foreach (Core.Content.DefId id in world.Chief.Blueprints)
        {
            Core.Content.GearDef gear = bot.Content.Get<Core.Content.GearDef>(id);
            bool spare = gear.Forge!.Cost.All(c => c.Item == Core.Economy.FoodSupply.TaxItem
                ? world.Treasury >= c.Count + 100
                : bot.Stored(c.Item) >= c.Count * 2);
            if (spare && Core.Heroes.GearRules.CheckForge(bot.Sim, gear.Id) == Core.Heroes.ForgeRefusal.None)
            {
                bot.Enqueue(new Core.Sim.ForgeGearCommand(gear.Id));
                return;
            }
        }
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

    /// <summary>Takes the offered talent of <paramref name="branch"/>, else the first offered (none without an offer).</summary>
    protected static void ChooseTalent(BotContext bot, string? branch)
    {
        IReadOnlyList<Core.Content.TalentDef> offer = Core.Heroes.ChiefRules.Offer(bot.Sim);
        if (offer.Count == 0)
        {
            return;
        }

        Core.Content.TalentDef pick = offer.FirstOrDefault(t => t.Branch == branch) ?? offer[0];
        bot.Enqueue(new Core.Sim.ChooseTalentCommand(pick.Id));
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
    /// A player who does not plan the trades (wave 1b): wants a third of the residents each as lumberjacks, farmers and
    /// stonemasons (what the automatic pattern gave before), rounded up, and leaves the rest to the laborers.
    /// </summary>
    protected static void KeepNaiveWants(BotContext bot)
    {
        int third = (bot.Population + 2) / 3;
        bot.SetWant("lumberjack", third);
        bot.SetWant("farmer", third);
        bot.SetWant("stonemason", third);
    }

    /// <summary>
    /// The residents window's "want N" (wave 1b): farmers, stonemasons, miners and lumberjacks (by default one in six of the
    /// residents, at least one) as targets; free laborers take a short trade by themselves, the rest of the residents stay
    /// laborers (they build, unload, help on the fields while food is short). Craftsmen come from the workshops' "+".
    /// </summary>
    protected static bool KeepProfessions(BotContext bot, int farmers, int stonemasons, int miners, int craftsmen, int lumberjacks = -1)
    {
        _ = craftsmen;
        int lumber = lumberjacks >= 0 ? lumberjacks : Math.Max(1, bot.Population / 6);
        bool changed = bot.SetWant("farmer", farmers);
        changed |= bot.SetWant("stonemason", stonemasons);
        changed |= bot.SetWant("miner", miners);
        changed |= bot.SetWant("lumberjack", lumber);
        return changed;
    }

    /// <summary>Calls everyone to arms once raiders are on the map (villagers fight with clubs then).</summary>
    protected static void CallToArmsOnRaid(BotContext bot)
    {
        GameWorld world = bot.World;
        if (world.Combat.Alarm is { On: true, CallToArms: false } && world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement && p.State == PartyState.Engaged))
        {
            bot.Enqueue(new CallToArmsCommand(true));
        }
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
    /// Wave 2b: calls the militia once raiders are on the map (with <paramref name="atWarning"/> already at the raid's warning),
    /// unless one stands or the price says it cannot be called. It goes home by itself with the alarm.
    /// </summary>
    protected void CallMilitiaOnRaid(BotContext bot, bool atWarning)
    {
        GameWorld world = bot.World;
        if (world.Combat.Militia is not null || !world.Combat.Alarm.On)
        {
            return;
        }

        bool due = world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement
            && (p.State == PartyState.Engaged || (atWarning && p.State is PartyState.Gathering or PartyState.Marching && bot.Sim.Tick >= p.WarnTick)));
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
    protected bool KeepMine(BotContext bot, int maxDistance = 220, bool staff = true, bool postSoldier = true, int beyond = 0)
    {
        // The crew by the mine's "+": with miners made in the residents window first, "+" takes a miner (its profession does
        // the work). An outpost's convoy hauls the ore home only with crews and a soldier in the outpost's garrison.
        foreach (EntityId mine in bot.Own("mine"))
        {
            if (staff || bot.CountProfession("miner") > 0)
            {
                bot.Staff(mine, bot.WorkSlots(mine));
            }
        }

        OutpostNeedsSoldier = false;
        foreach (EntityId outpost in bot.Own("outpost"))
        {
            if (postSoldier && BotQueries.IsActive(bot, outpost) && bot.Crew(outpost) == 0 && !bot.Recruit(outpost, "guard") && !bot.Recruit(outpost, "archer"))
            {
                OutpostNeedsSoldier = true;
                bot.Wait("outpost_needs_soldier");
                if (bot.Soldiers() > 0)
                {
                    bot.Note($"outpost: soldiers exist but none can be posted to the outpost ({Core.Jobs.JobBoard.RecruitCheck(bot.Sim, outpost)})");
                }
            }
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

    /// <summary>
    /// True when an outpost stands without a soldier and no weapon is there to recruit one: its convoy cannot haul the ore
    /// home (set by <see cref="KeepMine"/>).
    /// </summary>
    protected bool OutpostNeedsSoldier { get; private set; }

    // ------------------------------------------------------------ military

    /// <summary>Recruits into every barracks while weapons last: <paramref name="guards"/> swordsmen and <paramref name="archers"/> archers at most.</summary>
    protected static void Recruit(BotContext bot, int guards, int archers)
    {
        if (bot.AlarmOn)
        {
            return; // a recruit in the middle of a fight walks straight into it
        }

        foreach (EntityId barracks in bot.Own("barracks"))
        {
            if (bot.CountProfession("guard") < guards)
            {
                bot.Recruit(barracks, "guard");
            }

            if (bot.CountProfession("archer") < archers)
            {
                bot.Recruit(barracks, "archer");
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
    /// Wave 2: the first tile of the wall ring a tree or a rock keeps open, or null (the hero clears it: a careful player closes
    /// the gaps raiders walk through).
    /// </summary>
    protected (int X, int Y)? RingGap { get; private set; }

    /// <summary>
    /// A square wall ring around the center with towers at the corners and a gate on the south side: radius = the farthest
    /// building + 3 when it starts; a few segments per decision as wood allows. Tiles that cannot take a wall (trees, rocks,
    /// water, slopes) stay open. Returns the ring radius (0 before the village era).
    /// </summary>
    protected int BuildWallRing(BotContext bot, int segmentsPerDecision = 6)
    {
        if (!bot.Meets("wall") || bot.ShortItems.Contains("wood"))
        {
            return 0; // a wall waits while a house or a field of this decision lacks wood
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
            if (bot.World.Tiles.GetOccupant(x, y) == EntityId.None && bot.CanBuild("tower") && Construction.CheckPlacement(bot.Sim, "tower", x, y, 0).IsOk)
            {
                bot.PlaceAt("tower", x, y);
                return r;
            }
        }

        int placed = 0;
        if (RingGap is { } gap && (bot.World.Tiles.GetEffectiveResource(gap.X, gap.Y) == ResourceKind.None || bot.Unclearable.Contains((gap.Y * bot.World.Size) + gap.X)))
        {
            RingGap = null;
        }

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

                PlacementResult placement = Construction.CheckPlacement(bot.Sim, "wall", x, y, 0);
                if (placement.IsOk)
                {
                    bot.PlaceAt("wall", x, y);
                    placed++;
                }
                else if (placement.Reason == BuildResult.ResourceInTheWay && RingGap is null && !bot.Unclearable.Contains((y * bot.World.Size) + x))
                {
                    RingGap = (x, y);
                }
            }
        }

        if (placed == 0 && bot.Count("gate") == 0 && bot.CanBuild("gate") && Construction.CheckPlacement(bot.Sim, "gate", cx, cy + r, 0).IsOk)
        {
            bot.PlaceAt("gate", cx, cy + r);
        }

        return r;
    }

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

    // ------------------------------------------------------------ a human town's market

    private TownStage _town;
    private int _townId = -1;
    private long _townSince;
    private int _townFailures;

    /// <summary>Trips to a human town's market that ended without a deal.</summary>
    protected int TownFailures => _townFailures;

    /// <summary>The human town nearest to the center that is not destroyed.</summary>
    protected static bool TryNearestTown(BotContext bot, out SettlementRecord town)
    {
        town = default;
        if (!FactionIds.TryOfRace(bot.Content, "human", out byte human))
        {
            return false;
        }

        (int cx, int cy) = bot.CenterTile;
        return StrategicSettlements.TryGetNearest(bot.World, human, cx, cy, out town, s => s.State != SettlementState.Destroyed);
    }

    /// <summary>
    /// A trip of the hero to the nearest human town's market (M5 slice C3): through the fog to the town, next to its market,
    /// <paramref name="deal"/> while the town is the trade partner (true when done), then home. Returns true in the decision
    /// the trip ends (with or without a deal); call it every decision while it runs.
    /// </summary>
    protected bool VisitTown(BotContext bot, Func<BotContext, bool> deal)
    {
        if (!bot.HeroFree)
        {
            return false;
        }

        if (_town != TownStage.None && bot.Tick - _townSince > bot.TicksPerDay * 2 && _town != TownStage.Returning)
        {
            bot.Note("town: the trip took two days, the hero turns back");
            _townFailures++;
            _town = TownStage.Returning;
        }

        switch (_town)
        {
            case TownStage.None:
                if (!TryNearestTown(bot, out SettlementRecord town))
                {
                    bot.Note("town: no human town on the map");
                    return true;
                }

                _townId = town.Id;
                _townSince = bot.Tick;
                bot.ExploreTo(town.X, town.Y, 12);
                _town = TownStage.Going;
                return false;
            case TownStage.Going:
                if (bot.Task != HeroTaskKind.None)
                {
                    return false;
                }

                if (!StrategicSettlements.TryGet(bot.World, _townId, out SettlementRecord target))
                {
                    _town = TownStage.Returning;
                    return false;
                }

                (int hx, int hy) = bot.HeroTile;
                if (Math.Max(Math.Abs(hx - target.X), Math.Abs(hy - target.Y)) > 14)
                {
                    bot.ExploreTo(target.X, target.Y, 12);
                    if (bot.Task == HeroTaskKind.None)
                    {
                        bot.Note("town: no way to the town through the fog");
                        _townFailures++;
                        _town = TownStage.Returning;
                    }

                    return false;
                }

                if (MarketTile(bot, _townId) is not { } tile)
                {
                    bot.Wait("town_market_missing");
                    DefId marketDef = bot.Id(bot.Content.Trade.MarketBuilding ?? "market");
                    int markets = bot.World.Buildings.Values.ToArray().Count(b => b.Def == marketDef);
                    int ofTown = bot.World.Buildings.Values.ToArray().Count(b => b.Settlement == _townId);
                    (int ccx, int ccy) = bot.CenterTile;
                    bool inTerritory = Construction.GetTerritory(bot.Sim) is { } land && land.Contains(hx, hy);
                    bot.Note($"town: no reachable market tile at settlement {_townId} (state {target.State}, level {target.Level}, {Math.Max(Math.Abs(target.X - ccx), Math.Abs(target.Y - ccy))} tiles from the center, the hero inside the own territory: {inTerritory}); markets on the map {markets}, its buildings {ofTown}");
                    return false;
                }

                bot.WalkTo(tile.X, tile.Y);
                _town = TownStage.AtMarket;
                return false;
            case TownStage.AtMarket:
                if (bot.Task != HeroTaskKind.None || bot.HeroMoving)
                {
                    return false;
                }

                if (bot.Partner is not { Kind: Core.Trade.TradePartnerKind.Town } partner)
                {
                    bot.Note("town: the hero stands at the market but the town does not trade with it");
                    _townFailures++;
                    _town = TownStage.Returning;
                    return false;
                }

                if (partner.Closed != Core.Trade.TradeRefusal.None)
                {
                    bot.Note("town: the market is closed (" + partner.Closed + ")");
                    _townFailures++;
                    _town = TownStage.Returning;
                    return false;
                }

                if (deal(bot))
                {
                    _town = TownStage.Returning;
                }

                return false;
            case TownStage.Returning:
                (int cx, int cy) = bot.CenterTile;
                (int x, int y) = bot.HeroTile;
                if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) <= 10 || !bot.HasCenter)
                {
                    _town = TownStage.None;
                    return true;
                }

                if (bot.Task == HeroTaskKind.None)
                {
                    bot.ExploreTo(cx, cy, 8);
                }

                return false;
        }

        return false;
    }

    /// <summary>True while a town trip runs.</summary>
    protected bool OnTownTrip => _town != TownStage.None;

    // A passable tile next to the market of settlement `id` the hero can reach, or null (the town is not on the map yet).
    private static (int X, int Y)? MarketTile(BotContext bot, int id)
    {
        DefId market = bot.Id(bot.Content.Trade.MarketBuilding ?? "market");
        (int hx, int hy) = bot.HeroTile;
        ReadOnlySpan<EntityId> owners = bot.World.Buildings.Entities;
        Span<Building> buildings = bot.World.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Def != market || buildings[i].Settlement != id)
            {
                continue;
            }

            Building b = buildings[i];
            (int w, int h) = Construction.FootprintOf(Construction.DefOf(bot.Content, b), b.Rotation);
            for (int r = 1; r <= 3; r++)
            {
                for (int y = b.Y - r; y <= b.Y + h - 1 + r; y++)
                {
                    for (int x = b.X - r; x <= b.X + w - 1 + r; x++)
                    {
                        if (bot.World.Pathfinder.Grid.Contains(x, y) && bot.World.Pathfinder.Grid.IsPassable(x, y)
                            && bot.World.Pathfinder.IsReachable(hx, hy, x, y))
                        {
                            return (x, y);
                        }
                    }
                }
            }
        }

        return null;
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
    /// (plunder; wave 5b: destroy when the camp is still plundered from the raid before — «ослабить, потом штурм», the goal's
    /// milestones), the hero walks to the camp through the fog; afterwards the hero walks home and the fighters are released.
    /// Call it every decision once the strategy wants to raid.
    /// </summary>
    protected void RunRaid(BotContext bot, bool destroy = true, bool ram = false, bool ladders = false)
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
                bot.Enqueue(new CommandFollowCommand(new UnitSelection(fighters.Take(bot.Content.Factions.PlayerRaidFighters))));
                bot.Enqueue(new SetRaidModeCommand(camp.Id, destroy && camp.State == SettlementState.Plundered ? "destroy" : "plunder"));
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

                if (target.State == SettlementState.Plundered && destroy && target.AssaultMode != AssaultMode.Destroy)
                {
                    bot.Enqueue(new SetRaidModeCommand(_raidCamp, "destroy"));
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
                    bot.Enqueue(new SetRaidModeCommand(_raidCamp, "none"));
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
                    bot.Enqueue(new CommandReleaseCommand(new UnitSelection(back)));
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

        return source == camp;
    }

    // ------------------------------------------------------------ the campaign (wave 5b-2, ADR 0029)

    private bool _stormOrdered;
    private bool _fellBack;

    /// <summary>Wave 5b-2: «в лагерь» orders the kiting campaign gave (a strike, back to heal, again).</summary>
    protected int KiteCycles { get; private set; }

    /// <summary>
    /// Wave 5b-2: the player's campaign on the nearest orc camp «одним действием» (06_siege_research §3, 07_critic_siege С22): the hero
    /// scouts the camp first when it is still unknown, then the campaign is called with the default fighters (plunder; destroy when
    /// the camp is still plundered from the campaign before) and, once the field camp stands, the storm is sounded the
    /// <paramref name="tactic"/>'s way; the campaign comes home by itself. Uses the raid's stages (<see cref="RaidState"/>).
    /// </summary>
    protected void RunCampaign(BotContext bot, CampaignTactic tactic, bool subjugate = false)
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

                string mode = subjugate ? Core.Factions.FactionNames.AssaultModes[(int)AssaultMode.Subjugate]
                    : camp.State == SettlementState.Plundered ? "destroy" : "plunder";
                if (Core.Raids.CampaignRules.WhyNot(bot.Sim, camp.Id, mode, default) is { } why)
                {
                    bot.Wait("campaign_" + why);
                    return;
                }

                bot.CancelTask();
                bot.Enqueue(new CampaignSetCommand(camp.Id, mode, default));
                _raidCamp = camp.Id;
                _raid = RaidStage.Marching;
                _raidSince = bot.Tick;
                _stormOrdered = false;
                _fellBack = false;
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
            s => s.State != SettlementState.Destroyed && !s.IsSubjugated && !(spare && IsFreeStronghold(s)));
    }

    // ------------------------------------------------------------ the living world (wave 6, ADR 0030)

    /// <summary>
    /// Wave 6 (§E п. 6): hands over the goods a good neighbour's open order asks for as soon as the main storages hold them; a lair order
    /// is not handed over (the bot does not clear lairs for it).
    /// </summary>
    protected static void DeliverOrders(BotContext bot)
    {
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(bot.Content); faction++)
        {
            if (Core.Factions.OrderRules.IsGiver(bot.Content, faction) && Core.Factions.OrderRules.WhyNotDeliver(bot.Sim, faction) is null)
            {
                bot.Enqueue(new Core.Sim.OrderDeliverCommand(FactionIds.NameOf(bot.Content, faction)));
                bot.Note($"order of faction {faction} delivered on day {bot.Day}");
            }
        }
    }

    /// <summary>Wave 6 (К18): sets free or ransoms every captive the player holds (a ransom the faction cannot pay becomes a release).</summary>
    protected static void HandleCaptives(BotContext bot, CaptivePolicy policy)
    {
        foreach (CaptiveRecord captive in Core.Raids.CaptiveRules.Held(bot.World).ToList())
        {
            if (policy == CaptivePolicy.Ransom && Core.Raids.CaptiveRules.WhyNotRansom(bot.Sim, captive.Id) is null)
            {
                bot.Enqueue(new Core.Sim.CaptiveRansomCommand(captive.Id));
            }
            else
            {
                bot.Enqueue(new Core.Sim.CaptiveReleaseCommand(captive.Id));
            }
        }
    }
}

/// <summary>Stages of a trip to a town's market (<see cref="StrategyBase"/>).</summary>
internal enum TownStage
{
    None,
    Going,
    AtMarket,
    Returning,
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
