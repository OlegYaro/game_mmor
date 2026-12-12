using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// A place the smoke of the camps is watched from (step 3b, wave 3б.15, A2-39): a finished tower of the player, or the chief on the map.
/// </summary>
/// <param name="X">Column of the place (a tower's middle tile).</param>
/// <param name="Y">Row of the place.</param>
/// <param name="Chief">True for the chief, false for a tower.</param>
public readonly record struct WatchPoint(int X, int Y, bool Chief);

/// <summary>
/// The smoke of a camp or a stand seen over the fog (step 3b, wave 3б.15, A2-39; <see cref="SearchRules.SmokeSources"/>): read only, for the view.
/// </summary>
/// <param name="Settlement">The camp or the stand.</param>
/// <param name="X">Column of its center, where the smoke rises.</param>
/// <param name="Y">Row of its center.</param>
/// <param name="Gathering">True while it gathers a raid (more fires, seen farther).</param>
/// <param name="Watch">The nearest place it is seen from.</param>
public readonly record struct SmokeSource(int Settlement, int X, int Y, bool Gathering, WatchPoint Watch);

/// <summary>
/// Step 3b, wave 3б.15 (A2-39, «Дым и вороны»; <see cref="SmokeDef"/>): the eye tells where to look. A camp or a stand of the evil races whose center
/// lies within <see cref="SmokeDef.RangeTiles"/> of a finished tower of the player or of the chief (<see cref="SmokeDef.GatherRangeTiles"/> while it
/// gathers a raid) shows its smoke over the fog, and once a game hour (<see cref="Tick"/>) every place that sees the smoke of the camp of an open
/// investigation gives it a bearing (<see cref="ClueKind.Bearing"/>): a sector from that place towards the smoke, of half
/// <see cref="SmokeDef.BearingCosPermille"/>. A bearing is the backup way of the search.
/// </summary>
/// <remarks>
/// <para>No clue lies: the bearing points at the smoke itself, so the camp is always in it. The first bearing of an investigation is kept even when it
/// crosses nothing out (the board shows the smoke); a later one only when it crosses something out, and never twice from the same tile.</para>
/// <para>Two bearings from different places that are not on one line cross where the smoke rises: the second leaves at most
/// <see cref="SearchDef.AreaMax"/> places — the camp's and the nearest to it — so the investigation knows the area (level 2).</para>
/// <para>Integers only, no roll: the watch points come in the order of the buildings, the chief last.</para>
/// </remarks>
public static partial class SearchRules
{
    /// <summary>
    /// The places the smoke is watched from now: the player's towers that are finished (being built or moved: not yet), in the order of the
    /// buildings, then the chief when he is on the map (not sheltered, not travelling). Empty without a world.
    /// </summary>
    public static IReadOnlyList<WatchPoint> WatchPointsOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var points = new List<WatchPoint>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != Building.PlayerSettlement || b.State is not (BuildingState.Active or BuildingState.Upgrading)
                || Construction.LevelOf(sim.Content, b).Defense?.Kind != "tower")
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            points.Add(new WatchPoint(b.X + (width / 2), b.Y + (height / 2), Chief: false));
        }

        EntityId hero = world.HeroEntity;
        if (hero != EntityId.None && sim.Positions.TryGet(hero, out Position at) && world.Heroes.TryGet(hero, out Hero h)
            && h.Activity is not (HeroActivity.Sheltered or HeroActivity.Travelling) && world.Map.Terrain.Contains(at.TileX, at.TileY))
        {
            points.Add(new WatchPoint(at.TileX, at.TileY, Chief: true));
        }

        return points;
    }

    /// <summary>
    /// The camps and stands whose smoke is seen over the fog now (see the class remarks), each with the nearest place it is seen from (the first
    /// of equals): read only, the view draws them. Empty without the smoke's data, a world or a place to watch from.
    /// </summary>
    public static IReadOnlyList<SmokeSource> SmokeSources(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Campaign.Scouting?.Search?.Smoke is not { } smoke)
        {
            return [];
        }

        IReadOnlyList<WatchPoint> watchers = WatchPointsOf(sim);
        var sources = new List<SmokeSource>();
        if (watchers.Count == 0)
        {
            return sources;
        }

        foreach (SettlementRecord s in StrategicSettlements.All(world))
        {
            if (s.State == SettlementState.Destroyed || !FactionIds.IsEvil(sim.Content, s.Faction))
            {
                continue;
            }

            bool gathering = IsGathering(world, s.Id);
            long range = gathering ? smoke.GatherRangeTiles : smoke.RangeTiles;
            WatchPoint? nearest = null;
            long best = long.MaxValue;
            foreach (WatchPoint w in watchers)
            {
                long d = DistanceSquared(w.X, w.Y, s.X, s.Y);
                if (d <= range * range && d < best)
                {
                    (nearest, best) = (w, d);
                }
            }

            if (nearest is { } seen)
            {
                sources.Add(new SmokeSource(s.Id, s.X, s.Y, gathering, seen));
            }
        }

        return sources;
    }

    /// <summary>True while camp <paramref name="settlement"/> gathers a raid (a party of it, not the player's, in <see cref="PartyState.Gathering"/>).</summary>
    public static bool IsGathering(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Source == settlement && party.Kind != PartyKind.Player && party.State == PartyState.Gathering)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The bearings of this hour (see the class remarks): every open investigation whose camp's smoke one of <paramref name="watchers"/> sees gets
    /// a bearing from each of them that adds something. Called once a game hour from <see cref="Tick"/>; tests call it with their own places.
    /// </summary>
    internal static void Bearings(Simulation sim, GameWorld world, SmokeDef smoke, IReadOnlyList<WatchPoint> watchers)
    {
        if (watchers.Count == 0)
        {
            return;
        }

        foreach (Investigation investigation in world.Investigations.All.ToArray())
        {
            if (!investigation.IsOpen || !StrategicSettlements.TryGet(world, investigation.Source, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
            {
                continue;
            }

            long range = IsGathering(world, camp.Id) ? smoke.GatherRangeTiles : smoke.RangeTiles;
            foreach (WatchPoint w in watchers)
            {
                long d = DistanceSquared(w.X, w.Y, camp.X, camp.Y);
                if (d > 0 && d <= range * range)
                {
                    AddBearing(sim, world, investigation.Id, camp, w, smoke.BearingCosPermille);
                }
            }
        }
    }

    // A bearing from `w` on the smoke of `camp` joins investigation `id` when it adds something (see the class remarks).
    private static void AddBearing(Simulation sim, GameWorld world, int id, SettlementRecord camp, WatchPoint w, int cosPermille)
    {
        if (!world.Investigations.TryGet(id, out Investigation investigation))
        {
            return;
        }

        int origin = (w.Y * world.Size) + w.X;
        if (investigation.Clues.Any(c => c.Kind == ClueKind.Bearing && c.Origin == origin))
        {
            return;
        }

        long dx = camp.X - w.X;
        long dy = camp.Y - w.Y;
        var clue = new Clue(ClueKind.Bearing, w.Chief ? ClueFrom.Chief : ClueFrom.Watchman, sim.Tick, (int)dx, (int)dy, HoldingCos(dx, dy, dx, dy, cosPermille), 0, origin);
        ulong own = SourceBit(world, investigation);
        ulong excluded = 0;
        for (int i = 0; i < investigation.Candidates.Count; i++)
        {
            if (investigation.IsAlive(i) && !Holds(world, clue, investigation.Candidates[i], 0, 0))
            {
                excluded |= 1UL << i;
            }
        }

        excluded &= ~own;
        bool crossing = investigation.Clues.Any(c => c.Kind == ClueKind.Bearing && c.Origin != origin && ((long)c.A * dy) - ((long)c.B * dx) != 0);
        if (crossing)
        {
            excluded |= BeyondTheCross(world, investigation, camp, investigation.Alive & ~excluded, own, sim.Content.Campaign.Scouting!.Search!.AreaMax);
        }

        bool first = !investigation.Clues.Any(c => c.Kind == ClueKind.Bearing);
        AddClue(sim, world, id, clue with { Excluded = excluded }, keepEmpty: first);
    }

    // Two bearings cross where the smoke rises: of the places `left`, all but the camp's own and the nearest to the camp (by the keys' order among
    // equals) up to `areaMax` in all.
    private static ulong BeyondTheCross(GameWorld world, Investigation investigation, SettlementRecord camp, ulong left, ulong own, int areaMax)
    {
        var others = new List<(long Distance, int Key, int Index)>();
        for (int i = 0; i < investigation.Candidates.Count; i++)
        {
            ulong bit = 1UL << i;
            if ((left & bit) != 0 && bit != own)
            {
                int key = investigation.Candidates[i];
                others.Add((TryTileOf(world, key, out (int X, int Y) at) ? DistanceSquared(at.X, at.Y, camp.X, camp.Y) : long.MaxValue, key, i));
            }
        }

        others.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : CompareKeys(a.Key, b.Key));
        int keep = Math.Max(0, areaMax - ((left & own) != 0 ? 1 : 0));
        ulong beyond = 0;
        for (int k = keep; k < others.Count; k++)
        {
            beyond |= 1UL << others[k].Index;
        }

        return beyond;
    }

    private static long DistanceSquared(int ax, int ay, int bx, int by) => (((long)ax - bx) * (ax - bx)) + (((long)ay - by) * (ay - by));
}
