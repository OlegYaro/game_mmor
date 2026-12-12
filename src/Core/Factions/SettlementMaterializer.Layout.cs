using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;
using Core.Siege;

namespace Core.Factions;

/// <summary>
/// How a settlement's layout is fitted to the ground and grown on the map (slice 1d; ADR 0015, «1d»). See the class remarks
/// in <c>SettlementMaterializer.cs</c>.
/// </summary>
public static partial class SettlementMaterializer
{
    // A hole in the wall line weighs more than any number of other buildings left out when a center is chosen.
    private const long HoleWeight = 1000;

    // Defense kind of a gate (the layout's gate tells which way a settlement on the map faces).
    private const string GateKind = "gate";

    /// <summary>True for a building level that fortifies a settlement (wall, gate, tower, stairs): any defense but a hall.</summary>
    internal static bool IsFortification(BuildingLevelDef level) =>
        level.Defense is { } defense && !string.Equals(defense.Kind, Raids.PlunderRules.HallKind, StringComparison.Ordinal);

    /// <summary>
    /// The center the layout of materialized settlement <paramref name="settlement"/> stands on: the middle of its hall (the
    /// layout may have been moved off the site's center to fit the ground), else the site's center.
    /// </summary>
    public static (int X, int Y) CenterOf(Simulation sim, GameWorld world, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        EntityId hall = Raids.PlunderRules.HallOf(sim, world, settlement.Id);
        if (hall == EntityId.None)
        {
            return (settlement.X, settlement.Y);
        }

        Building b = world.Buildings.Get(hall);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        return (b.X + ((width - 1) / 2), b.Y + ((height - 1) / 2));
    }

