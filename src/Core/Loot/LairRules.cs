using System.Runtime.CompilerServices;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Logging;
using Core.Pathfinding;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;

namespace Core.Loot;

/// <summary>
/// The places of power (wave 4, Q9, MOT-016, CON-005, MOT-015; <see cref="LairSites"/> for what they are): the <c>lairs</c>
/// system brings a lair's guard onto the map and takes it off again, hands a place to the player when its guard falls, pays
/// the held places every morning and sends the orcs' bands against them.
/// </summary>
/// <remarks>
/// <para><b>Guard.</b> Once in a think interval (<see cref="CombatBalanceDef.ThinkIntervalTicks"/>) a lair not taken whose guard
/// is not on the map gets it when the hero or a soldier the player leads or sends (an order of the player, following the hero;
/// not one on its patrol) stands within <see cref="LairBalanceDef.MaterializeTiles"/>:
/// today's fighters (<see cref="LairSites.GuardToday"/>) on its post tiles (<see cref="LairSites.PostTiles"/>), each holding its
/// own post (melee defending it, shooters holding it). The guard leaves the map unharmed (the points it lost come back) once no
/// such fighter is within <see cref="LairBalanceDef.DematerializeTiles"/> and none of its fighters took damage for
/// <see cref="LairBalanceDef.QuietTicks"/>.</para>
/// <para><b>Taking.</b> When the last fighter of a lair not taken dies (<see cref="OnFighterKilled"/>, in the fight), the place
/// is the player's in the same tick (this system runs after the fight): its point is opened (the only saved trace), the cache is
/// rolled from the <c>loot</c> stream and handed out like a chest's (the hero's backpack when it stands within the
/// dematerialize range, else the storages; gold into the treasury), and its captive, if it holds one, comes to the settlement
/// when a house has room and the resident limit allows, else goes to the people (a relation modifier of
/// <see cref="LairBalanceDef.CaptiveReason"/> with the first trading race). A lair whose post tiles are all blocked has no guard
/// to stand: the first fighter of the player near it takes it.</para>
/// <para><b>Income.</b> At the start of a day, after the tax (<see cref="CollectIncome"/>), every held place without a band on it
/// pays its <see cref="LairKindDef.IncomeGold"/> into the treasury (ledger <see cref="LedgerFlow.Found"/>); a held grove adds its
/// <see cref="LairKindDef.ArrivalPoints"/> to the wanderer's chance (<see cref="Arrivals"/>).</para>
/// <para><b>Attacks</b> (<see cref="LairAttackDef"/>). At the first tick of an hour, for every held place: the herald warns
/// <see cref="LairAttackDef.WarnHours"/> before this week's attack (<see cref="LairSites.AttackTickOfWeek"/>), and at the attack
/// the nearest camp of the faction on the strategic layer whose garrison can send a raid (<see cref="RaidDecision.MinSourceGarrison"/>)
/// sends a band of <see cref="LairAttackDef.CampPointsPermille"/> of its raid points (<see cref="RaidDecision.RaidPoints"/>, the
/// wave 2a model; at least <see cref="LairAttackDef.MinPoints"/>, composed like a garrison) out of its garrison. The band appears
/// <see cref="LairAttackDef.SpawnTiles"/> from the place towards the camp and walks to the posts of the place. A beaten band is
/// lost to the camp; a band still on the place <see cref="LairAttackDef.HoldHours"/> after it set out (the earliest order tick of
/// its fighters) and quiet goes home with its points and <see cref="LairAttackDef.PlunderDaysOfIncome"/> days of the place's income
/// out of the treasury (ledger <see cref="LedgerFlow.Lost"/>).</para>
/// <para>Nothing of this is saved besides the opened points and the fighters (their posts tell which place they stand for);
/// the list of places emptied in a tick lives only within that tick.</para>
/// </remarks>
internal static class LairRules
{
    /// <summary>Log category of the places of power.</summary>
    public const string LogCategory = "lairs";

    /// <summary>The name of a lair's cache in the loot log and events.</summary>
    public const string CacheKind = "lair";

    private const int Permille = 1000;

    // Rings searched around the band's entry point for a tile it can stand on.
    private const int EntryRings = 8;

    private static readonly ConditionalWeakTable<GameWorld, List<int>> _emptied = [];

