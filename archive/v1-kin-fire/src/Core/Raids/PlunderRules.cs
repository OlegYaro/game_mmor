using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;
using Core.Siege;

namespace Core.Raids;

/// <summary>
/// What the player's raid does to a faction camp (FR-WAR-10, FR-FAC-04, e2, ADR 0014 ж; slice C6): the plunder and the
/// destruction. Called by <see cref="PlayerRaidRules"/> in the <c>raid</c> system while the raid is engaged.
/// </summary>
/// <remarks>
/// <para><b>Plunder</b> (aim <c>plunder</c>): in the first tick in which the camp's garrison
/// (<see cref="SettlementMaterializer.GarrisonOf"/>) has fallen (no melee fighter of it lives within the plunder radius:
/// archers do not hold the camp, P-126) and a member of the raid stands within the layout's
/// <see cref="SettlementTemplateDef.PlunderRadiusTiles"/> of the center, the plunder starts and ends
/// <see cref="SettlementTemplateDef.PlunderTicks"/> later (4 game hours,
/// <see cref="SettlementRecord.PlunderEndTick"/>). With nobody of the raid near, it starts over. At its end the treasury
/// (gold) and the layout's <see cref="SettlementTemplateDef.PlunderLoot"/> (a uniform count of each in its range, rolled
/// from the <c>raid</c> stream in layout order) go to the player's storages, what does not fit to the hero's backpack, the
/// rest is lost; the relation with the faction gets <see cref="FactionBalanceDef.PlunderReason"/> (−50); the treasury is
/// empty and the camp sends no raid for <see cref="FactionBalanceDef.PlunderRecoveryDays"/> days
/// (<see cref="SettlementRecord.StateUntilTick"/>; it stays on the map while the hero is near). The raid ends.</para>
/// <para><b>Burning</b> (step 4, wave 4.13, A3-21: «Разорить» on a camp still recovering from the last plunder, <see cref="Burns"/>; before it the
/// aim <c>destroy</c>): the fighters strike the camp's hall (the building whose level defends as a
/// <c>hall</c>) like a gate (<see cref="Fortifications.TryStrikeGate"/>). At 0 the camp is destroyed: the relation gets
/// <see cref="FactionBalanceDef.DestroyReason"/> (−80), its buildings burn (<see cref="Burn"/>: a picture only) and leave the map with
/// what is left of its garrison, the
/// record is <see cref="SettlementState.Destroyed"/> with no garrison and no treasury (it sends no raid any more), and the
/// faction plans its retaliation 3–7 days ahead (<see cref="RaidDecision.ScheduleRetaliation"/>, ×1.5). The raid ends.</para>
/// <para><b>Take</b> (aim <c>take</c>, step 4 wave 4.13; the subjugation of wave 6 before): the hold of <see cref="TakeRules"/>, started and stopped
/// like the plunder (the same <see cref="SettlementRecord.PlunderEndTick"/>).</para>
/// </remarks>
public static class PlunderRules
{
    /// <summary>
    /// True while a camp «Разорить» aims at is still recovering from the last plunder (step 4, wave 4.13, A3-21): this time it is burnt — the hall is
    /// the target and its fall destroys the camp (the old aim <c>destroy</c>); a fresh camp is plundered.
    /// </summary>
    public static bool Burns(Simulation sim, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return camp.AssaultMode == AssaultMode.Plunder && Recovering(sim, camp);
    }

    /// <summary>True while <paramref name="camp"/> recovers from a plunder (its <see cref="SettlementRecord.StateUntilTick"/> lies ahead).</summary>
    public static bool Recovering(Simulation sim, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return camp.StateUntilTick != FactionTable.Never && sim.Tick < camp.StateUntilTick;
    }

    /// <summary>Defense kind of a camp's hall.</summary>
    public const string HallKind = "hall";

    /// <summary>End reason of a raid whose plunder is done.</summary>
    public const string Plundered = "plundered";

    /// <summary>End reason of a raid that destroyed its camp.</summary>
    public const string Destroyed = "destroyed";

    /// <summary>End reason of a raid that held its camp until it was taken (wave 6: subjugated; step 4, wave 4.13, <see cref="TakeRules"/>).</summary>
    public const string Subjugated = "subjugated";