    /// <summary>
    /// Builds the layout of the level materialized settlement <paramref name="settlement"/> stands at now around its hall
    /// (see the class remarks, «Growth on the map»); nothing when it has no layout. The caller checks that it may.
    /// </summary>
    internal static BuildUpResult BuildUp(Simulation sim, GameWorld world, SettlementRecord settlement)
    {
        if (TemplateOf(sim.Content, settlement) is not { } template)
        {
            return default;
        }

        (int cx, int cy) = CenterOf(sim, world, settlement);
        int turns = TurnsOf(sim, world, settlement, cx, cy);
        HashSet<int> walkers = WalkerTiles(sim, world);
        TemplateBuildingDef? filler = FillerOf(sim.Content, template);
        var standing = new Dictionary<(int Def, int X, int Y, int Rotation), EntityId>();
        var before = new HashSet<EntityId>();
        foreach (EntityId entity in BuildingsOf(world, settlement.Id))
        {
            Building b = world.Buildings.Get(entity);
            standing.TryAdd((b.Def.Value, b.X, b.Y, b.Rotation), entity);
            before.Add(entity);
        }

        // The new wall line first, while the old one still stands.
        var kept = new HashSet<EntityId>();
        int placed = 0;
        int holes = 0;
        int upgraded = 0;
        var rest = new List<TemplateBuildingDef>();
        foreach (TemplateBuildingDef entry in template.Buildings)
        {
            if (!TryLand(sim.Content, entry, turns, cx, cy, out Landing spot))
            {
                continue;
            }

            if (!spot.Fortification)
            {
                rest.Add(entry);
            }
            else if (standing.TryGetValue((spot.Id.Value, spot.X, spot.Y, spot.Rotation), out EntityId old))
            {
                kept.Add(old);
            }
            else
            {
                int left = Place(sim, world, settlement, entry, turns, cx, cy, walkers, filler);
                placed += left < 0 ? 1 : 0;
                holes += Math.Max(0, left);
            }
        }

        // The old fortifications go once the new line is closed (a fighter on an old wall stands on the ground after it).
        int removed = 0;
        if (holes == 0)
        {
            foreach (EntityId entity in BuildingsOf(world, settlement.Id))
            {
                if (!kept.Contains(entity) && world.Buildings.TryGet(entity, out Building b) && IsFortification(Construction.LevelOf(sim.Content, b))
                    && before.Contains(entity))
                {
                    Remove(sim, world, entity);
                    removed++;
                }
            }
        }

        world.Walls.Refresh(sim);

        // The rest on free tiles; a house where the new layout has one is raised to its level in place.
        foreach (TemplateBuildingDef entry in rest)
        {
            if (!TryLand(sim.Content, entry, turns, cx, cy, out Landing spot))
            {
                continue;
            }

            if (standing.TryGetValue((spot.Id.Value, spot.X, spot.Y, spot.Rotation), out EntityId old))
            {
                ref Building b = ref world.Buildings.Get(old);
                if (entry.Level > b.Level && IsPlain(spot.Def.Levels[b.Level - 1]) && IsPlain(spot.Def.Levels[entry.Level - 1]))
                {
                    b = b with { Level = entry.Level };
                    upgraded++;
                }

                continue;
            }

            placed += Place(sim, world, settlement, entry, turns, cx, cy, walkers, filler) < 0 ? 1 : 0;
        }

        world.Walls.Refresh(sim);
        int posted = RePost(sim, world, settlement, template, turns, cx, cy);
        int civilians = SpawnCivilians(sim, world, settlement, template, CiviliansOf(sim, world, settlement).Count);
        var result = new BuildUpResult(placed, removed, upgraded, holes, civilians);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory,
            "Settlement {id} builds up to {template}: {placed} buildings put, {removed} old fortifications gone, {upgraded} raised, {holes} wall holes, {posted} fighters re-posted, {civilians} peaceful figures more",
            LogField.Of("id", settlement.Id), LogField.Of("template", template.Id), LogField.Of("placed", placed), LogField.Of("removed", removed),
            LogField.Of("upgraded", upgraded), LogField.Of("holes", holes), LogField.Of("posted", posted), LogField.Of("civilians", civilians));
        return result;
    }

    /// <summary>
    /// Settlement <paramref name="index"/> (of the table) has just grown a level (<see cref="FactionRules"/>, hourly): on the
    /// map, quiet and not targeted by the player's raid it builds the new layout now (<see cref="BuildUp"/>); otherwise at its
    /// next materialization.
    /// </summary>
    internal static void OnGrew(Simulation sim, GameWorld world, int index)
    {
        SettlementRecord s = world.Factions.SettlementsList[index];
        if (s.State != SettlementState.Active)
        {
            return;
        }

        if (Raids.PlayerRaidRules.IsTargeted(world, s.Id) || !IsQuiet(sim, world, s))
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Settlement {id} grew while it is not quiet: it builds up at its next materialization",
                LogField.Of("id", s.Id));
            return;
        }

        BuildUp(sim, world, s);
    }

    // A level raised in place without touching anything but the number: no defense, storage or garrison.
    private static bool IsPlain(BuildingLevelDef level) => level.Defense is null && level.Storage == 0 && level.Garrison is null;

    // Takes one building off the map (its tiles freed).
    private static void Remove(Simulation sim, GameWorld world, EntityId entity)
    {
        Building b = world.Buildings.Get(entity);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        for (int ty = b.Y; ty < b.Y + height; ty++)
        {
            for (int tx = b.X; tx < b.X + width; tx++)
            {
                world.Tiles.Release(tx, ty, entity);
            }
        }

        sim.Entities.Destroy(entity);
    }

    // The way a settlement on the map faces: from its center to its gate, else towards the player as at materialization.
    private static int TurnsOf(Simulation sim, GameWorld world, SettlementRecord s, int cx, int cy)
    {
        foreach (EntityId entity in BuildingsOf(world, s.Id))
        {
            Building b = world.Buildings.Get(entity);
            if (string.Equals(Construction.LevelOf(sim.Content, b).Defense?.Kind, GateKind, StringComparison.Ordinal))
            {
                return FacingTurns(cx, cy, b.X, b.Y);
            }
        }

        (int towardX, int towardY) = Construction.GetTerritory(sim) is { } territory
            ? (territory.CenterX, territory.CenterY)
            : (world.Map.Start.X, world.Map.Start.Y);
        return FacingTurns(s.X, s.Y, towardX, towardY);
    }

    // The garrison takes the posts of the layout (ranged the ranged posts, melee the others, in garrison order); those
    // without one keep their order. Returns how many were re-posted.
    private static int RePost(Simulation sim, GameWorld world, SettlementRecord s, SettlementTemplateDef template, int turns, int cx, int cy)
    {
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        var ranged = new Queue<int>();
        var melee = new Queue<int>();
        foreach (TemplatePostDef post in template.Posts)
        {
            (int dx, int dy) = Turn(post.Dx, post.Dy, turns);
            if (grid.Contains(cx + dx, cy + dy) && grid.IsPassable(cx + dx, cy + dy))
            {
                (string.Equals(post.Role, RangedRole, StringComparison.Ordinal) ? ranged : melee).Enqueue(grid.Index(cx + dx, cy + dy));
            }
        }

        int count = 0;
        foreach (EntityId fighter in GarrisonOf(sim, world, s))
        {
            bool isRanged = sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit).IsRanged;
            Queue<int> posts = isRanged ? ranged : melee;
            if (posts.Count == 0 || ChiefHallRules.IsChief(sim, world, fighter)) // step 4, wave 4.14: the chief keeps to his hall
            {
                continue;
            }

            CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, posts.Dequeue(), EntityId.None,
                isRanged ? CombatStance.Hold : CombatStance.Defend, sim.Tick));
            count++;
        }

        return count;
    }

    /// <summary>
    /// The center of the layout of <paramref name="s"/> (see the class remarks): the site's center, or the nearest of the
    /// centers up to <see cref="SettlementTemplateDef.MaxShift"/> off it that leaves the fewest holes in the wall line, then
    /// the fewest buildings out.
    /// </summary>
    private static (int X, int Y) FitCenter(Simulation sim, GameWorld world, SettlementRecord s, SettlementTemplateDef template, int turns, HashSet<int> walkers)
    {
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        (int X, int Y) best = (s.X, s.Y);
        long bestScore = long.MaxValue;
        for (int ring = 0; ring <= SettlementTemplateDef.MaxShift; ring++)
        {
            for (int dy = -ring; dy <= ring; dy++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring)
                    {
                        continue;
                    }

                    long score = 0;
                    foreach (TemplateBuildingDef entry in template.Buildings)
                    {
                        if (TryLand(sim.Content, entry, turns, s.X + dx, s.Y + dy, out Landing spot))
                        {
                            (int blocked, int holes) = Check(world, grid, spot, walkers);
                            score += (holes * HoleWeight) + (blocked > 0 ? 1 : 0);
                        }
                    }

                    if (score < bestScore)
                    {
                        (best, bestScore) = ((s.X + dx, s.Y + dy), score);
                        if (score == 0)
                        {
                            return best;
                        }
                    }
                }
            }
        }

        return best;
    }

    /// <summary>
    /// The tiles walkers stand on or step onto, by tile index: no building goes there (it would shut them in).
    /// </summary>
    private static HashSet<int> WalkerTiles(Simulation sim, GameWorld world)
    {
        var tiles = new HashSet<int>();
        ReadOnlySpan<EntityId> owners = world.Movers.Entities;
        Span<Mover> movers = world.Movers.Values;
        int size = world.Size;
        for (int i = 0; i < owners.Length; i++)
        {
            if (movers[i].IsMoving)
            {
                tiles.Add(movers[i].CurrentTile);
            }
            else if (sim.Positions.TryGet(owners[i], out Position p) && world.Map.Terrain.Contains(p.TileX, p.TileY))
            {
                tiles.Add((p.TileY * size) + p.TileX);
            }

            if (movers[i].NextTile >= 0)
            {
                tiles.Add(movers[i].NextTile);
            }
        }

        return tiles;
    }

    // Where a layout entry lands with the layout's center at (cx, cy), turned; false when its building is unknown or cannot
    // be turned that way.
    private static bool TryLand(ContentCatalog content, TemplateBuildingDef entry, int turns, int cx, int cy, out Landing spot)
    {
        spot = default;
        if (!content.TryGetId(entry.Building, out DefId id) || content.Get(id) is not BuildingDef def || entry.Level > def.Levels.Count)
        {
            return false;
        }

        (int width0, int height0) = Construction.FootprintOf(def, entry.Rotation);
        (int ax, int ay) = Turn(entry.Dx, entry.Dy, turns);
        (int bx, int by) = Turn(entry.Dx + width0 - 1, entry.Dy + height0 - 1, turns);
        int rotation = def.Rotatable ? (entry.Rotation + turns) & 3 : entry.Rotation;
        (int width, int height) = Construction.FootprintOf(def, rotation);
        if (width != Math.Abs(bx - ax) + 1 || height != Math.Abs(by - ay) + 1)
        {
            return false;
        }

        spot = new Landing(def, id, cx + Math.Min(ax, bx), cy + Math.Min(ay, by), width, height, rotation, IsFortification(def.Levels[entry.Level - 1]));
        return true;
    }

    // How many tiles of the landing cannot be taken and, of those, how many a walker could pass (holes in a wall line).
    private static (int Blocked, int Holes) Check(GameWorld world, PassabilityGrid grid, Landing spot, HashSet<int> walkers)
    {
        int blocked = 0;
        int holes = 0;
        int ground = world.Map.Terrain.Contains(spot.X, spot.Y) ? world.Map.Terrain.GetHeight(spot.X, spot.Y) : 0;
        for (int ty = spot.Y; ty < spot.Y + spot.Height; ty++)
        {
            for (int tx = spot.X; tx < spot.X + spot.Width; tx++)
            {
                if (IsFree(world, tx, ty, walkers) && (spot.Fortification || world.Map.Terrain.GetHeight(tx, ty) == ground))
                {
                    continue;
                }

                blocked++;
                holes += spot.Fortification && grid.Contains(tx, ty) && grid.IsPassable(tx, ty) ? 1 : 0;
            }
        }

        return (blocked, holes);
    }

    // A tile a settlement building may take: on the map, dry (no water, no river), no ore vein (a tree, a rock or a sapling
    // the settlement clears), no building and no walker on it.
    private static bool IsFree(GameWorld world, int x, int y, HashSet<int> walkers) =>
        world.Map.Terrain.Contains(x, y) && !world.Map.Terrain.IsWater(x, y) && !world.Map.Terrain.IsRiver(x, y)
        && !WorldGen.WorldNames.IsVein(world.Tiles.GetEffectiveResource(x, y))
        && world.Tiles.GetOccupant(x, y) == EntityId.None && !walkers.Contains((y * world.Size) + x);

    // One building of the layout, turned, with the layout's center at (cx, cy): put when every tile fits (returns -1), else
    // left out (returns the holes it leaves in the wall line, 0 for a building that is no fortification).
    private static int Place(Simulation sim, GameWorld world, SettlementRecord s, TemplateBuildingDef entry, int turns, int cx, int cy, HashSet<int> walkers,
        TemplateBuildingDef? filler)
    {
        if (!TryLand(sim.Content, entry, turns, cx, cy, out Landing spot))
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{building} of settlement {id} cannot be turned {turns} times; left out",
                LogField.Of("building", entry.Building), LogField.Of("id", s.Id), LogField.Of("turns", turns));
            return 0;
        }

        (int blocked, int holes) = Check(world, world.PathfinderFor(PathSide.Ai).Grid, spot, walkers);
        if (blocked > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Debug, LogCategory, "{building} of settlement {id} at {x},{y}: {blocked} tiles do not fit; left out",
                LogField.Of("building", spot.Def.Id), LogField.Of("id", s.Id), LogField.Of("x", spot.X), LogField.Of("y", spot.Y), LogField.Of("blocked", blocked));

            // A tower or gate that does not fit leaves no gap: its free tiles get the layout's wall.
            if (spot.Fortification && spot.Width * spot.Height > 1 && filler is not null
                && TryLand(sim.Content, filler, 0, 0, 0, out Landing piece))
            {
                for (int ty = spot.Y; ty < spot.Y + spot.Height; ty++)
                {
                    for (int tx = spot.X; tx < spot.X + spot.Width; tx++)
                    {
                        if (IsFree(world, tx, ty, walkers))
                        {
                            Put(sim, world, s, piece with { X = tx, Y = ty }, filler.Level);
                        }
                    }
                }
            }

            return holes;
        }

        Put(sim, world, s, spot, entry.Level);
        return -1;
    }

    // The building of a landing, finished, on its (free) tiles; the trees, rocks and saplings there are cleared first.
    private static void Put(Simulation sim, GameWorld world, SettlementRecord s, Landing spot, int levelNumber)
    {
        EntityId entity = sim.Entities.Create();
        for (int ty = spot.Y; ty < spot.Y + spot.Height; ty++)
        {
            for (int tx = spot.X; tx < spot.X + spot.Width; tx++)
            {
                if (world.Tiles.GetEffectiveResource(tx, ty) != WorldGen.ResourceKind.None)
                {
                    world.Tiles.TakeResource(tx, ty, world.Tiles.GetEffectiveAmount(tx, ty));
                }

                world.Tiles.ClearSapling(tx, ty);
                world.Tiles.TryOccupy(tx, ty, entity);
            }
        }

        BuildingLevelDef level = spot.Def.Levels[levelNumber - 1];
        world.Buildings.Add(entity, new Building(spot.Id, levelNumber, BuildingState.Active, 0, spot.X, spot.Y, spot.Rotation, Building.NoTarget, Building.NoTarget,
            Building.NoTarget, s.Id));
        if (level.Storage > 0)
        {
            world.Inventories.Add(entity, Heroes.Inventory.Create(0, 0)); // step 2 wave 2.3г: one pile per item, capacity in units
        }

        Fortifications.OnCompleted(sim, world, entity, level);
        WorkshopRules.AddFinished(sim, world, entity, spot.Def);
    }

    /// <summary>The layout's wall piece (a 1×1 building whose level is a wall), which fills a tower or gate that does not fit.</summary>
    private static TemplateBuildingDef? FillerOf(ContentCatalog content, SettlementTemplateDef template) =>
        template.Buildings.FirstOrDefault(e => content.TryGetId(e.Building, out DefId id) && content.Get(id) is BuildingDef { Footprint: { Width: 1, Height: 1 } } def
            && e.Level <= def.Levels.Count && string.Equals(def.Levels[e.Level - 1].Defense?.Kind, "wall", StringComparison.Ordinal));

    // Where a layout entry lands: its building, top-left tile, footprint, rotation and whether it fortifies.
    private readonly record struct Landing(BuildingDef Def, DefId Id, int X, int Y, int Width, int Height, int Rotation, bool Fortification);
}

/// <summary>What a build-up of a settlement on the map did (slice 1d).</summary>
/// <param name="Placed">Buildings put.</param>
/// <param name="Removed">Old fortifications taken away.</param>
/// <param name="Upgraded">Buildings raised to the new level in place.</param>
/// <param name="Holes">Tiles of the new wall line left out that a walker could pass (the old line stays then).</param>
/// <param name="Civilians">Peaceful figures that came.</param>
internal readonly record struct BuildUpResult(int Placed, int Removed, int Upgraded, int Holes, int Civilians);
