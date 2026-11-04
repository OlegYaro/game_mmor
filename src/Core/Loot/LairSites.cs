using System.Runtime.CompilerServices;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;

namespace Core.Loot;

/// <summary>How the guard of a place compares to the player's force near the hero (wave 4, the estimate in words).</summary>
public enum LairEstimate : byte
{
    /// <summary>Within the force's reach.</summary>
    Easy = 0,

    /// <summary>An even fight.</summary>
    Even = 1,

    /// <summary>Dangerous: the force may lose.</summary>
    Hard = 2,

    /// <summary>Out of reach for the force near the hero.</summary>
    Deadly = 3,
}

/// <summary>
/// What a place of power is and holds now (wave 4; <see cref="LairSites.Describe"/>): read-only, for the game and the bots.
/// </summary>
/// <param name="Point">Index of the point of interest.</param>
/// <param name="X">Column.</param>
/// <param name="Y">Row.</param>
/// <param name="Kind">The kind of place.</param>
/// <param name="Guard">The kind of its guard.</param>
/// <param name="GuardPoints">Points of the guard on today's date (it grows every week).</param>
/// <param name="GuardUnits">The fighters of the guard by unit id and count, in the order they are picked.</param>
/// <param name="OnMap">Living fighters of the guard (or of an attacking band) on the map now.</param>
/// <param name="Taken">True when the player holds the place.</param>
/// <param name="Occupied">True when a band of the orcs stands at a place the player holds (it pays nothing then).</param>
/// <param name="Captive">The profession id of the captive held there, or null; a taken place holds none.</param>
/// <param name="Estimate">The guard against the player's force near the hero.</param>
/// <param name="NextAttackTick">Tick of the attack of this week on a held place, or −1.</param>
public sealed record LairInfo(
    int Point,
    int X,
    int Y,
    LairKindDef Kind,
    LairGuardDef Guard,
    int GuardPoints,
    IReadOnlyList<(string Unit, int Count)> GuardUnits,
    int OnMap,
    bool Taken,
    bool Occupied,
    string? Captive,
    LairEstimate Estimate,
    long NextAttackTick);

/// <summary>
/// The places of power (wave 4, Q9, MOT-016, CON-005; <see cref="LairBalanceDef"/>): every lair of the map. Read-only rules,
/// derived from the generated map, the seed, the calendar, the opened flags of the points and the fighters on the map; the
/// changes are <see cref="LairRules"/>.
/// </summary>
/// <remarks>
/// <para><b>Kind.</b> What a lair is follows from the generated map around it (not from the tiles' changes, so it never
/// changes): the first kind of <see cref="LairBalanceDef.Kinds"/> whose resource lies within its radius often enough (a vein
/// counts by its centre); the last kind takes every other lair.</para>
/// <para><b>Guard.</b> Its points are <see cref="LairGuardDef.BasePoints"/> plus <see cref="LairGuardDef.PointsPerWeek"/> for
/// every week of the calendar, at most <see cref="LairGuardDef.MaxPoints"/>; its fighters are picked by weight round by round
/// (no roll) while their power fits. A fighter of the place's faction belongs to the place when it holds a post
/// (<see cref="CombatOrderKind.Hold"/>, not the player's) within <see cref="LairBalanceDef.GuardRings"/> of the lair, is no
/// member of a party and no resident: on a place not taken it is the guard, on a place the player holds an attacking band.</para>
/// <para><b>Captive and attacks.</b> Whether a place holds a captive, which profession, whether the orcs come for a held place in
/// a week and on which day are hashes of the seed, the point and the week (<see cref="SplitMix64.Mix"/>): nothing to save.</para>
/// </remarks>
public static class LairSites
{
    private const int Permille = 1000;
    private const ulong CaptiveSalt = 0x4C41495243415054UL; // "LAIRCAPT"
    private const ulong AttackSalt = 0x4C41495241544B53UL; // "LAIRATKS"

    // The most fighters a guard or a band fields.
    private const int MaxFighters = 16;

    private static readonly ConditionalWeakTable<GameWorld, LairCache> _caches = [];

    /// <summary>True when the content defines places of power.</summary>
    public static bool IsEnabled(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Loot.Lairs is not null;
    }

