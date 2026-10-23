using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;
using Core.Siege;

namespace Core.Factions;

/// <summary>
/// Faction settlements on the map (ADR 0013, ADR 0014 a, ж; FR-WAR-09; slice C6): a settlement of the strategic layer
/// becomes buildings and fighters when the hero comes near or the player's raid sets out for it, and goes back to numbers
/// once the hero is far away and the camp has been quiet for a while. Nothing of a camp is kept outside its
/// materialization: its record keeps the level, the garrison points and the treasury, the map keeps the entities only while
/// it stands there.
/// </summary>
/// <remarks>
/// <para><b>Materialization.</b> A settlement that is not destroyed and has a camp layout
/// (<see cref="SettlementTemplateDef"/> of its race, the highest level at or below its own) is materialized when the hero,
/// outside the player's territory, stands within <see cref="FactionBalanceDef.MaterializeTiles"/> of its center
/// (Euclidean), or when the player's raid targets it.
/// The layout faces south; it is turned by quarter turns so the gate faces the player's settlement center (the map start
/// without one): south or north when the vertical distance is at least the horizontal one, else west or east. Every
/// building of the layout is put at once, finished, with <see cref="Building.Settlement"/> the settlement's number (a gate
/// and the hall get their <see cref="Durability"/>); a building whose tiles are taken or off the map is left out. The
/// garrison points become fighters (<see cref="CombatRules.Spawn"/>): units of the race's army that the level fields
/// (not those that only break structures) by a weighted round robin without random numbers (the unit whose count per weight
/// is lowest next, ties in army order) while their power fits the points, at most <see cref="RaidBalanceDef.MaxFighters"/>.
/// Ranged fighters take the ranged posts and hold there, melee fighters the melee posts and defend them (leash); the rest
/// stand on free tiles around the center. The points not turned into fighters stay in the record. The state becomes
/// <see cref="SettlementState.Active"/>; a plundered settlement keeps its <see cref="SettlementRecord.StateUntilTick"/>.</para>
/// <para><b>Garrison.</b> The garrison of a materialized settlement is every living fighter of its faction that is in no
/// party, within <see cref="FactionBalanceDef.MaterializeTiles"/> of its center, and nearer to it than to any other
/// materialized settlement of that faction (ties: the lower number). No new component and no save change: a raid's
/// fighters always have a <see cref="PartyMember"/>.</para>
/// <para><b>Dematerialization.</b> A materialized settlement that no raid of the player targets goes back to the
/// strategic layer once the hero is farther than <see cref="FactionBalanceDef.DematerializeTiles"/> and neither its
/// garrison nor its gate and hall took damage for <see cref="FactionBalanceDef.DematerializeQuietTicks"/>: the surviving
/// fighters' power goes back into the garrison points (up to the level's most, or what it already had above it), the
/// buildings and fighters are removed, and the state is <see cref="SettlementState.Plundered"/> while the plunder's
/// recovery runs, else <see cref="SettlementState.Strategic"/>.</para>
/// <para>Runs in the <c>factions</c> system, every tick (after the hourly part); it rolls nothing.</para>
/// </remarks>
public static class SettlementMaterializer
{
    /// <summary>Log category.</summary>
    public const string LogCategory = "factions";

    /// <summary>Role of a ranged post in a layout.</summary>
    public const string RangedRole = "ranged";

    // Rings around the center searched for tiles to put the fighters without a post on.
    private const int SpawnRings = 6;

    /// <summary>The materialization's part of the <c>factions</c> system (see the class remarks), in settlement order.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        if (settlements.Count == 0)
        {
            return;
        }

        FactionBalanceDef balance = sim.Content.Factions;
        EntityId hero = world.HeroEntity;
        bool hasHero = hero != EntityId.None && sim.Positions.TryGet(hero, out _);
        Position at = hasHero ? sim.Positions.Get(hero) : default;

