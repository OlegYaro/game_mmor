using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Raids;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// The player's assault ladders and gate storms carried out (wave 5b-1, 06_siege_research §4.2; the orders are
/// <see cref="CommandOrders.Ladder"/> and <see cref="CommandOrders.Breach"/>). Everything follows from the saved orders and ladders.
/// </summary>
/// <remarks>
/// <para><b>Ladder</b> (<see cref="CombatOrderKind.Ladder"/>, the wall tile in <see cref="CombatOrder.Tile"/>): while no ladder leans
/// on that wall, its fighters walk to the foot (<see cref="LadderRules.FootTileOf(Simulation, int)"/>); the first of them standing
/// there whose unit places ladders sets one up (<see cref="LadderRules.TryPlace"/>) and pays <see cref="SiegeBalanceDef.LadderCost"/>
/// out of the storages — without it the carrier stops with <see cref="CommandOrders.NoLadderWood"/>. Once the ladder stands they climb
/// it to the wall tile (<see cref="StandTileOf"/>, the conduct of <see cref="Stances"/>); a fighter up on the wall is done: one of the
/// player's raid goes back to the raid's assault, anyone else holds there aggressively (it chases what it sees, down the stairs too).
/// A wall that is no longer an enemy's ends the order where the fighter stands.</para>
/// <para><b>Breach</b> (an <see cref="CombatOrderKind.Objective"/> of the player on a gate): once the gate is broken or gone, the order
/// ends the same way (a ram holds where it stands).</para>
/// <para>Runs in the raid system, before the fights; in entity order; nothing rolls.</para>
/// </remarks>
public static class LadderOrders
{
    /// <summary>True while a fighter carries out a ladder order or a storm of a gate (the raid system's work).</summary>
    internal static bool HasWork(GameWorld world)
    {
        ReadOnlySpan<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < orders.Length; i++)
        {
            if (orders[i].Kind == CombatOrderKind.Ladder || (orders[i] is { Kind: CombatOrderKind.Objective, ByPlayer: true }))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The ladder (being set up or standing) that leans on wall tile <paramref name="wallTile"/>, or <see cref="EntityId.None"/>.</summary>
    public static EntityId LadderAt(GameWorld world, int wallTile)
    {
        ArgumentNullException.ThrowIfNull(world);
        ReadOnlySpan<EntityId> owners = world.Ladders.Entities;
        Span<Ladder> values = world.Ladders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].WallTile == wallTile)
            {
                return owners[i];
            }
        }

        return EntityId.None;
    }

    /// <summary>The foot of the ladder against <paramref name="wallTile"/>: the standing one's, else where one would stand; -1 when none can.</summary>
    public static int FootOf(Simulation sim, GameWorld world, int wallTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        EntityId ladder = LadderAt(world, wallTile);
        return ladder != EntityId.None ? world.Ladders.Get(ladder).FootTile : LadderRules.FootTileOf(sim, wallTile);
    }

    /// <summary>
    /// Where a fighter under the ladder order <paramref name="order"/> goes now: the wall tile once its ladder stands, else the
    /// ladder's foot; -1 when there is none (the order then ends in the next raid tick).
    /// </summary>
    internal static int StandTileOf(Simulation sim, GameWorld world, CombatOrder order)
    {
        EntityId ladder = LadderAt(world, order.Tile);
        if (ladder != EntityId.None)
        {
            Ladder l = world.Ladders.Get(ladder);
            return l.State == LadderState.Up ? order.Tile : l.FootTile;
        }

        return LadderRules.FootTileOf(sim, order.Tile);
    }

    /// <summary>The ladders are set up, the climbers that made it and the storms of broken gates are done (see the class remarks).</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<(EntityId Fighter, CombatOrder Order)>? work = null;
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (orders[i].Kind == CombatOrderKind.Ladder || orders[i] is { Kind: CombatOrderKind.Objective, ByPlayer: true })
            {
                (work ??= []).Add((owners[i], orders[i]));
            }
        }

        if (work is null)
        {
            return;
        }

        int size = world.Size;
        var placedAt = new HashSet<int>();
        foreach ((EntityId fighter, CombatOrder order) in work)
        {
            // Iteration 2 (Б8, 3b-4): a fighter of a broken squad runs to its rally point and takes no order until it rallied; its ladder
            // order waits (it used to pull the runner back to the foot, where it set the ladder up again and again without climbing it).
            if (!CombatRules.IsAlive(sim, fighter) || !sim.Positions.TryGet(fighter, out Position p) || Squads.IsFleeing(world, fighter))
            {
                continue;
            }

            int own = (p.TileY * size) + p.TileX;
            if (order.Kind == CombatOrderKind.Objective)
            {
                if (!world.Buildings.Has(order.Target) || !world.Walls.IsWhole(order.Target))
                {
                    Finish(sim, world, fighter, own, "gate_open");
                }

                continue;
            }

            WallTile wall = world.Walls.Layer.At(order.Tile);
            if (wall.Kind is not (WallTileKind.Wall or WallTileKind.Tower) || wall.Side == Pathfinding.PathSides.Of(world.Combatants.Get(fighter).Faction))
            {
                Finish(sim, world, fighter, own, "wall_gone");
                continue;
            }

            EntityId ladder = LadderAt(world, order.Tile);
            if (ladder != EntityId.None)
            {
                if (world.Ladders.Get(ladder).State == LadderState.Up && world.SiegeHooks.RaiseAt(own) >= 2)
                {
                    Finish(sim, world, fighter, own, "climbed");
                }

                continue;
            }

            int foot = LadderRules.FootTileOf(sim, order.Tile);
            if (foot < 0)
            {
                Finish(sim, world, fighter, own, "no_foot");
                continue;
            }

            if (world.Movers.TryGet(fighter, out Heroes.Mover mover) && mover.IsMoving && mover.Goal != foot && own != foot)
            {
                // The ladder it was climbing is gone: back to the foot for the next one, not the long way round to the wall top.
                world.Movers.Get(fighter) = AgentMovement.TryPlan(sim, world, fighter, foot, 0, sprint: false, out Heroes.Mover planned) ? planned : Heroes.Mover.Idle;
                continue;
            }

            if (own != foot || placedAt.Contains(order.Tile) || sim.Content.Get(world.Combatants.Get(fighter).Unit) is not UnitDef { PlacesLadders: true })
            {
                continue; // walking there, or waiting for the carrier
            }

            Place(sim, world, fighter, order, placedAt);
        }
    }

    // The carrier at the foot sets the ladder up and pays for it, or stops for want of wood.
    private static void Place(Simulation sim, GameWorld world, EntityId carrier, CombatOrder order, HashSet<int> placedAt)
    {
        IReadOnlyList<ItemAmountDef> cost = sim.Content.Siege.LadderCost ?? [];
        if (LadderRules.CheckPlace(sim, carrier, order.Tile, out _) is { } refusal)
        {
            sim.Log.Write(sim.Tick, LogLevel.Debug, Fortifications.LogCategory, "{carrier} waits to set a ladder: {reason}", LogField.Of("carrier", carrier.ToString()),
                LogField.Of("reason", refusal));
            return;
        }

        // Step 4, wave 4.10 (A3-19): a member of a campaign with a wagon train pays out of the train's siege stock.
        if (cost.Count > 0 && !(Raids.WagonRules.TryPay(sim, carrier, cost, spend: false) ?? Construction.CanPay(sim, cost)))
        {
            Position p = sim.Positions.Get(carrier);
            world.AddCombatEvent(sim.Tick, CombatEventKind.OrderSkipped, carrier, EntityId.None, CommandLadderCommand.KindName, CommandOrders.NoLadderWood, p.TileX, p.TileY);
            Finish(sim, world, carrier, (p.TileY * world.Size) + p.TileX, CommandOrders.NoLadderWood);
            return;
        }

        if (LadderRules.TryPlace(sim, carrier, order.Tile) == EntityId.None)
        {
            return;
        }

        if (cost.Count > 0 && Raids.WagonRules.TryPay(sim, carrier, cost, spend: true) is null)
        {
            BuildingRules.Spend(sim, cost);
        }

        placedAt.Add(order.Tile);
        world.Walls.Refresh(sim);
    }

    // The order is done: a fighter of the player's raid goes back to the assault, anyone else holds where it stands (aggressive, an
    // engine plainly).
    private static void Finish(Simulation sim, GameWorld world, EntityId fighter, int own, string why)
    {
        if (world.PartyMembers.TryGet(fighter, out PartyMember member) && PlayerRaidRules.TryGetParty(world, out Factions.PartyRecord party) && member.Party == party.Id)
        {
            CombatRules.ClearOrder(sim, fighter);
        }
        else
        {
            bool engine = sim.Content.Get(world.Combatants.Get(fighter).Unit) is UnitDef { Engine: not null };
            CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, own, EntityId.None, engine ? CombatStance.Hold : CombatStance.Aggressive, sim.Tick,
                ByPlayer: true));
        }

        sim.Log.Write(sim.Tick, LogLevel.Debug, Fortifications.LogCategory, "{fighter}'s siege order ends: {why}", LogField.Of("fighter", fighter.ToString()),
            LogField.Of("why", why));
    }
}
