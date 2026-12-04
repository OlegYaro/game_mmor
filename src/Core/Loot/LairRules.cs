using System.Runtime.CompilerServices;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;

namespace Core.Loot;

/// <summary>
/// The places of power (wave 4, Q9, MOT-016, CON-005; <see cref="LairSites"/> for what they are): the <c>lairs</c> system brings a
/// lair's guard onto the map and takes it off again and hands a place to the player when its guard falls. Step 2, wave 2.4a
/// (CUT-25): a place is a one-time find — beat its guard, get its cache once; it pays no income, holds no captive and the orcs
/// do not come back for it.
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
/// is the player's in the same tick (this system runs after the fight): its point is opened (the only saved trace) and the cache
/// is rolled from the <c>loot</c> stream and handed out like a chest's (the hero's backpack when it stands within the
/// dematerialize range, else the storages; gold into the treasury). A lair whose post tiles are all blocked has no guard to
/// stand: the first fighter of the player near it takes it.</para>
/// <para>Nothing of this is saved besides the opened points and the fighters (their posts tell which place they stand for);
/// the list of places emptied in a tick lives only within that tick.</para>
/// </remarks>
internal static class LairRules
{
    /// <summary>Log category of the places of power.</summary>
    public const string LogCategory = "lairs";

    /// <summary>The name of a lair's cache in the loot log and events.</summary>
    public const string CacheKind = "lair";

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
                if (!world.Pois.IsOpened(point))
                {
                    Take(sim, world, point);
                }
            }
        }

        if (sim.Tick % Math.Max(1, sim.Content.Combat.ThinkIntervalTicks) == 0)
        {
            Guards(sim, world);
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
            if (Place(sim, units[i], faction, post))
            {
                count++;
            }
        }

        world.AddLairEvent(sim.Tick, LairEventKind.GuardSeen, point, poi.X, poi.Y, LairSites.KindOf(sim, point).Id, count);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The guard of the {kind} at {x},{y} comes onto the map: {count} fighters",
            LogField.Of("kind", LairSites.KindOf(sim, point).Id), LogField.Of("x", poi.X), LogField.Of("y", poi.Y), LogField.Of("count", count));
    }

    // One fighter on its post tile `post`, holding it (melee defending it, a shooter holding it).
    private static bool Place(Simulation sim, DefId unit, byte faction, int post)
    {
        EntityId fighter = CombatRules.Spawn(sim, unit, faction, post);
        if (fighter == EntityId.None)
        {
            return false;
        }

        bool ranged = sim.Content.Get<UnitDef>(unit).IsRanged;
        CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, post, EntityId.None, ranged ? CombatStance.Hold : CombatStance.Defend, sim.Tick));
        return true;
    }

    // The place becomes the player's and pays its cache once (see the class remarks).
    private static void Take(Simulation sim, GameWorld world, int point)
    {
        LairBalanceDef lairs = LairSites.Balance(sim);
        LairKindDef kind = LairSites.KindOf(sim, point);
        PointOfInterest poi = world.Pois.Get(point);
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
        world.AddLairEvent(sim.Tick, LairEventKind.Taken, point, poi.X, poi.Y, kind.Id, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The player takes the {kind} at {x},{y} and finds its cache",
            LogField.Of("kind", kind.Id), LogField.Of("x", poi.X), LogField.Of("y", poi.Y));
        // Wave 5a (AP5, К-3): the place is the player's: its wound is over; a richer cache for the treasure seeker; its gear goes
        // to the chief; the deed brings fame.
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

        Heroes.ChiefRules.OnDeed(sim, Heroes.ChiefDeeds.Place);
    }
}
