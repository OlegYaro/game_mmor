using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// The territory of one outpost (P-58): the disc around its middle tile; while the outpost is being moved, a tile must lie in
/// the disc at the current place and in the one at the target (like the center's territory during a move).
/// </summary>
/// <param name="Entity">The outpost.</param>
/// <param name="Now">Disc around the current place.</param>
/// <param name="Target">Disc around the target place while moving; null otherwise.</param>
public readonly record struct OutpostZone(EntityId Entity, Territory Now, Territory? Target)
{
    /// <summary>True when tile (<paramref name="x"/>, <paramref name="y"/>) is in the zone.</summary>
    public bool Contains(int x, int y) => Now.Contains(x, y) && (Target is not { } target || target.Contains(x, y));
}

/// <summary>
/// Outposts (P-58, FR-BUILD-10 brought forward from v2 as a proposal): a building whose level gives
/// <see cref="BuildingLevelDef.TerritoryRadius"/>. It stands outside the center's territory, on explored land at any
/// distance from the center (24.10.2026, P-75), and not in another outpost's disc, and its own disc
/// is territory too: other buildings may stand there (<see cref="Construction.IsInTerritory"/>). Its territory is derived
/// from the buildings alone (no saved state). An outpost depends only on the center, never on another outpost, so no chain
/// of outposts can carry the territory away; it cannot be demolished, cancelled or moved while a building would be left
/// outside every territory (<see cref="BuildResult.BuildingsOutsideTerritory"/>).
/// </summary>
/// <remarks>
/// Residents: one whose workplace is an outpost or stands in an outpost's disc outside the center's territory, or who
/// stands in such a disc itself, belongs to that outpost (<see cref="HomeOf"/>): it gathers and plants in its disc, parks next
/// to it when idle, and in an alarm shelters in it when that is nearer than its home and the center; a soldier of its garrison
/// holds a post at it.
/// </remarks>
public static class Outposts
{
    /// <summary>True for an outpost type: a building (not a settlement center) whose first level has a territory radius.</summary>
    public static bool IsOutpost(BuildingDef def) =>
        def is not null && def.Levels.Count > 0 && def.Levels[0].TerritoryRadius > 0 && !Construction.IsCenter(def);

    /// <summary>
    /// The territory radius of <paramref name="building"/>: its finished level's (the previous one while upgrading, level 1
    /// while under construction: an outpost counts from the moment it is placed); 0 for a building that is not an outpost.
    /// </summary>
    public static int RadiusOf(BuildingDef def, Building building)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (!IsOutpost(def))
        {
            return 0;
        }