    /// <summary>The point indices of every lair of the map, ascending.</summary>
    public static IReadOnlyList<int> All(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && IsEnabled(sim) ? CacheOf(sim, world).Lairs : [];
    }

    /// <summary>True when point <paramref name="point"/> is a lair of an enabled content.</summary>
    public static bool IsLair(Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && IsEnabled(sim) && point >= 0 && point < world.Pois.Count && world.Pois.Get(point).Kind == PoiKind.Lair;
    }

    /// <summary>The kind of lair <paramref name="point"/> (see the class remarks).</summary>
    public static LairKindDef KindOf(Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        LairBalanceDef lairs = Balance(sim);
        return lairs.Kinds[CacheOf(sim, sim.World!).KindIndex[point]];
    }

    /// <summary>The guard points of <paramref name="guard"/> on day <paramref name="day"/> (see the class remarks).</summary>
    public static int GuardPointsOn(Simulation sim, LairGuardDef guard, long day)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(guard);
        long weeks = Math.Max(0, day) / Math.Max(1, sim.Calendar.Balance.DaysPerWeek);
        return (int)Math.Min(guard.MaxPoints, guard.BasePoints + (weeks * guard.PointsPerWeek));
    }

    /// <summary>
    /// The fighters <paramref name="points"/> buy of <paramref name="units"/> (unit id, weight): round by round, every unit as
    /// many times as its weight, while its power fits the points left, at most 16; at least one fighter, the cheapest, when
    /// the points buy none.
    /// </summary>
    public static List<DefId> Compose(ContentCatalog content, IReadOnlyList<LairUnitDef> units, int points)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(units);
        var picked = new List<DefId>();
        var pool = new List<(DefId Unit, int Weight, int Power)>();
        foreach (LairUnitDef entry in units)
        {
            if (content.TryGetId(entry.Unit, out DefId unit) && content.Get(unit) is UnitDef { Power: > 0 } def)
            {
                pool.Add((unit, entry.Weight, def.Power));
            }
        }

        if (pool.Count == 0)
        {
            return picked;
        }

        int left = points;
        bool any = true;
        while (any && picked.Count < MaxFighters)
        {
            any = false;
            foreach ((DefId unit, int weight, int power) in pool)
            {
                for (int w = 0; w < weight && picked.Count < MaxFighters && power <= left; w++)
                {
                    picked.Add(unit);
                    left -= power;
                    any = true;
                }
            }
        }

        if (picked.Count == 0)
        {
            picked.Add(pool.OrderBy(p => p.Power).ThenBy(p => p.Unit.Value).First().Unit);
        }

        return picked;
    }

    /// <summary>The fighters of the guard of lair <paramref name="point"/> on today's date.</summary>
    public static List<DefId> GuardToday(Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        LairGuardDef guard = Balance(sim).GuardOf(KindOf(sim, point).Guard)!;
        return Compose(sim.Content, guard.Units, Math.Max(0, GuardPointsOn(sim, guard, sim.Now.Day) - WoundOf(sim, point)));
    }

    /// <summary>
    /// Guard points the place <paramref name="point"/> lost to the player and has not made up yet (wave 5a, AP5,
    /// <see cref="Heroes.ChiefState.Wounds"/>); 0 once <see cref="ChiefBalanceDef.PlaceRecoverDays"/> have passed.
    /// </summary>
    public static int WoundOf(Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        foreach (Heroes.PlaceWound wound in world.Chief.Wounds)
        {
            if (wound.Point == point && wound.UntilTick > sim.Tick)
            {
                return wound.LostPoints;
            }
        }

        return 0;
    }

    /// <summary>The profession id of the captive lair <paramref name="point"/> holds, or null (see the class remarks).</summary>
    public static string? CaptiveOf(Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        LairBalanceDef lairs = Balance(sim);
        LairKindDef kind = KindOf(sim, point);
        if (kind.CaptivePermille <= 0 || lairs.Captives.Count == 0)
        {
            return null;
        }

        ulong hash = Hash(sim.Seed, CaptiveSalt, (ulong)point, 0);
        return (int)(hash % Permille) < kind.CaptivePermille ? lairs.Captives[(int)((hash >> 20) % (ulong)lairs.Captives.Count)] : null;
    }

    /// <summary>
    /// The tick of the orcs' attack on held lair <paramref name="point"/> in week <paramref name="week"/> of the calendar, or −1
    /// when they do not come that week (before <see cref="LairAttackDef.FromDay"/>, no luck of the hash, or in the winter).
    /// Whether the place is held and a camp can send a band is the caller's to check.
    /// </summary>
    public static long AttackTickOfWeek(Simulation sim, int point, long week)
    {
        ArgumentNullException.ThrowIfNull(sim);
        LairAttackDef attacks = Balance(sim).Attacks;
        if (week < 0 || attacks.ChancePermillePerWeek <= 0)
        {
            return -1;
        }

        int daysPerWeek = Math.Max(1, sim.Calendar.Balance.DaysPerWeek);
        ulong hash = Hash(sim.Seed, AttackSalt, (ulong)point, (ulong)week);
        if ((int)(hash % Permille) >= attacks.ChancePermillePerWeek)
        {
            return -1;
        }

        long day = (week * daysPerWeek) + (long)((hash >> 20) % (ulong)daysPerWeek);
        if (day < attacks.FromDay)
        {
            return -1;
        }

        long tick = sim.Calendar.FirstTickOf(day, attacks.Hour);
        return Economy.Seasons.RaidsAllowed(sim, tick) ? tick : -1;
    }

    /// <summary>
    /// True when <paramref name="entity"/> is a fighter of a place (see the class remarks) and which: its point index.
    /// </summary>
    public static bool IsOccupant(Simulation sim, EntityId entity, out int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        point = -1;
        if (sim.World is not { } world || !IsEnabled(sim) || !world.Combatants.TryGet(entity, out Combatant c)
            || !world.CombatOrders.TryGet(entity, out CombatOrder order))
        {
            return false;
        }

        return IsOccupant(sim, world, CacheOf(sim, world), entity, c, order, out point);
    }

    /// <summary>The living fighters standing for lair <paramref name="point"/> now (its guard or an attacking band), in entity order.</summary>
    public static List<EntityId> OccupantsOf(Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var found = new List<EntityId>();
        if (sim.World is not { } world || !IsEnabled(sim))
        {
            return found;
        }

        LairCache cache = CacheOf(sim, world);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Hp > 0 && values[i].Faction == cache.Faction && world.CombatOrders.TryGet(owners[i], out CombatOrder order)
                && IsOccupant(sim, world, cache, owners[i], values[i], order, out int at) && at == point)
            {
                found.Add(owners[i]);
            }
        }

        return found;
    }

    /// <summary>
    /// The player's force near the hero in the points of <see cref="LairAssessDef"/>: the hero (when it stands) and the soldiers
    /// of the player within <see cref="LairAssessDef.ForceTiles"/> of it.
    /// </summary>
    public static int ForcePoints(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !IsEnabled(sim) || world.HeroEntity is var hero && hero == EntityId.None
            || !sim.Positions.TryGet(hero, out Position at) || !CombatRules.IsAlive(sim, hero))
        {
            return 0;
        }

        LairAssessDef assess = Balance(sim).Assess;
        int points = assess.HeroPoints;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            ProfessionDef profession = sim.Content.Get<ProfessionDef>(residents[i].Profession);
            if (!WorkPriorities.IsSoldier(profession) || !CombatRules.IsAlive(sim, owners[i]) || !sim.Positions.TryGet(owners[i], out Position p)
                || Math.Max(Math.Abs(p.TileX - at.TileX), Math.Abs(p.TileY - at.TileY)) > assess.ForceTiles)
            {
                continue;
            }

            points += sim.Content.Get<UnitDef>(world.Combatants.Get(owners[i]).Unit).IsRanged ? assess.ArcherPoints : assess.GuardPoints;
        }

        return points;
    }

    /// <summary>The estimate of a guard of <paramref name="guardPoints"/> against a force of <paramref name="forcePoints"/>.</summary>
    public static LairEstimate Estimate(LairAssessDef assess, int guardPoints, int forcePoints)
    {
        ArgumentNullException.ThrowIfNull(assess);
        long ratio = (long)guardPoints * Permille / Math.Max(1, forcePoints);
        return ratio <= assess.EasyPermille ? LairEstimate.Easy
            : ratio <= assess.EvenPermille ? LairEstimate.Even
            : ratio <= assess.HardPermille ? LairEstimate.Hard
            : LairEstimate.Deadly;
    }

    /// <summary>The points of <paramref name="units"/> (their power).</summary>
    public static int PointsOf(ContentCatalog content, IEnumerable<DefId> units)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(units);
        return units.Sum(u => content.Get<UnitDef>(u).Power);
    }

    /// <summary>What lair <paramref name="point"/> is and holds now (see <see cref="LairInfo"/>).</summary>
    public static LairInfo Describe(Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        LairBalanceDef lairs = Balance(sim);
        PointOfInterest poi = world.Pois.Get(point);
        LairKindDef kind = KindOf(sim, point);
        LairGuardDef guard = lairs.GuardOf(kind.Guard)!;
        bool taken = world.Pois.IsOpened(point);
        List<EntityId> onMap = OccupantsOf(sim, point);
        List<DefId> units = GuardToday(sim, point);
        var counts = new List<(string Unit, int Count)>();
        foreach (DefId unit in units)
        {
            string id = sim.Content.Get(unit).Id;
            int at = counts.FindIndex(c => c.Unit == id);
            if (at < 0)
            {
                counts.Add((id, 1));
            }
            else
            {
                counts[at] = (id, counts[at].Count + 1);
            }
        }

        int points = PointsOf(sim.Content, units);
        long attack = taken ? AttackTickOfWeek(sim, point, sim.Now.Week) : -1;
        return new LairInfo(point, poi.X, poi.Y, kind, guard, points, counts, onMap.Count, taken, taken && onMap.Count > 0, taken ? null : CaptiveOf(sim, point),
            Estimate(lairs.Assess, points, ForcePoints(sim)), attack);
    }

    /// <summary>The gold the places the player holds pay this morning (those without a band on them) and the wanderer's points they add.</summary>
    public static (int Gold, int ArrivalPoints) Yield(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !IsEnabled(sim))
        {
            return (0, 0);
        }

        int gold = 0;
        int points = 0;
        foreach (int point in CacheOf(sim, world).Lairs)
        {
            if (!world.Pois.IsOpened(point))
            {
                continue;
            }

            LairKindDef kind = KindOf(sim, point);
            points += kind.ArrivalPoints;
            if (OccupantsOf(sim, point).Count == 0)
            {
                gold += kind.IncomeGold;
            }
        }

        return (gold, points);
    }

    /// <summary>The wanderer's points of the places the player holds (<see cref="LairKindDef.ArrivalPoints"/>; held under attack too).</summary>
    public static int ArrivalPoints(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !IsEnabled(sim))
        {
            return 0;
        }

        int points = 0;
        foreach (int point in CacheOf(sim, world).Lairs)
        {
            points += world.Pois.IsOpened(point) ? KindOf(sim, point).ArrivalPoints : 0;
        }

        return points;
    }

    /// <summary>The ring tiles around lair <paramref name="point"/> a guard stands on, ring by ring, row by row, passable for the AI.</summary>
    internal static List<int> PostTiles(Simulation sim, GameWorld world, int point)
    {
        PointOfInterest poi = world.Pois.Get(point);
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        var tiles = new List<int>();
        for (int r = 1; r <= Balance(sim).GuardRings; r++)
        {
            for (int y = poi.Y - r; y <= poi.Y + r; y++)
            {
                for (int x = poi.X - r; x <= poi.X + r; x++)
                {
                    if (Math.Max(Math.Abs(x - poi.X), Math.Abs(y - poi.Y)) == r && grid.Contains(x, y) && grid.IsPassable(x, y))
                    {
                        tiles.Add(grid.Index(x, y));
                    }
                }
            }
        }

        return tiles;
    }

    /// <summary>The faction of the places' fighters.</summary>
    internal static byte FactionOf(Simulation sim) => CacheOf(sim, sim.World!).Faction;

    internal static LairBalanceDef Balance(Simulation sim) =>
        sim.Content.Loot.Lairs ?? throw new InvalidOperationException("The content defines no places of power (loot.json lairs).");

    // A fighter of the places' faction with a post of its own near a lair (see the class remarks).
    private static bool IsOccupant(Simulation sim, GameWorld world, LairCache cache, EntityId entity, in Combatant c, in CombatOrder order, out int point)
    {
        point = -1;
        return c.Faction == cache.Faction && order.Kind == CombatOrderKind.Hold && !order.ByPlayer && order.Tile >= 0
            && cache.PostOwner.TryGetValue(order.Tile, out point) && !world.PartyMembers.Has(entity) && !world.Residents.Has(entity)
            && !world.Heroes.Has(entity);
    }

    private static ulong Hash(ulong seed, ulong salt, ulong a, ulong b) =>
        SplitMix64.Mix(seed ^ SplitMix64.Mix(salt ^ SplitMix64.Mix((a * 0x9E3779B97F4A7C15UL) ^ (b + 0x632BE59BD9B4E019UL))));

    private static LairCache CacheOf(Simulation sim, GameWorld world) => _caches.GetValue(world, w => new LairCache(sim, w));

    // Derived per world from the generated map (never saved or hashed): the lairs, their kinds and the post tiles that
    // belong to each (a tile near two lairs to the lower point).
    private sealed class LairCache
    {
        public LairCache(Simulation sim, GameWorld world)
        {
            LairBalanceDef lairs = Balance(sim);
            Faction = FactionIds.TryOfRace(sim.Content, lairs.Faction, out byte faction) ? faction : (byte)0;
            var found = new List<int>();
            KindIndex = new int[world.Pois.Count];
            WorldMap map = world.Map;
            for (int i = 0; i < world.Pois.Count; i++)
            {
                PointOfInterest poi = world.Pois.Get(i);
                if (poi.Kind != PoiKind.Lair)
                {
                    continue;
                }

                found.Add(i);
                KindIndex[i] = KindFor(lairs, map, poi);
                for (int r = 1; r <= lairs.GuardRings; r++)
                {
                    for (int y = poi.Y - r; y <= poi.Y + r; y++)
                    {
                        for (int x = poi.X - r; x <= poi.X + r; x++)
                        {
                            if ((uint)x < (uint)map.Size && (uint)y < (uint)map.Size)
                            {
                                PostOwner.TryAdd((y * map.Size) + x, i);
                            }
                        }
                    }
                }
            }

            Lairs = found;
        }

        public byte Faction { get; }

        public IReadOnlyList<int> Lairs { get; }

        public int[] KindIndex { get; }

        public Dictionary<int, int> PostOwner { get; } = [];

        private static int KindFor(LairBalanceDef lairs, WorldMap map, PointOfInterest poi)
        {
            for (int k = 0; k < lairs.Kinds.Count; k++)
            {
                LairKindDef kind = lairs.Kinds[k];
                if (string.Equals(kind.Near, LairBalanceDef.AnyNear, StringComparison.Ordinal) || CountNear(map, poi, kind) >= Math.Max(1, kind.MinCount))
                {
                    return k;
                }
            }

            return lairs.Kinds.Count - 1;
        }

        private static int CountNear(WorldMap map, PointOfInterest poi, LairKindDef kind)
        {
            ResourceKind wanted = kind.Near switch
            {
                "tree" => ResourceKind.Tree,
                "stone" => ResourceKind.Stone,
                "ore_vein" => ResourceKind.OreVein,
                "berry_bush" => ResourceKind.BerryBush,
                _ => ResourceKind.None,
            };
            int count = 0;
            if (WorldNames.IsVein(wanted))
            {
                foreach (Vein vein in map.Veins)
                {
                    count += Math.Max(Math.Abs(vein.X - poi.X), Math.Abs(vein.Y - poi.Y)) <= kind.Radius ? 1 : 0;
                }

                return count;
            }

            for (int y = Math.Max(0, poi.Y - kind.Radius); y <= Math.Min(map.Size - 1, poi.Y + kind.Radius); y++)
            {
                for (int x = Math.Max(0, poi.X - kind.Radius); x <= Math.Min(map.Size - 1, poi.X + kind.Radius); x++)
                {
                    count += map.GetResource(x, y) == wanted ? 1 : 0;
                }
            }

            return count;
        }
    }
}
