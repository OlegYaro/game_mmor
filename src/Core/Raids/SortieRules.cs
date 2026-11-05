using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Siege;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// A faction camp's sortie against a siege engine at its gate (wave 5b-1, 06_siege_research §2.2 «Вылазка», <see cref="SortieDef"/>):
/// the player's ram is no fighter and strikes nobody, so the camp's soldiers go out after it.
/// </summary>
/// <remarks>
/// <para>Every raid tick, for every living engine of the player on the map, the camps on the map with a gate within
/// <see cref="SortieDef.RadiusTiles"/> of it — unless the engine is escorted (as many of the player's fighters within
/// <see cref="SortieDef.EscortTiles"/> as the sortie would have) — send melee fighters of their garrison standing at their posts (a hold order),
/// nearest to the engine first (then entity order), until <see cref="SortieDef.SharePermille"/> of the camp's melee fighters (at
/// least one, at most <see cref="SortieDef.MaxFighters"/>) go for it. A sortie fighter carries an attack order on the engine that
/// remembers its post in <see cref="CombatOrder.Tile"/> (an attack of the player names no tile): when the engine falls the fight
/// sends it back to hold that post (<see cref="CombatRules"/>), and when the engine leaves the gate's reach this tick does. The
/// first fighter sent out tells it (<see cref="CombatEventKind.Sortie"/>). Nothing rolls; the player's own sortie is an attack
/// order on the engine.</para>
/// <para>A ladder of the player against a camp's wall — or carried to it: the carriers are seen coming — draws
/// <see cref="SortieDef.LadderDefenders"/> melee fighters of the camp from their posts onto the wall tile it leans on (nearest first): they hold there, drop stones on the climbers and push the empty ladder off — the
/// answer the player's alarm gives the raiders' ladders (<see cref="AlarmRules"/>). They stay on the wall afterwards.</para>
/// </remarks>
public static class SortieRules
{
    /// <summary>True when a camp may sortie now (sorties in the data and an engine of the player on the map) or a sortie is still out.</summary>
    internal static bool HasWork(Simulation sim, GameWorld world)
    {
        if (sim.Content.Siege.Sortie is null)
        {
            return false;
        }

        if (sim.Content.Siege.Sortie.LadderDefenders > 0 && (world.Ladders.Count > 0 || Siege.LadderOrders.HasWork(world)))
        {
            return true; // a ladder may lean on a camp's wall, or be carried to it
        }

        if (RazeRules.HasWork(world) || CampaignRules.TryGetCampSortie(sim, world, out _, out _))
        {
            return true; // wave 5b-2: a hut is being razed, or a field camp stands before its target long enough
        }

        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Faction == FactionIds.Player ? IsEngineOnMap(sim, owners[i], values[i]) : IsOnSortie(world, owners[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="fighter"/> is out on a sortie (an attack order of an AI that remembers its post).</summary>
    public static bool IsOnSortie(GameWorld world, EntityId fighter)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.CombatOrders.TryGet(fighter, out CombatOrder order) && order is { Kind: CombatOrderKind.Attack, ByPlayer: false } && order.Tile >= 0;
    }

    /// <summary>The sorties go out and come back (see the class remarks).</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        SortieDef rules = sim.Content.Siege.Sortie!;
        var engines = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Faction == FactionIds.Player && IsEngineOnMap(sim, owners[i], values[i]))
            {
                engines.Add(owners[i]);
            }
        }

        var drawn = new HashSet<(int Settlement, EntityId Engine)>();
        foreach (EntityId engine in engines)
        {
            Position at = sim.Positions.Get(engine);
            foreach (int settlement in CampsNear(world, at.TileX, at.TileY, rules.RadiusTiles))
            {
                if (SendOut(sim, world, settlement, engine, rules))
                {
                    drawn.Add((settlement, engine));
                }
            }
        }

        // Wave 5b-2 (С26, С27): the razers of a hut draw a sortie of its camp, escorted or not, and so does a field camp that has
        // stood before its target long enough.
        foreach ((int settlement, EntityId lure) in Lures(sim, world))
        {
            if (SendOut(sim, world, settlement, lure, rules, escortHolds: false))
            {
                drawn.Add((settlement, lure));
            }
        }