        int level = building.State == BuildingState.Upgrading ? building.Level - 1 : building.Level;
        return def.Levels[Math.Max(level, 1) - 1].TerritoryRadius;
    }

    /// <summary>The disc of radius <paramref name="radius"/> around the middle tile of a footprint of <paramref name="def"/> at (x, y).</summary>
    public static Territory DiscAt(BuildingDef def, int x, int y, int rotation, int radius)
    {
        (int width, int height) = Construction.FootprintOf(def, rotation);
        return new Territory(x + ((width - 1) / 2), y + ((height - 1) / 2), radius);
    }

    /// <summary>True when <paramref name="building"/> is a player outpost, with its zone.</summary>
    public static bool TryGetZone(ContentCatalog content, EntityId entity, Building building, out OutpostZone zone)
    {
        ArgumentNullException.ThrowIfNull(content);
        zone = default;
        if (building.Settlement != Building.PlayerSettlement)
        {
            return false;
        }

        BuildingDef def = Construction.DefOf(content, building);
        int radius = RadiusOf(def, building);
        if (radius <= 0)
        {
            return false;
        }

        Territory? target = building.State == BuildingState.Moving
            ? DiscAt(def, building.TargetX, building.TargetY, building.TargetRotation, radius)
            : null;
        zone = new OutpostZone(entity, DiscAt(def, building.X, building.Y, building.Rotation, radius), target);
        return true;
    }

    /// <summary>The zones of every player outpost (any state), in entity order.</summary>
    public static List<OutpostZone> Zones(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var zones = new List<OutpostZone>();
        if (sim.World is not { } world)
        {
            return zones;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (TryGetZone(sim.Content, owners[i], buildings[i], out OutpostZone zone))
            {
                zones.Add(zone);
            }
        }

        return zones;
    }

    /// <summary>
    /// The outpost whose zone holds tile (<paramref name="x"/>, <paramref name="y"/>), the nearest to it by squared distance
    /// from its disc's centre (ties: the lower entity); <see cref="EntityId.None"/> when none does.
    /// </summary>
    public static EntityId At(Simulation sim, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? At(sim.Content, world, x, y, out _) : EntityId.None;
    }

    private static EntityId At(ContentCatalog content, GameWorld world, int x, int y, out Territory disc)
    {
        EntityId best = EntityId.None;
        long bestDistance = long.MaxValue;
        disc = default;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!TryGetZone(content, owners[i], buildings[i], out OutpostZone zone) || !zone.Contains(x, y))
            {
                continue;
            }

            long dx = (long)x - zone.Now.CenterX;
            long dy = (long)y - zone.Now.CenterY;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                (best, bestDistance, disc) = (owners[i], distance, zone.Now);
            }
        }

        return best;
    }

    /// <summary>
    /// The outpost <paramref name="resident"/> belongs to, with its disc (see the class remarks): the outpost it is assigned to
    /// (a garrison), else the outpost whose zone holds its workplace while the workplace is outside the center's territory,
    /// else the outpost whose zone holds the tile it stands on while that tile is outside the center's territory.
    /// <see cref="EntityId.None"/> (the center) otherwise; always without a center or without outposts.
    /// </summary>
    public static EntityId HomeOf(Simulation sim, GameWorld world, EntityId resident, out Territory disc)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        disc = default;
        if (!HasAny(sim.Content, world) || Construction.GetTerritory(sim) is not { } territory)
        {
            return EntityId.None;
        }

        EntityId home = OfWorkplace(sim.Content, world, Jobs.WorkCrews.WorkplaceOf(world, resident), territory, out disc);
        if (home != EntityId.None)
        {
            return home;
        }

        if (!sim.Positions.TryGet(resident, out Position p) || territory.Contains(p.TileX, p.TileY))
        {
            return EntityId.None;
        }

        return At(sim.Content, world, p.TileX, p.TileY, out disc);
    }

    /// <summary>
    /// The outpost whose land <paramref name="workplace"/> stands on (28.10.2026, its convoy): the outpost itself, else the
    /// outpost whose zone holds the building's middle tile while that tile is outside the center's territory;
    /// <see cref="EntityId.None"/> otherwise, and always without a center or without outposts.
    /// </summary>
    public static EntityId OfWorkplace(Simulation sim, GameWorld world, EntityId workplace)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        return HasAny(sim.Content, world) && Construction.GetTerritory(sim) is { } territory
            ? OfWorkplace(sim.Content, world, workplace, territory, out _)
            : EntityId.None;
    }

    private static EntityId OfWorkplace(ContentCatalog content, GameWorld world, EntityId workplace, Territory territory, out Territory disc)
    {
        disc = default;
        if (workplace == EntityId.None || !world.Buildings.TryGet(workplace, out Building work))
        {
            return EntityId.None;
        }

        if (TryGetZone(content, workplace, work, out OutpostZone own))
        {
            disc = own.Now;
            return workplace;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, work), work.Rotation);
        int wx = work.X + ((width - 1) / 2);
        int wy = work.Y + ((height - 1) / 2);
        return territory.Contains(wx, wy) ? EntityId.None : At(content, world, wx, wy, out disc);
    }

    /// <summary>True when the player has at least one outpost (any state).</summary>
    public static bool HasAny(ContentCatalog content, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(world);
        foreach (Building building in world.Buildings.Values)
        {
            if (building.Settlement == Building.PlayerSettlement && IsOutpost(Construction.DefOf(content, building)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The first player building that would be left outside every territory if the outpost <paramref name="outpost"/> were
    /// gone, or, with <paramref name="replacement"/>, stood with that zone instead; null when none would. A building being moved
    /// is checked at its place and at its target. Outposts and other buildings that may stand outside are not checked.
    /// </summary>
    public static (int X, int Y)? FirstDependent(Simulation sim, EntityId outpost, OutpostZone? replacement = null)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        List<OutpostZone> zones = Zones(sim);
        int index = zones.FindIndex(z => z.Entity == outpost);
        if (index < 0)
        {
            return null;
        }

        if (replacement is { } next)
        {
            zones[index] = next;
        }
        else
        {
            zones.RemoveAt(index);
        }

        Territory? center = Construction.GetTerritory(sim);
        Territory? centerTarget = Construction.CenterTargetTerritory(sim);
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building other = buildings[i];
            BuildingDef def = Construction.DefOf(sim.Content, other);
            if (owners[i] == outpost || other.Settlement != Building.PlayerSettlement || def.OutsideTerritory)
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(def, other.Rotation);
            bool covered = Covered(center, centerTarget, zones, other.X, other.Y, width, height);
            if (covered && other.State == BuildingState.Moving)
            {
                (int targetWidth, int targetHeight) = Construction.FootprintOf(def, other.TargetRotation);
                covered = Covered(center, centerTarget, zones, other.TargetX, other.TargetY, targetWidth, targetHeight);
            }

            if (!covered)
            {
                return (other.X, other.Y);
            }
        }

        return null;
    }

    /// <summary>
    /// True when every tile of the area lies in the center's territory (<paramref name="center"/>, and while the center is
    /// moving also <paramref name="centerTarget"/>) or in one of <paramref name="zones"/>.
    /// </summary>
    internal static bool Covered(Territory? center, Territory? centerTarget, List<OutpostZone> zones, int x, int y, int width, int height)
    {
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (!CoversTile(center, centerTarget, zones, tx, ty))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>True when tile (x, y) is in the center's territory (both discs while it moves) or in one of the zones.</summary>
    internal static bool CoversTile(Territory? center, Territory? centerTarget, List<OutpostZone> zones, int x, int y)
    {
        if (center is { } c && c.Contains(x, y) && (centerTarget is not { } t || t.Contains(x, y)))
        {
            return true;
        }

        foreach (OutpostZone zone in zones)
        {
            if (zone.Contains(x, y))
            {
                return true;
            }
        }

        return false;
    }
}