    /// <summary>The plunder and destruction step of the engaged raid <paramref name="party"/> on settlement index <paramref name="index"/>.</summary>
    internal static void Update(Simulation sim, GameWorld world, PartyRecord party, int index, List<EntityId> members)
    {
        SettlementRecord camp = world.Factions.SettlementsList[index];
        EntityId hall = HallOf(sim, world, camp.Id);
        if (hall != EntityId.None && world.Durabilities.TryGet(hall, out Durability durability) && durability.Hp == 0)
        {
            Destroy(sim, world, index);
            PlayerRaidRules.End(sim, world, Destroyed);
            return;
        }

        if (camp.AssaultMode is not (AssaultMode.Plunder or AssaultMode.Take) || SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return;
        }

        if (camp.AssaultMode == AssaultMode.Take)
        {
            TakeRules.UpdateHold(sim, world, index, template, members); // wave 6, step 4 wave 4.13: the hold runs like the plunder
            return;
        }

        if (Burns(sim, camp))
        {
            return; // step 4, wave 4.13: a plundered camp is burnt — its hall falls (above), no second plunder
        }

        bool near = AnyWithin(sim, members, camp, template.PlunderRadiusTiles);
        if (camp.PlunderEndTick == FactionTable.Never)
        {
            if (near && !GarrisonHolds(sim, world, camp, template.PlunderRadiusTiles))
            {
                // Step 4, wave 4.14 (A3-33): the chief's hall is the stronghold's final — once he runs, fell, fled or yielded no hours of plunder.
                long end = sim.Tick + (ChiefHallRules.HoldIsOver(sim, world, camp) ? 0 : template.PlunderTicks);
                world.Factions.SettlementsList[index] = camp with { PlunderEndTick = end };
                world.AddFactionEvent(sim.Tick, FactionEventKind.PlunderStarted, camp.Faction, camp.Id, string.Empty, 0, 0, CompassDirection.North, end);
                sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The garrison of settlement {id} has fallen: the plunder ends at tick {end}",
                    LogField.Of("id", camp.Id), LogField.Of("end", end));
            }

            return;
        }

        if (!near)
        {
            world.Factions.SettlementsList[index] = camp with { PlunderEndTick = FactionTable.Never };
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Nobody of the raid is at settlement {id}: the plunder stops", LogField.Of("id", camp.Id));
            return;
        }