    /// <summary>The <c>lairs</c> system (see the class remarks).</summary>
    internal static void Update(Simulation sim)
    {
        if (sim.World is not { } world || !LairSites.IsEnabled(sim))
        {
            return;
        }

        List<int> emptied = _emptied.GetValue(world, _ => []);
        if (emptied.Count > 0)
        {
            int[] points = [.. emptied.Distinct().Order()];
            emptied.Clear();
            foreach (int point in points)
            {
                if (world.Pois.IsOpened(point))
                {
                    Defended(sim, world, point);
                }
                else
                {
                    Take(sim, world, point);
                }
            }
        }

        if (sim.Tick % Math.Max(1, sim.Content.Combat.ThinkIntervalTicks) == 0)
        {
            Guards(sim, world);
        }

        int ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        if (sim.Tick % ticksPerHour == 0)
        {
            Attacks(sim, world, ticksPerHour);
        }
    }

    /// <summary>
    /// Called by the fight when <paramref name="entity"/> died (its health is 0 already): the last fighter of a place marks the
    /// place emptied for this tick's <see cref="Update"/>.
    /// </summary>
    internal static void OnFighterKilled(Simulation sim, GameWorld world, EntityId entity)
    {
        if (!LairSites.IsEnabled(sim) || !LairSites.IsOccupant(sim, entity, out int point))
        {
            return;
        }

        foreach (EntityId other in LairSites.OccupantsOf(sim, point))
        {
            if (other != entity)
            {
                return;
            }
        }

        _emptied.GetValue(world, _ => []).Add(point);
    }

    /// <summary>The morning income of the held places (see the class remarks); called by the economy after the tax.</summary>
    internal static void CollectIncome(Simulation sim, GameWorld world)
    {
        if (!LairSites.IsEnabled(sim))
        {
            return;
        }

        (int gold, _) = LairSites.Yield(sim);
        if (gold <= 0)
        {
            return;
        }

        int added = Treasury.Add(sim, gold, LedgerFlow.Found);
        world.AddLairEvent(sim.Tick, LairEventKind.Income, -1, -1, -1, string.Empty, added, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The places of power pay {gold} gold", LogField.Of("gold", added));
    }

    /// <summary>
    /// The console's <c>lair take</c>: hands lair <paramref name="point"/> to the player as if its guard had fallen (its guard on
    /// the map goes). False with the reason when it is no lair or is taken.
    /// </summary>
    internal static bool DevTake(Simulation sim, int point, out string? reason)
    {
        if (sim.World is not { } world || !LairSites.IsLair(sim, point))
        {
            reason = "no place of power there";
            return false;
        }

        if (world.Pois.IsOpened(point))
        {
            reason = "the place is the player's already";
            return false;
        }

        Remove(sim, LairSites.OccupantsOf(sim, point));
        Take(sim, world, point);
        reason = null;
        return true;
    }

    /// <summary>
    /// The console's <c>lair attack</c>: the orcs' band comes for held lair <paramref name="point"/> now (its warning skipped).
    /// False with the reason when it is not held, a band stands there already or no camp can send one.
    /// </summary>
    internal static bool DevAttack(Simulation sim, int point, out string? reason)
    {
        if (sim.World is not { } world || !LairSites.IsLair(sim, point) || !world.Pois.IsOpened(point))
        {
            reason = "no place of power of the player there";
            return false;
        }

        if (LairSites.OccupantsOf(sim, point).Count > 0)
        {
            reason = "a band stands there already";
            return false;
        }

        if (!SpawnBand(sim, world, point))
        {
            reason = "no camp can send a band";
            return false;
        }

        reason = null;
        return true;
    }

    // Brings guards onto the map near the player's fighters and takes quiet ones off far from them.
    private static void Guards(Simulation sim, GameWorld world)
    {
        LairBalanceDef lairs = LairSites.Balance(sim);
        List<(int X, int Y)> fighters = PlayerFighters(sim, world);
        Dictionary<int, List<EntityId>> occupants = OccupantsByPoint(sim, world);
        foreach (int point in LairSites.All(sim))
        {
            if (world.Pois.IsOpened(point))
            {
                continue;
            }

            PointOfInterest poi = world.Pois.Get(point);
            int nearest = int.MaxValue;
            foreach ((int x, int y) in fighters)
            {
                nearest = Math.Min(nearest, Math.Max(Math.Abs(x - poi.X), Math.Abs(y - poi.Y)));
            }

            List<EntityId> guard = occupants.GetValueOrDefault(point) ?? [];
            if (guard.Count == 0 && nearest <= lairs.MaterializeTiles)
            {
                SpawnGuard(sim, world, point);
            }
            else if (guard.Count > 0 && nearest > lairs.DematerializeTiles && IsQuiet(sim, world, guard, lairs.QuietTicks))
            {
                RememberLosses(sim, world, point, guard);
                Remove(sim, guard);
                sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The guard of the {kind} at {x},{y} leaves the map ({count} fighters)",
                    LogField.Of("kind", LairSites.KindOf(sim, point).Id), LogField.Of("x", poi.X), LogField.Of("y", poi.Y), LogField.Of("count", guard.Count));
            }
        }
    }

