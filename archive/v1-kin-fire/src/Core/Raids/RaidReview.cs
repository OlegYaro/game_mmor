using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;

namespace Core.Raids;

/// <summary>What a tip of the raid's review says to build (step 3b, wave 3б.16, A2-29). Append only.</summary>
public enum ReviewAdvice : byte
{
    /// <summary>A tower over the way the raid came by: nothing covers it.</summary>
    Tower = 0,

    /// <summary>A wall on the shortest way from the approach to a storage the raid carried loot from.</summary>
    Wall = 1,
}

/// <summary>One tip of the review: build <see cref="BuildingId"/> at <see cref="Tile"/> (a place, never an order).</summary>
/// <param name="Kind">What it is for.</param>
/// <param name="BuildingId">The content id of the building to build (the first of its defence kind).</param>
/// <param name="Tile">The tile index it would stand at.</param>
/// <param name="Side">The side of the town the tile is on.</param>
public readonly record struct ReviewTip(ReviewAdvice Kind, string BuildingId, int Tile, CompassDirection Side);

/// <summary>
/// The review of the last raid on the player (concept rework step 3b, wave 3б.16, A2-29, «Разбор набега»): the diagram the game lays over the
/// town after a raid — the town stretch of the raiders' way, where the loot went from, where the defenders stand now and up to two tips
/// (<see cref="ReviewTip"/>) by the rules of building. Read only: no state, no save, no roll; the same game state gives the same review.
/// </summary>
/// <param name="Source">The camp the raid came from.</param>
/// <param name="Faction">The raid's faction.</param>
/// <param name="EntryTile">Where it came onto the map.</param>
/// <param name="Side">The side of the town it came from.</param>
/// <param name="Outcome">Repelled or retreated.</param>
/// <param name="Fallen">Its fighters killed on the map.</param>
/// <param name="Fled">Its fighters that walked home alive.</param>
/// <param name="EndTick">When it ended.</param>
/// <param name="Path">The raiders' way in the town: the entry tile, then the town stretch of the way back in the order written.</param>
/// <param name="Loot">Where the loot went from: the storage nearest to the way, when the raiders carried packs home; else none.</param>
/// <param name="Defenders">The tiles the defenders (fighters of the player's side, no villager) stand on now.</param>
/// <param name="Tips">The tips, most useful first; empty when nothing is missing.</param>
public sealed record RaidReview(int Source, byte Faction, int EntryTile, CompassDirection Side, RaidOutcome Outcome, int Fallen, int Fled, long EndTick,
    IReadOnlyList<int> Path, IReadOnlyList<int> Loot, IReadOnlyList<int> Defenders, IReadOnlyList<ReviewTip> Tips)
{
    /// <summary>
    /// The review of the raid <paramref name="lastRaid"/> (the record of <see cref="FactionTable.LastRaid"/>), or null without a world, a raid or a
    /// town. The weak stretch of the wall is the one a «weak wall» raid would storm now (<see cref="RaidForecast.WeakSpotOf"/> rates it the same way,
    /// <see cref="Siege.ISiegeHooks.WeakestWall"/>); how far a tower or a wall covers a place is the weak-wall numbers (<c>raids.json weakWall</c>).
    /// </summary>
    public static RaidReview? Of(Simulation sim, LastRaidRecord? lastRaid)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (lastRaid is null || sim.World is not { } world || Construction.GetTerritory(sim) is not { } territory)
        {
            return null;
        }

        int size = world.Size;
        var path = new List<int> { lastRaid.EntryTile };
        RaidTrail? trail = TrailRules.OfLastRaid(world);
        if (trail is not null)
        {
            path.AddRange(trail.TownTileList);
        }

        int storage = trail is not null && trail.Marks.Any(m => m.Kind == TrailMarkKind.Pack) ? NearestStorage(sim, world, path[^1]) : -1;
        var loot = new List<int>();
        if (storage >= 0)
        {
            loot.Add(storage);
        }

        CompassDirection side = RaidParty.DirectionFromCenter(sim, world, lastRaid.EntryTile);
        var tips = new List<ReviewTip>();
        WeakWallDef reach = sim.Content.Raids.WeakWall;
        int approach = ApproachOf(territory, size, lastRaid.EntryTile, reach.TowerRadiusTiles);
        int weakWall = world.SiegeHooks.WeakestWall(sim, Building.PlayerSettlement, lastRaid.EntryTile);
        int towerAt = weakWall >= 0 ? weakWall : approach;
        if (DefenceNear(sim, world, "tower", towerAt, reach.TowerRadiusTiles) is false && DefenceId(sim.Content, "tower") is { } tower)
        {
            tips.Add(new ReviewTip(ReviewAdvice.Tower, tower, towerAt, RaidParty.DirectionFromCenter(sim, world, towerAt)));
        }

        if (storage >= 0)
        {
            int between = Midpoint(size, approach, storage);
            if (DefenceNear(sim, world, "wall", between, reach.DefenderRadiusTiles) is false && DefenceId(sim.Content, "wall") is { } wall)
            {
                tips.Add(new ReviewTip(ReviewAdvice.Wall, wall, between, RaidParty.DirectionFromCenter(sim, world, between)));
            }
        }

        return new RaidReview(lastRaid.Source, lastRaid.Faction, lastRaid.EntryTile, side, lastRaid.Outcome, lastRaid.Fallen, lastRaid.Fled, lastRaid.EndTick,
            path, loot, DefendersOf(sim, world), tips);
    }

    // Where the raid's way in meets the town: on the line from the town's center to the entry, a tower's reach inside the territory's edge (never nearer to
    // the center than half the radius, never beyond the entry), so the tip stands on ground the player owns.
    private static int ApproachOf(Territory territory, int size, int entry, int reach)
    {
        long dx = (entry % size) - territory.CenterX;
        long dy = (entry / size) - territory.CenterY;
        long length = RaidParty.ISqrt((dx * dx) + (dy * dy));
        if (length == 0)
        {
            return (territory.CenterY * size) + territory.CenterX;
        }

        long distance = Math.Min(length, Math.Max(territory.Radius / 2, territory.Radius - reach));
        return (int)(((territory.CenterY + (dy * distance / length)) * size) + territory.CenterX + (dx * distance / length));
    }

    // The tile halfway between two tiles (integer, rounded towards the first).
    private static int Midpoint(int size, int a, int b) => (((a / size) + (b / size)) / 2 * size) + (((a % size) + (b % size)) / 2);

    // The content id of the first building whose first level has a defence of `kind` (a wall, a tower); null when the data has none.
    private static string? DefenceId(ContentCatalog content, string kind) =>
        content.Buildings.FirstOrDefault(b => b.Levels.Count > 0 && b.Levels[0].Defense?.Kind == kind)?.Id;

    // Whether a finished or upgrading building of the player with a defence of `kind` stands within `radius` of the tile (Chebyshev, from its middle).
    private static bool DefenceNear(Simulation sim, GameWorld world, string kind, int tile, int radius)
    {
        int size = world.Size;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != Building.PlayerSettlement || b.State is not (BuildingState.Active or BuildingState.Upgrading)
                || Construction.LevelOf(sim.Content, b).Defense?.Kind != kind)
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            if (AgentMovement.Distance(b.X + (width / 2), b.Y + (height / 2), tile % size, tile / size) <= radius)
            {
                return true;
            }
        }

        return false;
    }

    // The middle tile of the finished storage of the player nearest to `tile` (the lower building first on a tie); −1 without one.
    private static int NearestStorage(Simulation sim, GameWorld world, int tile)
    {
        int size = world.Size;
        int best = -1;
        int bestDistance = int.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != Building.PlayerSettlement || b.State != BuildingState.Active || !Construction.IsStorage(Construction.DefOf(sim.Content, b)))
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            int x = b.X + (width / 2);
            int y = b.Y + (height / 2);
            int distance = AgentMovement.Distance(x, y, tile % size, tile / size);
            if (distance < bestDistance)
            {
                (best, bestDistance) = ((y * size) + x, distance);
            }
        }

        return best;
    }

    // Where the fighters of the player's side stand: alive, not down or sheltered, no unit that flees and no villager (as the wall's rating counts them).
    private static List<int> DefendersOf(Simulation sim, GameWorld world)
    {
        var tiles = new List<int>();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction != FactionIds.Player || c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0
                || sim.Content.Get<UnitDef>(c.Unit).Flees || Combatants.IsVillager(sim, owners[i]) || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            tiles.Add((p.TileY * world.Size) + p.TileX);
        }

        return tiles;
    }
}