        CallBack(sim, world, drawn);
        if (rules.LadderDefenders > 0)
        {
            ManTheLadders(sim, world, rules.LadderDefenders);
        }
    }

    // Every ladder against a camp's wall, and every wall the player's ladder carriers go for, draws up to `wanted` melee fighters of
    // the camp onto that wall tile (they hold there: drop stones on the climbers and push the ladder off when it is empty), nearest
    // first, from those standing at their posts; in wall tile order.
    private static void ManTheLadders(Simulation sim, GameWorld world, int wanted)
    {
        int size = world.Size;
        ReadOnlySpan<EntityId> ladders = world.Ladders.Entities;
        Siege.Ladder[] values = world.Ladders.Values.ToArray();
        var tops = new List<int>();
        for (int i = 0; i < ladders.Length; i++)
        {
            AddTop(world, tops, values[i].WallTile);
        }

        // The carriers are seen coming: a wall a ladder order of the player names is manned before the ladder stands.
        ReadOnlySpan<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < orders.Length; i++)
        {
            if (orders[i].Kind == CombatOrderKind.Ladder)
            {
                AddTop(world, tops, orders[i].Tile);
            }
        }

        tops.Sort();

        foreach (int top in tops)
        {
            WallTile wall = world.Walls.Layer.At(top);
            if (!world.Buildings.TryGet(wall.Owner, out Building b) || !StrategicSettlements.TryGet(world, b.Settlement, out SettlementRecord camp)
                || !FactionRules.IsHostile(sim, camp.Faction, FactionIds.Player))
            {
                continue;
            }

            int manned = 0;
            var ready = new List<(int Distance, EntityId Fighter)>();
            foreach (EntityId fighter in SettlementMaterializer.GarrisonOf(sim, world, camp))
            {
                Combatant c = world.Combatants.Get(fighter);
                if (c.Hp <= 0 || sim.Content.Get<UnitDef>(c.Unit) is not { IsRanged: false, StructuresOnly: false } || !world.CombatOrders.TryGet(fighter, out CombatOrder order)
                    || order.Kind != CombatOrderKind.Hold || !sim.Positions.TryGet(fighter, out Position p))
                {
                    continue;
                }

                if (order.Tile == top)
                {
                    manned++;
                }
                else if (!tops.Contains(order.Tile))
                {
                    ready.Add((AgentMovement.Distance(p.TileX, p.TileY, top % size, top / size), fighter));
                }
            }

            ready.Sort((a, x) => a.Distance != x.Distance ? a.Distance.CompareTo(x.Distance) : a.Fighter.Index.CompareTo(x.Fighter.Index));
            for (int k = 0; k < ready.Count && manned < wanted; k++)
            {
                if (CombatRules.SetOrder(sim, ready[k].Fighter, new CombatOrder(CombatOrderKind.Hold, top, EntityId.None, CombatStance.Hold, sim.Tick)))
                {
                    world.Movers.Get(ready[k].Fighter) = AgentMovement.TryPlan(sim, world, ready[k].Fighter, top, 0, sprint: false, out Heroes.Mover planned)
                        ? planned : Heroes.Mover.Idle;
                    manned++;
                }
            }
        }
    }

    // The settlements (other than the player's) with a gate tile within `radius` of (x, y), by ascending number.
    private static SortedSet<int> CampsNear(GameWorld world, int x, int y, int radius)
    {
        var camps = new SortedSet<int>();
        int size = world.Size;
        foreach ((int tile, WallTile entry) in world.Walls.Layer.Tiles)
        {
            if (entry.Kind == WallTileKind.Gate && AgentMovement.Distance(x, y, tile % size, tile / size) <= radius
                && world.Buildings.TryGet(entry.Owner, out Building b) && b.Settlement != Building.PlayerSettlement)
            {
                camps.Add(b.Settlement);
            }
        }

        return camps;
    }

    // Wave 5b-2: what draws a sortie besides an engine — every fighter of the player razing a hut (its camp's), then the member of a
    // campaign its target sorties against from the field camp; in that order, entity order within.
    private static List<(int Settlement, EntityId Lure)> Lures(Simulation sim, GameWorld world)
    {
        var lures = new List<(int, EntityId)>();
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (orders[i].Kind == CombatOrderKind.Raze && RazeRules.IsRazing(sim, owners[i]) && world.Buildings.TryGet(orders[i].Target, out Building hut))
            {
                lures.Add((hut.Settlement, owners[i]));
            }
        }

        if (CampaignRules.TryGetCampSortie(sim, world, out int settlement, out EntityId target))
        {
            lures.Add((settlement, target));
        }

        return lures;
    }

    // Melee fighters of the camp at their posts go for the engine until the sortie is as large as the rules allow; false when the camp
    // does not sortie against it (not hostile, nobody to send, or the engine is escorted — wave 5b-2: a lure draws it all the same), and a
    // sortie out then comes back.
    private static bool SendOut(Simulation sim, GameWorld world, int settlement, EntityId engine, SortieDef rules, bool escortHolds = true)
    {
        if (!StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) || !FactionRules.IsHostile(sim, camp.Faction, FactionIds.Player))
        {
            return false;
        }

        List<EntityId> garrison = SettlementMaterializer.GarrisonOf(sim, world, camp);
        int melee = 0;
        int already = 0;
        var ready = new List<(int Distance, EntityId Fighter, int Post)>();
        Position at = sim.Positions.Get(engine);
        foreach (EntityId fighter in garrison)
        {
            Combatant c = world.Combatants.Get(fighter);
            if (c.Hp <= 0 || sim.Content.Get<UnitDef>(c.Unit) is not { IsRanged: false, StructuresOnly: false })
            {
                continue;
            }

            melee++;
            if (!world.CombatOrders.TryGet(fighter, out CombatOrder order))
            {
                continue;
            }

            if (order is { Kind: CombatOrderKind.Attack, ByPlayer: false } && order.Target == engine && order.Tile >= 0)
            {
                already++;
                continue;
            }

            if (order.Kind == CombatOrderKind.Hold && sim.Positions.TryGet(fighter, out Position p))
            {
                int post = order.Tile >= 0 ? order.Tile : (p.TileY * world.Size) + p.TileX;
                ready.Add((AgentMovement.Distance(p.TileX, p.TileY, at.TileX, at.TileY), fighter, post));
            }
        }

        int wanted = Math.Min(rules.MaxFighters, Math.Max(1, melee * rules.SharePermille / 1000));
        if (melee == 0 || (escortHolds && Escort(sim, world, engine, rules.EscortTiles) >= wanted))
        {
            return false; // an escorted ram is met at the gate
        }

        if (already >= wanted || ready.Count == 0)
        {
            return true;
        }

        ready.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Fighter.Index.CompareTo(b.Fighter.Index));
        int sent = 0;
        for (int k = 0; k < ready.Count && already + sent < wanted; k++)
        {
            if (CombatRules.SetOrder(sim, ready[k].Fighter, new CombatOrder(CombatOrderKind.Attack, ready[k].Post, engine, CombatStance.Aggressive, sim.Tick)))
            {
                sent++;
            }
        }

        if (sent > 0 && already == 0)
        {
            world.AddCombatEvent(sim.Tick, CombatEventKind.Sortie, engine, EntityId.None, string.Empty,
                sent.ToString(System.Globalization.CultureInfo.InvariantCulture), at.TileX, at.TileY);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Settlement {settlement} sorties with {count} fighters against {engine}",
                LogField.Of("settlement", settlement), LogField.Of("count", sent), LogField.Of("engine", engine.ToString()));
        }

        return true;
    }

    // A wall tile of a faction settlement (an enemy's ladder leans on it or is carried to it), once.
    private static void AddTop(GameWorld world, List<int> tops, int tile)
    {
        WallTile wall = world.Walls.Layer.At(tile);
        if (wall.Side == Pathfinding.PathSide.Ai && world.Buildings.TryGet(wall.Owner, out Building b) && b.Settlement != Building.PlayerSettlement && !tops.Contains(tile))
        {
            tops.Add(tile);
        }
    }

    // A sortie fighter whose engine no longer stands at its camp's gate walks back to hold its post.
    private static void CallBack(Simulation sim, GameWorld world, HashSet<(int Settlement, EntityId Engine)> drawn)
    {
        List<EntityId>? back = null;
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            CombatOrder order = orders[i];
            if (order is not { Kind: CombatOrderKind.Attack, ByPlayer: false } || order.Tile < 0 || !world.Combatants.TryGet(owners[i], out Combatant c)
                || c.Faction == FactionIds.Player)
            {
                continue;
            }

            int settlement = SettlementOfFighter(sim, world, owners[i], c.Faction);
            if (!CombatRules.IsAlive(sim, order.Target) || !drawn.Contains((settlement, order.Target)))
            {
                (back ??= []).Add(owners[i]);
            }
        }

        foreach (EntityId fighter in back ?? [])
        {
            CombatOrder order = world.CombatOrders.Get(fighter);
            CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, order.Tile, EntityId.None, CombatStance.Defend, sim.Tick));
            world.Movers.Get(fighter) = AgentMovement.TryPlan(sim, world, fighter, order.Tile, 0, sprint: false, out Heroes.Mover planned) ? planned : Heroes.Mover.Idle;
        }
    }

    // The camp a garrison fighter belongs to: the active settlement of its faction nearest to it (sorties only leave camps on the map).
    private static int SettlementOfFighter(Simulation sim, GameWorld world, EntityId fighter, byte faction)
    {
        Position p = sim.Positions.Get(fighter);
        return StrategicSettlements.TryGetNearest(world, faction, p.TileX, p.TileY, out SettlementRecord s, r => r.State == SettlementState.Active && !r.IsSubjugated) ? s.Id : 0;
    }

    // The fighters of the engine's side (no engines, no villagers) standing within `tiles` of it.
    private static int Escort(Simulation sim, GameWorld world, EntityId engine, int tiles)
    {
        Position at = sim.Positions.Get(engine);
        byte side = world.Combatants.Get(engine).Faction;
        int count = 0;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction == side && c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0 && owners[i] != engine
                && sim.Content.Get(c.Unit) is UnitDef { Engine: null, Flees: false } && !Combatants.IsVillager(sim, owners[i])
                && sim.Positions.TryGet(owners[i], out Position p) && AgentMovement.Distance(p.TileX, p.TileY, at.TileX, at.TileY) <= tiles)
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsEngineOnMap(Simulation sim, EntityId entity, in Combatant c) =>
        c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0 && sim.Positions.Has(entity)
        && sim.Content.Get(c.Unit) is UnitDef { Engine: not null };
}