    // The hero and the soldiers the player leads or sends (an order of the player: a post, a march, following the hero) who
    // stand and can fight: where they are. A soldier on its patrol or at drill wakes no guard (it would pick fights the player
    // never chose).
    private static List<(int X, int Y)> PlayerFighters(Simulation sim, GameWorld world)
    {
        var found = new List<(int X, int Y)>();
        EntityId hero = world.HeroEntity;
        if (hero != EntityId.None && CombatRules.IsAlive(sim, hero) && sim.Positions.TryGet(hero, out Position h)
            && world.Heroes.Get(hero).Activity is not (Heroes.HeroActivity.Travelling or Heroes.HeroActivity.Sheltered))
        {
            found.Add((h.TileX, h.TileY));
        }

        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(residents[i].Profession)) && residents[i].State is not (ResidentState.Sheltered
                or ResidentState.Travelling or ResidentState.Leaving) && world.CombatOrders.TryGet(owners[i], out CombatOrder order)
                && (order.ByPlayer || order.Kind == CombatOrderKind.Follow) && CombatRules.IsAlive(sim, owners[i]) && sim.Positions.TryGet(owners[i], out Position p))
            {
                found.Add((p.TileX, p.TileY));
            }
        }

        return found;
    }

    // The living fighters of every place on the map, by point, in entity order.
    private static Dictionary<int, List<EntityId>> OccupantsByPoint(Simulation sim, GameWorld world)
    {
        var map = new Dictionary<int, List<EntityId>>();
        byte faction = LairSites.FactionOf(sim);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Hp > 0 && values[i].Faction == faction && LairSites.IsOccupant(sim, owners[i], out int point))
            {
                if (!map.TryGetValue(point, out List<EntityId>? list))
                {
                    map[point] = list = [];
                }

                list.Add(owners[i]);
            }
        }

        return map;
    }

    // True when none of `fighters` took damage within `quietTicks`.
    private static bool IsQuiet(Simulation sim, GameWorld world, List<EntityId> fighters, int quietTicks)
    {
        foreach (EntityId fighter in fighters)
        {
            long last = world.Combatants.Get(fighter).LastDamageTick;
            if (last != Combatant.NeverDamaged && sim.Tick - last < quietTicks)
            {
                return false;
            }
        }

        return true;
    }

    // Wave 5a (AP5): a guard that leaves the map with fewer points than today's full guard keeps the loss for
    // PlaceRecoverDays: it comes back as weak as it left (the hero may weaken it and come back).
    private static void RememberLosses(Simulation sim, GameWorld world, int point, List<EntityId> guard)
    {
        LairGuardDef def = LairSites.Balance(sim).GuardOf(LairSites.KindOf(sim, point).Guard)!;
        int full = LairSites.GuardPointsOn(sim, def, sim.Now.Day);
        int left = LairSites.PointsOf(sim.Content, guard.Select(g => world.Combatants.Get(g).Unit));
        int lost = Math.Max(0, full - left);
        List<Heroes.PlaceWound> wounds = world.Chief.WoundList;
        wounds.RemoveAll(w => w.Point == point);
        if (lost > 0 && sim.Content.Chief.PlaceRecoverDays > 0)
        {
            var wound = new Heroes.PlaceWound(point, lost, sim.Tick + ((long)sim.Content.Chief.PlaceRecoverDays * sim.Calendar.TicksPerDay));
            int at = wounds.FindIndex(w => w.Point > point);
            wounds.Insert(at < 0 ? wounds.Count : at, wound);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The guard of the place at {point} leaves {lost} points short", LogField.Of("point", point),
                LogField.Of("lost", lost));
        }
    }

    // Removes fighters from the map at once (no death: the caller is not iterating the stores).
    private static void Remove(Simulation sim, List<EntityId> fighters)
    {
        foreach (EntityId fighter in fighters)
        {
            sim.Entities.Destroy(fighter);
        }
    }

    // Today's guard of `point` on its post tiles; a lair with no post tile left is taken at once.
    private static void SpawnGuard(Simulation sim, GameWorld world, int point)
    {
        List<int> posts = LairSites.PostTiles(sim, world, point);
        PointOfInterest poi = world.Pois.Get(point);
        if (posts.Count == 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The {kind} at {x},{y} has no tile for a guard: the player takes it",
                LogField.Of("kind", LairSites.KindOf(sim, point).Id), LogField.Of("x", poi.X), LogField.Of("y", poi.Y));
            Take(sim, world, point);
            return;
        }

        List<DefId> units = LairSites.GuardToday(sim, point);
        byte faction = LairSites.FactionOf(sim);
        int count = 0;
        for (int i = 0; i < units.Count; i++)
        {
            int post = posts[i % posts.Count];
            if (Place(sim, units[i], faction, post, post))
            {
                count++;
            }
        }

        world.AddLairEvent(sim.Tick, LairEventKind.GuardSeen, point, poi.X, poi.Y, LairSites.KindOf(sim, point).Id, count, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The guard of the {kind} at {x},{y} comes onto the map: {count} fighters",
            LogField.Of("kind", LairSites.KindOf(sim, point).Id), LogField.Of("x", poi.X), LogField.Of("y", poi.Y), LogField.Of("count", count));
    }

    // One fighter on `tile` holding post `post` (melee defending it, a shooter holding it).
    private static bool Place(Simulation sim, DefId unit, byte faction, int tile, int post)
    {
        EntityId fighter = CombatRules.Spawn(sim, unit, faction, tile);
        if (fighter == EntityId.None)
        {
            return false;
        }

        bool ranged = sim.Content.Get<UnitDef>(unit).IsRanged;
        CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, post, EntityId.None, ranged ? CombatStance.Hold : CombatStance.Defend, sim.Tick));
        return true;
    }

    // The place becomes the player's (see the class remarks).
    private static void Take(Simulation sim, GameWorld world, int point)
    {
        LairBalanceDef lairs = LairSites.Balance(sim);
        LairKindDef kind = LairSites.KindOf(sim, point);
        PointOfInterest poi = world.Pois.Get(point);
        string? captive = LairSites.CaptiveOf(sim, point);
        world.Pois.MarkOpened(point);
        world.Tiles.TouchTile(poi.X, poi.Y);

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Loot];
        var lines = new List<(string Item, int Count)>();
        int gold = kind.Cache.GoldMin + rng.NextInt(kind.Cache.GoldMax - kind.Cache.GoldMin + 1);
        if (gold > 0)
        {
            lines.Add((FoodSupply.TaxItem, gold));
        }

        foreach (LootItemDef entry in kind.Cache.Items)
        {
            lines.Add((entry.Item, entry.Min + rng.NextInt(entry.Max - entry.Min + 1)));
        }

        EntityId hero = world.HeroEntity;
        bool heroNear = hero != EntityId.None && sim.Positions.TryGet(hero, out Position h)
            && Math.Max(Math.Abs(h.TileX - poi.X), Math.Abs(h.TileY - poi.Y)) <= lairs.DematerializeTiles;
        world.AddLairEvent(sim.Tick, LairEventKind.Taken, point, poi.X, poi.Y, kind.Id, kind.IncomeGold, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The player takes the {kind} at {x},{y}: {income} gold a day",
            LogField.Of("kind", kind.Id), LogField.Of("x", poi.X), LogField.Of("y", poi.Y), LogField.Of("income", kind.IncomeGold));
        // Wave 5a (AP5, К-3): the place is the player's: its wound is over; a richer cache for the treasure seeker; its gear and
        // blueprint go to the chief; the deed brings fame.
        world.Chief.WoundList.RemoveAll(w => w.Point == point);
        int at = lines.FindIndex(l => l.Item == FoodSupply.TaxItem);
        if (at >= 0)
        {
            lines[at] = (FoodSupply.TaxItem, (int)Math.Min(int.MaxValue, Heroes.ChiefRules.Scale(sim, TalentEffects.PlaceCachePermille, lines[at].Count, up: false)));
        }

        LootRules.Grant(sim, world, heroNear ? hero : EntityId.None, lines, CacheKind, poi.X, poi.Y);
        if (kind.Cache.Gear is { } gear)
        {
            Heroes.GearRules.TryGive(sim, gear, kind.Id);
        }

        if (kind.Cache.Blueprint is { } blueprint)
        {
            Heroes.GearRules.LearnBlueprint(sim, blueprint, kind.Id);
        }

        Heroes.ChiefRules.OnDeed(sim, Heroes.ChiefDeeds.Place);
        OrderRules.OnLairTaken(sim, world, point); // wave 6: a neighbour's order to clear this lair is done
        if (captive is not null)
        {
            FreeCaptive(sim, world, point, poi, captive);
        }
    }

    // The captive joins when a house has room (and the limit allows); else (wave 5a, AP6) it waits at its place for
    // CaptiveWaitDays, and only then goes to the people (see the class remarks).
    private static void FreeCaptive(Simulation sim, GameWorld world, int point, PointOfInterest poi, string profession)
    {
        if (TryJoin(sim, world, point, poi, profession))
        {
            return;
        }

        int days = sim.Content.Chief.CaptiveWaitDays;
        if (days > 0 && sim.Content.TryGetId(profession, out DefId id))
        {
            world.Chief.CaptiveList.Add(new Heroes.WaitingCaptive(point, id, sim.Tick + ((long)days * sim.Calendar.TicksPerDay)));
            world.AddChiefEvent(sim.Tick, Heroes.ChiefEventKind.CaptiveWaiting, profession, string.Empty, days);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The captive {profession} of the place at {x},{y} waits for a house ({days} days)",
                LogField.Of("profession", profession), LogField.Of("x", poi.X), LogField.Of("y", poi.Y), LogField.Of("days", days));
            return;
        }

        GoToPeople(sim, world, point, poi, profession);
    }

    /// <summary>
    /// The waiting captives (wave 5a, AP6), every game hour in freeing order: one joins once a house has room and the limit allows,
    /// one whose time is up goes to the people (called by the <c>chief</c> system).
    /// </summary>
    internal static void UpdateWaitingCaptives(Simulation sim, GameWorld world)
    {
        List<Heroes.WaitingCaptive> waiting = world.Chief.CaptiveList;
        for (int i = 0; i < waiting.Count;)
        {
            Heroes.WaitingCaptive captive = waiting[i];
            PointOfInterest poi = world.Pois.Get(captive.Point);
            string profession = sim.Content.Get(captive.Profession).Id;
            if (TryJoin(sim, world, captive.Point, poi, profession))
            {
                waiting.RemoveAt(i);
            }
            else if (sim.Tick >= captive.UntilTick)
            {
                waiting.RemoveAt(i);
                GoToPeople(sim, world, captive.Point, poi, profession);
            }
            else
            {
                i++;
            }
        }
    }

    // The captive joins at its place when a house has room and the population limit allows.
    private static bool TryJoin(Simulation sim, GameWorld world, int point, PointOfInterest poi, string profession)
    {
        bool room = Construction.FindCenter(sim) != EntityId.None && Construction.SettlementPopulation(sim) < Construction.PopulationLimit(sim)
            && Housing.TotalFreePlaces(sim) - Housing.CountHomeless(world) > 0;
        if (!room || !sim.Content.TryGetId(profession, out DefId id))
        {
            return false;
        }

        int tile = world.Pathfinder.Grid.Index(poi.X, poi.Y);
        EntityId resident = ResidentRules.SpawnHired(sim, id, tile);
        world.AddLairEvent(sim.Tick, LairEventKind.CaptiveFreed, point, poi.X, poi.Y, profession, 1, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The captive {profession} of the place at {x},{y} joins the settlement as {resident}",
            LogField.Of("profession", profession), LogField.Of("x", poi.X), LogField.Of("y", poi.Y), LogField.Of("resident", resident.ToString()));
        return true;
    }

    // The captive goes to the people: their relation with the player grows.
    private static void GoToPeople(Simulation sim, GameWorld world, int point, PointOfInterest poi, string profession)
    {
        LairBalanceDef lairs = LairSites.Balance(sim);
        if (sim.Content.Trade.Races.Count > 0 && FactionIds.TryOfRace(sim.Content, sim.Content.Trade.Races[0], out byte people)
            && sim.Content.TryGetId(lairs.CaptiveReason, out DefId reason))
        {
            RelationRules.Add(sim, FactionIds.Player, people, reason, point);
        }

        world.AddLairEvent(sim.Tick, LairEventKind.CaptiveLeft, point, poi.X, poi.Y, profession, 0, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The captive {profession} of the place at {x},{y} finds no house and goes to the people",
            LogField.Of("profession", profession), LogField.Of("x", poi.X), LogField.Of("y", poi.Y));
    }

    // The band on a held place was beaten: the place stays the player's (wave 5a: and the chief's fame grows).
    private static void Defended(Simulation sim, GameWorld world, int point)
    {
        Heroes.ChiefRules.OnDeed(sim, Heroes.ChiefDeeds.PlaceDefended);
        PointOfInterest poi = world.Pois.Get(point);
        string kind = LairSites.KindOf(sim, point).Id;
        world.AddLairEvent(sim.Tick, LairEventKind.Defended, point, poi.X, poi.Y, kind, 0, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The band at the {kind} at {x},{y} is beaten", LogField.Of("kind", kind),
            LogField.Of("x", poi.X), LogField.Of("y", poi.Y));
    }

    // The hourly part of the attacks (see the class remarks).
    private static void Attacks(Simulation sim, GameWorld world, int ticksPerHour)
    {
        LairAttackDef attacks = LairSites.Balance(sim).Attacks;
        Dictionary<int, List<EntityId>>? occupants = null;
        foreach (int point in LairSites.All(sim))
        {
            if (!world.Pois.IsOpened(point))
            {
                continue;
            }

            occupants ??= OccupantsByPoint(sim, world);
            List<EntityId> band = occupants.GetValueOrDefault(point) ?? [];
            if (band.Count > 0)
            {
                long since = band.Min(f => world.CombatOrders.Get(f).IssuedTick);
                if (sim.Tick >= since + ((long)attacks.HoldHours * ticksPerHour) && IsQuiet(sim, world, band, LairSites.Balance(sim).QuietTicks))
                {
                    Plunder(sim, world, point, band);
                }

                continue;
            }

            long attack = LairSites.AttackTickOfWeek(sim, point, sim.Now.Week);
            if (attack < 0)
            {
                continue;
            }

            if (attacks.WarnHours > 0 && sim.Tick == attack - ((long)attacks.WarnHours * ticksPerHour) && TryPlanBand(sim, world, point, out _, out List<DefId> units))
            {
                PointOfInterest poi = world.Pois.Get(point);
                world.AddLairEvent(sim.Tick, LairEventKind.AttackWarned, point, poi.X, poi.Y, LairSites.KindOf(sim, point).Id, units.Count, attack);
            }
            else if (sim.Tick == attack)
            {
                SpawnBand(sim, world, point);
            }
        }
    }

    // The camp that sends a band against `point` and the band: the nearest camp of the faction on the strategic layer with a
    // garrison to send, the share of its raid points (see the class remarks). False when there is none or the raids are off.
    private static bool TryPlanBand(Simulation sim, GameWorld world, int point, out SettlementRecord source, out List<DefId> units)
    {
        units = [];
        LairBalanceDef lairs = LairSites.Balance(sim);
        PointOfInterest poi = world.Pois.Get(point);
        byte faction = LairSites.FactionOf(sim);
        ContentCatalog content = sim.Content;
        if (!StrategicSettlements.TryGetNearest(world, faction, poi.X, poi.Y, out source,
            s => s.State == SettlementState.Strategic && s.Garrison >= RaidDecision.MinSourceGarrison(content, s)))
        {
            return false;
        }

        RaceDef race = FactionIds.RaceOf(content, faction);
        int adapt = world.Factions.States.FirstOrDefault(s => s.Faction == faction) is { Faction: > 0 } state ? state.AdaptPermille : FactionState.NoAdaptation;
        int raid = RaidDecision.RaidPoints(content, race, source, Construction.SettlementPopulation(sim), sim.Difficulty, adapt, retaliation: false);
        if (raid <= 0)
        {
            return false;
        }

        int points = Math.Max(lairs.Attacks.MinPoints, (int)((long)raid * lairs.Attacks.CampPointsPermille / Permille));
        units = SettlementMaterializer.ComposeGarrison(content, race, source.Level, Math.Min(points, source.Garrison)).Units;
        return units.Count > 0;
    }

    // The band sets out from its camp's garrison and appears on the side of the camp (see the class remarks).
    private static bool SpawnBand(Simulation sim, GameWorld world, int point)
    {
        if (!TryPlanBand(sim, world, point, out SettlementRecord source, out List<DefId> units))
        {
            return false;
        }

        PointOfInterest poi = world.Pois.Get(point);
        List<int> posts = LairSites.PostTiles(sim, world, point);
        int entry = EntryTile(sim, world, poi, source, LairSites.Balance(sim).Attacks.SpawnTiles);
        if (posts.Count == 0 || entry < 0)
        {
            return false;
        }

        byte faction = LairSites.FactionOf(sim);
        int spent = 0;
        int count = 0;
        for (int i = 0; i < units.Count; i++)
        {
            if (Place(sim, units[i], faction, entry, posts[i % posts.Count]))
            {
                spent += sim.Content.Get<UnitDef>(units[i]).Power;
                count++;
            }
        }

        ChangeGarrison(world, source.Id, -spent);
        string kind = LairSites.KindOf(sim, point).Id;
        world.AddLairEvent(sim.Tick, LairEventKind.Attacked, point, poi.X, poi.Y, kind, count, sim.Tick);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "A band of {count} from settlement {source} comes for the {kind} at {x},{y}",
            LogField.Of("count", count), LogField.Of("source", source.Id), LogField.Of("kind", kind), LogField.Of("x", poi.X), LogField.Of("y", poi.Y));
        return count > 0;
    }

    // The band held the place: it goes home with its points and the plunder (see the class remarks).
    private static void Plunder(Simulation sim, GameWorld world, int point, List<EntityId> band)
    {
        LairBalanceDef lairs = LairSites.Balance(sim);
        PointOfInterest poi = world.Pois.Get(point);
        LairKindDef kind = LairSites.KindOf(sim, point);
        int points = band.Sum(f => sim.Content.Get<UnitDef>(world.Combatants.Get(f).Unit).Power);
        if (StrategicSettlements.TryGetNearest(world, LairSites.FactionOf(sim), poi.X, poi.Y, out SettlementRecord home, s => s.State != SettlementState.Destroyed))
        {
            ChangeGarrison(world, home.Id, points);
        }

        Remove(sim, band);
        int gold = (int)Math.Min(world.Treasury, (long)kind.IncomeGold * lairs.Attacks.PlunderDaysOfIncome);
        if (gold > 0)
        {
            Treasury.Steal(sim, gold);
            if (Treasury.TryGetGold(sim.Content, out DefId item))
            {
                world.Ledger.Add(LedgerFlow.Lost, item, gold);
            }
        }

        world.AddLairEvent(sim.Tick, LairEventKind.Plundered, point, poi.X, poi.Y, kind.Id, gold, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The band at the {kind} at {x},{y} goes home with {gold} gold",
            LogField.Of("kind", kind.Id), LogField.Of("x", poi.X), LogField.Of("y", poi.Y), LogField.Of("gold", gold));
    }

    // Garrison points of settlement `id` change by `delta` (never below 0).
    private static void ChangeGarrison(GameWorld world, int id, int delta)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            if (settlements[i].Id == id)
            {
                settlements[i] = settlements[i] with { Garrison = Math.Max(0, settlements[i].Garrison + delta) };
                return;
            }
        }
    }

    // A passable tile `distance` tiles from the place towards the camp (the nearest one ring by ring, row by row, that the AI
    // can walk from to the place), or −1.
    private static int EntryTile(Simulation sim, GameWorld world, PointOfInterest poi, SettlementRecord source, int distance)
    {
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        ConnectivityMap connectivity = world.PathfinderFor(PathSide.Ai).Connectivity;
        long dx = source.X - poi.X;
        long dy = source.Y - poi.Y;
        long length = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
        int cx = (int)Math.Clamp(poi.X + (dx * distance / length), 0, world.Size - 1);
        int cy = (int)Math.Clamp(poi.Y + (dy * distance / length), 0, world.Size - 1);
        int home = grid.Contains(poi.X, poi.Y) ? connectivity.GetComponent(grid.Index(poi.X, poi.Y)) : ConnectivityMap.NoComponent;
        for (int r = 0; r <= EntryRings; r++)
        {
            for (int y = cy - r; y <= cy + r; y++)
            {
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) != r || !grid.Contains(x, y) || !grid.IsPassable(x, y))
                    {
                        continue;
                    }

                    int tile = grid.Index(x, y);
                    if (home == ConnectivityMap.NoComponent || connectivity.GetComponent(tile) == home)
                    {
                        return tile;
                    }
                }
            }
        }

        return -1;
    }
}