        // The hero brings camps onto the map only while it travels outside the player's land (question R: a settlement
        // without a center and the home territory never do; the player's raid always does).
        bool abroad = hasHero && Construction.GetTerritory(sim) is { } territory && !territory.Contains(at.TileX, at.TileY);
        long near = (long)balance.MaterializeTiles * balance.MaterializeTiles;
        long far = (long)balance.DematerializeTiles * balance.DematerializeTiles;
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.State == SettlementState.Destroyed)
            {
                continue;
            }

            long distance = hasHero ? Squared(at.TileX - s.X, at.TileY - s.Y) : long.MaxValue;
            bool targeted = Raids.PlayerRaidRules.IsTargeted(world, s.Id);
            if (s.State != SettlementState.Active)
            {
                if (((abroad && distance <= near) || targeted) && TemplateOf(sim.Content, s) is not null)
                {
                    Materialize(sim, world, i);
                }
            }
            else if (distance > far && !targeted && IsQuiet(sim, world, s))
            {
                Dematerialize(sim, world, i);
            }
        }
    }

    /// <summary>True while settlement <paramref name="settlement"/> stands on the map (its state is <see cref="SettlementState.Active"/>).</summary>
    public static bool IsMaterialized(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        return StrategicSettlements.TryGet(world, settlement, out SettlementRecord record) && record.State == SettlementState.Active;
    }

    /// <summary>
    /// The camp layout of <paramref name="settlement"/>: the template of its race whose level is the highest at or below the
    /// settlement's; null when its race has none (no camp to put on the map, no raid of the player on it).
    /// </summary>
    public static SettlementTemplateDef? TemplateOf(ContentCatalog content, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(content);
        RaceDef race = FactionIds.RaceOf(content, settlement.Faction);
        SettlementTemplateDef? best = null;
        int bestLevel = -1;
        foreach (SettlementTemplateDef template in content.SettlementTemplates)
        {
            int level = string.Equals(template.Race, race.Id, StringComparison.Ordinal) ? race.LevelIndexOf(template.Level) : -1;
            if (level >= 0 && level <= settlement.Level && level > bestLevel)
            {
                (best, bestLevel) = (template, level);
            }
        }

        return best;
    }

    /// <summary>
    /// The garrison of materialized settlement <paramref name="settlement"/> on the map (see the class remarks), in entity
    /// order; empty when it is not materialized.
    /// </summary>
    public static List<EntityId> GarrisonOf(Simulation sim, GameWorld world, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        var garrison = new List<EntityId>();
        if (settlement.State != SettlementState.Active)
        {
            return garrison;
        }

        long radius = (long)sim.Content.Factions.MaterializeTiles * sim.Content.Factions.MaterializeTiles;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction != settlement.Faction || c.Hp <= 0 || (c.Flags & CombatantConditions.Downed) != 0 || world.PartyMembers.Has(owners[i])
                || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            long distance = Squared(p.TileX - settlement.X, p.TileY - settlement.Y);
            if (distance <= radius && NearestActive(world, settlement.Faction, p.TileX, p.TileY) == settlement.Id)
            {
                garrison.Add(owners[i]);
            }
        }

        return garrison;
    }

    /// <summary>The buildings of settlement <paramref name="settlement"/> on the map, in entity order.</summary>
    public static List<EntityId> BuildingsOf(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        var buildings = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> values = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Settlement == settlement)
            {
                buildings.Add(owners[i]);
            }
        }

        return buildings;
    }

    /// <summary>
    /// The fighters a garrison of <paramref name="points"/> raid points of <paramref name="race"/> at level index
    /// <paramref name="level"/> fields (see the class remarks), in the order they are picked, and the points they spend.
    /// </summary>
    public static (List<DefId> Units, int Spent) ComposeGarrison(ContentCatalog content, RaceDef race, int level, int points)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(race);
        var allowed = new List<(DefId Unit, int Weight, int Power)>();
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (entry.MinLevel <= level + 1 && content.TryGetId(entry.Unit, out DefId unit) && content.Get(unit) is UnitDef { Power: > 0, StructuresOnly: false } def
                && def.Hp > 0)
            {
                allowed.Add((unit, entry.Weight, def.Power));
            }
        }

        var counts = new int[allowed.Count];
        var units = new List<DefId>();
        int left = points;
        int spent = 0;
        while (units.Count < content.Raids.MaxFighters)
        {
            int pick = -1;
            for (int a = 0; a < allowed.Count; a++)
            {
                if (allowed[a].Power > left)
                {
                    continue;
                }

                // Lowest (count + 1) / weight first: (count_a + 1) × weight_pick < (count_pick + 1) × weight_a.
                if (pick < 0 || (long)(counts[a] + 1) * allowed[pick].Weight < (long)(counts[pick] + 1) * allowed[a].Weight)
                {
                    pick = a;
                }
            }

            if (pick < 0)
            {
                break;
            }

            counts[pick]++;
            units.Add(allowed[pick].Unit);
            left -= allowed[pick].Power;
            spent += allowed[pick].Power;
        }

        return (units, spent);
    }

    /// <summary>
    /// Quarter turns (clockwise on the map) that make a south-facing layout at (<paramref name="x"/>, <paramref name="y"/>)
    /// face (<paramref name="towardX"/>, <paramref name="towardY"/>): 0 south, 1 west, 2 north, 3 east.
    /// </summary>
    public static int FacingTurns(int x, int y, int towardX, int towardY)
    {
        long dx = towardX - x;
        long dy = towardY - y;
        if (Math.Abs(dy) >= Math.Abs(dx))
        {
            return dy >= 0 ? 0 : 2;
        }

        return dx < 0 ? 1 : 3;
    }

    /// <summary>Offset (<paramref name="dx"/>, <paramref name="dy"/>) turned by <paramref name="turns"/> quarter turns (south → west → north → east).</summary>
    public static (int Dx, int Dy) Turn(int dx, int dy, int turns) => (turns & 3) switch
    {
        0 => (dx, dy),
        1 => (-dy, dx),
        2 => (-dx, -dy),
        _ => (dy, -dx),
    };

    /// <summary>Puts settlement <paramref name="index"/> (of the table) on the map (see the class remarks).</summary>
    internal static void Materialize(Simulation sim, GameWorld world, int index)
    {
        ContentCatalog content = sim.Content;
        SettlementRecord s = world.Factions.SettlementsList[index];
        SettlementTemplateDef template = TemplateOf(content, s) ?? throw new InvalidOperationException($"Settlement {s.Id} has no camp layout.");
        (int towardX, int towardY) = Construction.GetTerritory(sim) is { } territory
            ? (territory.CenterX, territory.CenterY)
            : (world.Map.Start.X, world.Map.Start.Y);
        int turns = FacingTurns(s.X, s.Y, towardX, towardY);
        int placed = 0;
        foreach (TemplateBuildingDef entry in template.Buildings)
        {
            placed += Place(sim, world, s, entry, turns) ? 1 : 0;
        }

        world.Walls.Refresh(sim);
        (List<DefId> units, int spent) = ComposeGarrison(content, FactionIds.RaceOf(content, s.Faction), s.Level, s.Garrison);
        int fighters = SpawnGarrison(sim, world, s, template, turns, units);
        world.Factions.SettlementsList[index] = s with { State = SettlementState.Active, Garrison = s.Garrison - spent };
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory,
            "Settlement {id} of {faction} is on the map: {buildings} buildings, {fighters} fighters ({spent} points, {left} kept), facing {turns} quarter turns",
            LogField.Of("id", s.Id), LogField.Of("faction", FactionIds.NameOf(content, s.Faction)), LogField.Of("buildings", placed),
            LogField.Of("fighters", fighters), LogField.Of("spent", spent), LogField.Of("left", s.Garrison - spent), LogField.Of("turns", turns));
    }

    /// <summary>Takes settlement <paramref name="index"/> (of the table) off the map: survivors back to points (see the class remarks).</summary>
    internal static void Dematerialize(Simulation sim, GameWorld world, int index)
    {
        SettlementRecord s = world.Factions.SettlementsList[index];
        List<EntityId> garrison = GarrisonOf(sim, world, s);
        long points = 0;
        foreach (EntityId fighter in garrison)
        {
            points += sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit).Power;
        }

        int removed = RemoveFromMap(sim, world, s);
        int most = StrategicSettlements.LevelOf(sim.Content, s).Garrison;
        int garrisonPoints = (int)Math.Min(Math.Max(most, s.Garrison), s.Garrison + points);
        SettlementState state = s.StateUntilTick != FactionTable.Never && sim.Tick < s.StateUntilTick ? SettlementState.Plundered : SettlementState.Strategic;
        world.Factions.SettlementsList[index] = s with
        {
            State = state,
            Garrison = garrisonPoints,
            StateUntilTick = state == SettlementState.Plundered ? s.StateUntilTick : FactionTable.Never,
        };
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Settlement {id} leaves the map: {survivors} survivors give {points} points back, {removed} entities removed",
            LogField.Of("id", s.Id), LogField.Of("survivors", garrison.Count), LogField.Of("points", points), LogField.Of("removed", removed));
    }

    /// <summary>
    /// Removes every building and the garrison of <paramref name="settlement"/> from the map at once (the caller must not be
    /// iterating the stores) and returns how many entities went; the record is the caller's to change.
    /// </summary>
    internal static int RemoveFromMap(Simulation sim, GameWorld world, SettlementRecord settlement)
    {
        List<EntityId> garrison = GarrisonOf(sim, world, settlement);
        foreach (EntityId fighter in garrison)
        {
            sim.Entities.Destroy(fighter);
        }

        List<EntityId> buildings = BuildingsOf(world, settlement.Id);
        foreach (EntityId entity in buildings)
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

        world.Walls.Refresh(sim);
        return garrison.Count + buildings.Count;
    }

    // One building of the layout, turned; false (nothing placed) when its tiles are off the map or taken.
    private static bool Place(Simulation sim, GameWorld world, SettlementRecord s, TemplateBuildingDef entry, int turns)
    {
        ContentCatalog content = sim.Content;
        if (!content.TryGetId(entry.Building, out DefId defId) || content.Get(defId) is not BuildingDef def || entry.Level > def.Levels.Count)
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
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{building} of settlement {id} cannot be turned {turns} times; left out",
                LogField.Of("building", def.Id), LogField.Of("id", s.Id), LogField.Of("turns", turns));
            return false;
        }

        int x = s.X + Math.Min(ax, bx);
        int y = s.Y + Math.Min(ay, by);
        if (x < 0 || y < 0 || x + width > world.Size || y + height > world.Size)
        {
            return false;
        }

        EntityId entity = sim.Entities.Create();
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (!world.Tiles.TryOccupy(tx, ty, entity))
                {
                    ReleaseAll(world, entity, x, y, width, height);
                    sim.Entities.Destroy(entity);
                    sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{building} of settlement {id} at {x},{y}: tile {tx},{ty} is taken; left out",
                        LogField.Of("building", def.Id), LogField.Of("id", s.Id), LogField.Of("x", x), LogField.Of("y", y), LogField.Of("tx", tx),
                        LogField.Of("ty", ty));
                    return false;
                }
            }
        }

        BuildingLevelDef level = def.Levels[entry.Level - 1];
        world.Buildings.Add(entity, new Building(defId, entry.Level, BuildingState.Active, 0, x, y, rotation, Building.NoTarget, Building.NoTarget,
            Building.NoTarget, s.Id));
        if (level.Storage > 0)
        {
            world.Inventories.Add(entity, Heroes.Inventory.Create(level.Storage, 0));
        }

        Fortifications.OnCompleted(world, entity, level);
        return true;
    }

    private static void ReleaseAll(GameWorld world, EntityId entity, int x, int y, int width, int height)
    {
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                world.Tiles.Release(tx, ty, entity);
            }
        }
    }

    // The fighters on their posts (ranged on the ranged posts, melee on the others, in layout order), the rest on free
    // tiles around the center; returns how many stand.
    private static int SpawnGarrison(Simulation sim, GameWorld world, SettlementRecord s, SettlementTemplateDef template, int turns, List<DefId> units)
    {
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        var ranged = new Queue<int>();
        var melee = new Queue<int>();
        var taken = new HashSet<int>();
        foreach (TemplatePostDef post in template.Posts)
        {
            (int dx, int dy) = Turn(post.Dx, post.Dy, turns);
            int x = s.X + dx;
            int y = s.Y + dy;
            if (grid.Contains(x, y) && grid.IsPassable(x, y))
            {
                (string.Equals(post.Role, RangedRole, StringComparison.Ordinal) ? ranged : melee).Enqueue(grid.Index(x, y));
            }
        }

        List<int> spare = SpareTiles(world, grid, s);
        int spareAt = 0;
        int count = 0;
        foreach (DefId unit in units)
        {
            bool isRanged = sim.Content.Get<UnitDef>(unit).IsRanged;
            Queue<int> posts = isRanged ? ranged : melee;
            int tile = -1;
            while (posts.Count > 0 && tile < 0)
            {
                int candidate = posts.Dequeue();
                tile = taken.Add(candidate) ? candidate : -1;
            }

            while (tile < 0 && spareAt < spare.Count)
            {
                int candidate = spare[spareAt++];
                tile = taken.Add(candidate) ? candidate : -1;
            }

            if (tile < 0)
            {
                break;
            }

            EntityId fighter = CombatRules.Spawn(sim, unit, s.Faction, tile);
            if (fighter == EntityId.None)
            {
                continue;
            }

            CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, tile, EntityId.None, isRanged ? CombatStance.Hold : CombatStance.Defend,
                sim.Tick));
            count++;
        }

        return count;
    }

    // Passable tiles around the center, ring by ring, row by row.
    private static List<int> SpareTiles(GameWorld world, PassabilityGrid grid, SettlementRecord s)
    {
        var tiles = new List<int>();
        for (int ring = 0; ring <= SpawnRings; ring++)
        {
            for (int y = s.Y - ring; y <= s.Y + ring; y++)
            {
                for (int x = s.X - ring; x <= s.X + ring; x++)
                {
                    if (AgentMovement.Distance(x, y, s.X, s.Y) == ring && grid.Contains(x, y) && grid.IsPassable(x, y) && world.SiegeHooks.RaiseAt(grid.Index(x, y)) == 0)
                    {
                        tiles.Add(grid.Index(x, y));
                    }
                }
            }
        }

        return tiles;
    }

    // Neither the garrison nor the gate and hall took damage for the quiet ticks.
    private static bool IsQuiet(Simulation sim, GameWorld world, SettlementRecord s)
    {
        long quiet = sim.Content.Factions.DematerializeQuietTicks;
        foreach (EntityId fighter in GarrisonOf(sim, world, s))
        {
            long last = world.Combatants.Get(fighter).LastDamageTick;
            if (last != Combatant.NeverDamaged && sim.Tick - last < quiet)
            {
                return false;
            }
        }

        foreach (EntityId building in BuildingsOf(world, s.Id))
        {
            if (world.Durabilities.TryGet(building, out Durability d) && d.LastDamageTick != Durability.NeverDamaged && sim.Tick - d.LastDamageTick < quiet)
            {
                return false;
            }
        }

        return true;
    }

    // The materialized settlement of `faction` nearest to the tile (ties: the lower number); 0 for none.
    private static int NearestActive(GameWorld world, byte faction, int x, int y)
    {
        int best = 0;
        long bestDistance = long.MaxValue;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.Faction != faction || s.State != SettlementState.Active)
            {
                continue;
            }

            long distance = Squared(x - s.X, y - s.Y);
            if (distance < bestDistance)
            {
                (best, bestDistance) = (s.Id, distance);
            }
        }

        return best;
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