        if (sim.Tick >= camp.PlunderEndTick)
        {
            Plunder(sim, world, index, template);
            PlayerRaidRules.End(sim, world, Plundered);
        }
    }

    /// <summary>
    /// Step 4, wave 4.11 (A3-05, <see cref="SiegeDayRules"/>): the garrison of settlement index <paramref name="index"/> surrendered to the
    /// envoys of the player's campaign; the camp is taken by its aim without a storm — plundered (the garrison lays down its arms first), burnt
    /// (a plundered one, <see cref="Burns"/>) or taken — and the campaign ends as it would after a storm.
    /// </summary>
    internal static void Surrender(Simulation sim, GameWorld world, int index)
    {
        SettlementRecord camp = world.Factions.SettlementsList[index];
        ChiefHallRules.Yield(sim, world, camp.Id); // step 4, wave 4.14 (A3-33): a stronghold's chief yields with his garrison
        switch (camp.AssaultMode)
        {
            case AssaultMode.Plunder when Burns(sim, camp):
                Destroy(sim, world, index);
                PlayerRaidRules.End(sim, world, Destroyed);
                break;
            case AssaultMode.Take:
                TakeRules.Take(sim, world, index);
                PlayerRaidRules.End(sim, world, Subjugated);
                break;
            case AssaultMode.Plunder when SettlementMaterializer.TemplateOf(sim.Content, camp) is { } template:
                SettlementMaterializer.StandDown(sim, world, index);
                Plunder(sim, world, index, template);
                PlayerRaidRules.End(sim, world, Plundered);
                break;
        }
    }

    /// <summary>The hall of settlement <paramref name="settlement"/> on the map (the first in entity order), or <see cref="EntityId.None"/>.</summary>
    public static EntityId HallOf(Simulation sim, GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == settlement && SiegeHooks.WorkingLevel(sim.Content, buildings[i])?.Defense is { Kind: HallKind })
            {
                return owners[i];
            }
        }

        return EntityId.None;
    }

    /// <summary>
    /// The tiles next to building <paramref name="building"/> (its eight-neighbourhood ring) that the player's fighters can
    /// stand on, nearest to <paramref name="fromTile"/> first (squared distance, then tile index); all by tile index without one.
    /// </summary>
    public static IReadOnlyList<int> TilesAround(Simulation sim, GameWorld world, EntityId building, int fromTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        Building b = world.Buildings.Get(building);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        PassabilityGrid grid = world.PathfinderFor(PathSide.Player).Grid;
        int size = world.Size;
        int fx = fromTile >= 0 ? fromTile % size : b.X;
        int fy = fromTile >= 0 ? fromTile / size : b.Y;
        var tiles = new List<(long Distance, int Tile)>();
        for (int y = b.Y - 1; y <= b.Y + height; y++)
        {
            for (int x = b.X - 1; x <= b.X + width; x++)
            {
                bool ring = x == b.X - 1 || x == b.X + width || y == b.Y - 1 || y == b.Y + height;
                if (ring && grid.Contains(x, y) && grid.IsPassable(x, y))
                {
                    long dx = x - fx;
                    long dy = y - fy;
                    tiles.Add((fromTile >= 0 ? (dx * dx) + (dy * dy) : 0, grid.Index(x, y)));
                }
            }
        }

        tiles.Sort();
        return tiles.ConvertAll(t => t.Tile);
    }

    /// <summary>
    /// The whole hall of another side whose building <paramref name="self"/>'s objective order names and next to which it
    /// stands (Chebyshev 1 from the footprint), or <see cref="EntityId.None"/>: the fighter strikes it like a gate
    /// (<see cref="Fortifications.TryStrikeGate"/>).
    /// </summary>
    internal static EntityId HallInFront(Simulation sim, GameWorld world, EntityId self, PathSide side, int ownTile)
    {
        if (!world.CombatOrders.TryGet(self, out CombatOrder order) || order.Kind != CombatOrderKind.Objective || order.Target == EntityId.None
            || !world.Buildings.TryGet(order.Target, out Building b) || SiegeHooks.SideOfSettlement(b.Settlement) == side
            || !world.Durabilities.TryGet(order.Target, out Durability d) || d.Hp <= 0
            || SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is not { Kind: HallKind })
        {
            return EntityId.None;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int x = ownTile % world.Size;
        int y = ownTile / world.Size;
        bool next = x >= b.X - 1 && x <= b.X + width && y >= b.Y - 1 && y <= b.Y + height;
        return next ? order.Target : EntityId.None;
    }

    // The plunder is done: loot to the player, −50, treasury empty, the camp recovers. Iteration 2 (Б21): the loot comes home through
    // the battle port; with an assault theatre on the camp its result writes the relation and the chief's fame.
    private static void Plunder(Simulation sim, GameWorld world, int index, SettlementTemplateDef template)
    {
        ContentCatalog content = sim.Content;
        SettlementRecord camp = world.Factions.SettlementsList[index];
        ChiefHallRules.OnFell(sim, world, camp.Id); // step 4, wave 4.14 (A3-33): the hall is won before the milestones are counted
        var lines = new List<(string Item, int Count)>();
        if (camp.Treasury > 0)
        {
            lines.Add((Economy.FoodSupply.TaxItem, camp.Treasury));
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Raid];
        foreach (PlunderLootDef loot in template.PlunderLoot)
        {
            int count = loot.Min + rng.NextInt(loot.Max - loot.Min + 1);
            if (count > 0)
            {
                lines.Add((loot.Item, count));
            }
        }

        // Wave 1b (ECO-012): the camp's treasury and its gold go into the settlement's; the goods into the storages, then the backpack.
        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        int total = 0;
        int gold = 0;
        foreach ((string itemId, int count) in lines)
        {
            bool isGold = string.Equals(itemId, Economy.FoodSupply.TaxItem, StringComparison.Ordinal);
            int delivered = isGold ? city.DeliverGold(count) : content.TryGetId(itemId, out DefId item) ? city.Deliver(item, count) : 0;
            total += delivered;
            gold += isGold ? delivered : 0;
        }

        CampaignRules.OnPlundered(world, gold, total - gold); // wave 5b-2: the campaign's report
        WagonRules.OnPlundered(sim, world); // step 4, wave 4.10 (A3-19): the camp's food goes onto the train
        LootRules.OnHolderTaken(sim, world, camp.Id); // step 3b, wave 3б.13 (A2-18): what its raids carried off comes back, with more
        Siege.Engines.EngineTrophies.TakeFrom(sim, world, camp); // wave 4a (Б20): the camp's engine blueprint, its rams and mantlets
        Heroes.WarTrophyRules.OnCampFell(sim, world, camp); // step 4, wave 4.18 (A3-30): the camp's banner in the hall

        // Step 3b, wave 3б.9 (A2-17): a stand taken brings the fame of its own deed and no relation mark (its clan's answer is its week of peace).
        string deed = camp.IsStand ? Heroes.ChiefDeeds.StandTaken : Heroes.ChiefDeeds.CampPlundered;
        DefId reason = !camp.IsStand && content.TryGetId(content.Factions.PlunderReason, out DefId plunderReason) ? plunderReason : default;
        bool covered = Battle.BattleRules.OnTaken(sim, camp.Id, deed, reason);
        if (!covered && reason.Value > 0)
        {
            RelationRules.Add(sim, FactionIds.Player, camp.Faction, reason, camp.Id);
        }

        long recovery = (long)content.Factions.PlunderRecoveryDays * sim.Calendar.TicksPerDay;
        world.Factions.SettlementsList[index] = camp with
        {
            Treasury = 0,
            StateUntilTick = sim.Tick + recovery,
            AssaultMode = AssaultMode.None,
            PlunderEndTick = FactionTable.Never,
        };
        world.AddFactionEvent(sim.Tick, FactionEventKind.SettlementPlundered, camp.Faction, camp.Id, string.Empty, total, camp.Treasury,
            CompassDirection.North, 0);
        AbductionRules.OnHolderTaken(sim, world, camp.Id); // step 3b, wave 3б.11 (A2-19): who they held comes home
        if (!covered)
        {
            Heroes.ChiefRules.OnDeed(sim, deed); // wave 5a
        }

        if (camp.IsStand)
        {
            StandRules.OnTaken(sim, world, index, Plundered); // step 3b, wave 3б.9: a stand plundered is left for good
        }

        Heroes.PartyRules.OnCampPlundered(sim, camp.Faction, camp.IsStand); // wave 5b: a milestone of the goal
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Settlement {id} of {faction} is plundered: {items} items, {gold} gold of its treasury",
            LogField.Of("id", camp.Id), LogField.Of("faction", FactionIds.NameOf(content, camp.Faction)), LogField.Of("items", total),
            LogField.Of("gold", camp.Treasury));
    }

    // The hall fell: −80, the camp is gone for good, the retaliation is planned.
    private static void Destroy(Simulation sim, GameWorld world, int index)
    {
        ContentCatalog content = sim.Content;
        SettlementRecord camp = world.Factions.SettlementsList[index];
        ChiefHallRules.OnFell(sim, world, camp.Id); // step 4, wave 4.14 (A3-33): the hall is won before the milestones are counted

        // Step 3b, wave 3б.9 (A2-17, P-314): a stand's own deed, and no relation mark: the −80 of a camp destroyed fades for months and speeds the
        // clan's anger by half, which would undo the stand's week of peace (SpiralScenarioTests: seed 1001 848 ‰ with the mark, 864 ‰ without).
        string deed = camp.IsStand ? Heroes.ChiefDeeds.StandTaken : Heroes.ChiefDeeds.CampDestroyed;
        DefId reason = !camp.IsStand && content.TryGetId(content.Factions.DestroyReason, out DefId destroyReason) ? destroyReason : default;
        bool covered = Battle.BattleRules.OnTaken(sim, camp.Id, deed, reason); // iteration 2 (Б21): the result writes them
        if (!covered && reason.Value > 0)
        {
            RelationRules.Add(sim, FactionIds.Player, camp.Faction, reason, camp.Id);
        }

        Heroes.WarTrophyRules.OnCampFell(sim, world, camp); // step 4, wave 4.18 (A3-30): the camp's banner in the hall
        int burnt = Burn(sim, world, camp.Id);
        int removed = SettlementMaterializer.RemoveFromMap(sim, world, camp);
        world.Factions.SettlementsList[index] = camp with
        {
            State = SettlementState.Destroyed,
            Garrison = 0,
            Treasury = 0,
            StateUntilTick = FactionTable.Never,
            AssaultMode = AssaultMode.None,
            PlunderEndTick = FactionTable.Never,
        };
        // Step 3b, wave 3б.9 (A2-17, P-314): a stand burnt brings its clan's peace, not its retaliation.
        bool retaliation = !camp.IsStand && RaidDecision.ScheduleRetaliation(sim, camp.Faction, camp.Id);
        world.AddFactionEvent(sim.Tick, FactionEventKind.SettlementDestroyed, camp.Faction, camp.Id, string.Empty, removed, 0, CompassDirection.North, 0);
        AbductionRules.OnHolderTaken(sim, world, camp.Id); // step 3b, wave 3б.11 (A2-19): who they held comes home
        LootRules.OnHolderTaken(sim, world, camp.Id); // step 3b, wave 3б.13 (A2-18): what its raids carried off comes back, with more
        if (!covered)
        {
            Heroes.ChiefRules.OnDeed(sim, deed); // wave 5a
        }

        if (camp.IsStand)
        {
            StandRules.OnTaken(sim, world, index, Destroyed);
        }

        Heroes.PartyRules.OnCampDestroyed(sim, camp.Faction, camp.IsStand); // wave 5b: milestones of the goal, the last camp wins the party
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory,
            "Settlement {id} of {faction} is destroyed ({removed} entities gone, {burnt} buildings burnt); retaliation planned: {planned}",
            LogField.Of("id", camp.Id), LogField.Of("faction", FactionIds.NameOf(content, camp.Faction)), LogField.Of("removed", removed),
            LogField.Of("burnt", burnt), LogField.Of("planned", retaliation ? "yes" : "no"));
    }

    /// <summary>
    /// The camp burns down (step 2, CUT-24: the fire of the razed huts moved here): every building of settlement
    /// <paramref name="settlement"/> on the map but its fortifications (a defense other than the hall: walls, gates, towers, stairs) is
    /// told to the view by a <see cref="CampaignEventKind.HutBurned"/> on the middle tile of its footprint, in entity order, so its
    /// burning ruins are drawn there. Called before the buildings leave the map; presentation only. Returns how many burnt.
    /// </summary>
    internal static int Burn(Simulation sim, GameWorld world, int settlement)
    {
        int burnt = 0;
        foreach (EntityId entity in SettlementMaterializer.BuildingsOf(world, settlement))
        {
            Building b = world.Buildings.Get(entity);
            if (SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is { Kind: not HallKind })
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            int tile = ((b.Y + (height / 2)) * world.Size) + b.X + (width / 2);
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.HutBurned, settlement, string.Empty, tile, 0);
            burnt++;
        }

        return burnt;
    }

    // The garrison holds the camp while one of its melee fighters lives within the plunder radius: archers on towers (and
    // fighters drawn away) do not hold the plunder up (correctness audit C-4, P-126).
    internal static bool GarrisonHolds(Simulation sim, GameWorld world, SettlementRecord camp, int tiles)
    {
        foreach (EntityId fighter in SettlementMaterializer.GarrisonOf(sim, world, camp))
        {
            // Step 4, wave 4.14 (A3-33): a stronghold's chief on the run holds nothing up.
            if (!sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit).IsRanged && AnyWithin(sim, [fighter], camp, tiles)
                && !ChiefHallRules.IsFleeing(sim, world, camp, fighter))
            {
                return true;
            }
        }

        return false;
    }

    // A living member stands within `tiles` (Euclidean) of the camp's center.
    internal static bool AnyWithin(Simulation sim, List<EntityId> members, SettlementRecord camp, int tiles)
    {
        long radius = (long)tiles * tiles;
        foreach (EntityId member in members)
        {
            if (CombatRules.IsAlive(sim, member) && sim.Positions.TryGet(member, out Position p))
            {
                long dx = p.TileX - camp.X;
                long dy = p.TileY - camp.Y;
                if ((dx * dx) + (dy * dy) <= radius)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
