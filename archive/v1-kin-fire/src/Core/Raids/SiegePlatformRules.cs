using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;
using Core.Siege;

namespace Core.Raids;

/// <summary>A work of the siege platform as the field camp's card and the view tell it (step 4, wave 4.12, A3-09, <see cref="SiegePlatformRules.Sites"/>).</summary>
/// <param name="Unit">The engine's unit id.</param>
/// <param name="Tile">The site's tile.</param>
/// <param name="Stage">The stage of the work, 0..<see cref="SiegePlatformRules.Stages"/> − 1 (the last one also once the engine stands).</param>
/// <param name="Progress">Ticks of work done.</param>
/// <param name="BuildTicks">Ticks of work it takes.</param>
/// <param name="Built">True once the engine stands.</param>
/// <param name="Builders">Melee fighters of the campaign by the site now.</param>
public sealed record PlatformSiteView(string Unit, int Tile, int Stage, int Progress, int BuildTicks, bool Built, int Builders);

/// <summary>
/// The siege platform of the player's campaign (concept rework step 4, wave 4.12, A3-09; <c>siege.json platform</c>, <see cref="PlatformDef"/>): big engines
/// built before the enemy's walls from the timber of the train — the trebuchet and the siege tower.
/// </summary>
/// <remarks>
/// <para><b>Order.</b> While the campaign stands in its field camp the player orders an engine of <see cref="PlatformDef.Engines"/> on a free ground tile
/// within <see cref="PlatformDef.RadiusTiles"/> of the camp (<see cref="BuildEngineCommand"/> with no building and a tile; <see cref="WhyNot"/>). Its
/// <see cref="PlatformEngineDef.Stock"/> units of the train's siege stock are paid at once, the items of <see cref="PlatformDef.Timber"/> first; at most
/// <see cref="PlatformEngineDef.MaxPerCampaign"/> of a unit a campaign.</para>
/// <para><b>Work.</b> The first <see cref="PlatformDef.BuildersMin"/> melee fighters of the campaign (by entity; a second site takes the next ones) walk to
/// the site while the army stands in its field camp; each tick with that many melee fighters of the campaign by it (Chebyshev 1) is a tick of work. The
/// view shows <see cref="Stages"/> stages. At <see cref="PlatformEngineDef.BuildTicks"/> the engine stands on the site: a trebuchet joins the campaign
/// (a gun of its batteries, paying its shots from the train), a siege tower stays the platform's.</para>
/// <para><b>Sortie.</b> An enemy fighter within <see cref="PlatformDef.RuinRadiusTiles"/> of a site under way ruins it: the work and its stock are lost.</para>
/// <para><b>Tower.</b> In the storm the tower walks to the foot of the camp's wall nearest to it and lays <see cref="PlatformDef.BridgeWidthTiles"/>
/// ladders side by side there at once — a way over the wall that the defenders cannot push off while the tower stands (<see cref="IsBridge"/>); a
/// bridge broken by stones is laid again; the tower gone, its ladders fall.</para>
/// <para><b>Repair.</b> Once a campaign has a platform, every hour in the field camp each engine of the player below half its health within
/// <see cref="PlatformDef.RadiusTiles"/> of the camp gets <see cref="PlatformDef.RepairHpPerHour"/> health back for
/// <see cref="PlatformDef.RepairStockPerHour"/> units of the stock (timber first) — the trophies taken too.</para>
/// <para><b>Leaving.</b> When the army leaves the map the platform's engines are taken apart for firewood; nothing of it comes home.</para>
/// <para>The record (<see cref="SiegePlatform"/>) exists from the first work on; a campaign without one runs, hashes and saves as before the wave.
/// Integers only; nothing rolls.</para>
/// </remarks>
public static class SiegePlatformRules
{
    /// <summary>Stages of a work the view shows (s0..s3; a view count, not balance).</summary>
    public const int Stages = 4;

    /// <summary>Refusal: the data has no siege platform.</summary>
    public const string Disabled = "platform_disabled";

    /// <summary>Refusal: the unit is no engine of the platform.</summary>
    public const string NotAPlatformEngine = "not_a_platform_engine";

    /// <summary>Refusal: the tile is no free ground within the platform's reach of the field camp.</summary>
    public const string BadTile = "bad_tile";

    /// <summary>Refusal: the campaign has not the melee fighters the work needs.</summary>
    public const string NoBuilders = "no_builders";

    // Orders a tick of the builders and the tower (an engine budget: path searches, not balance).
    private const int OrdersPerTick = 4;

    /// <summary>
    /// Why the work of <paramref name="unitId"/> on <paramref name="tile"/> would be refused now, or null: no platform in the data, no campaign, no engine of
    /// the platform, not in the field camp, the campaign's limit (<see cref="SiegeWorks.EngineLimit"/>), a bad tile, too few builders, not the stock
    /// (<see cref="SiegeDayRules.NoStock"/>). Read only.
    /// </summary>
    public static string? WhyNot(Simulation sim, string unitId, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Siege.Platform is not { } rules)
        {
            return Disabled;
        }

        if (sim.World is not { } world || !CampaignRules.TryGet(world, out PartyRecord party))
        {
            return CampaignRules.NoCampaign;
        }

        if (rules.EngineOf(unitId) is not { } engine || !sim.Content.TryGetId(unitId, out DefId unit))
        {
            return NotAPlatformEngine;
        }

        if (party.Phase != CampaignPhase.Camp || CampaignRules.IsOffMap(sim, party) || party.CampTile < 0)
        {
            return CampaignRules.NotNow;
        }

        if ((party.Platform?.Works ?? []).Count(w => w.Unit == unit) >= engine.MaxPerCampaign)
        {
            return SiegeWorks.EngineLimit;
        }

        if (!IsSite(sim, world, party, tile))
        {
            return BadTile;
        }

        if (Melee(sim, world, party).Count < rules.BuildersMin)
        {
            return NoBuilders;
        }

        return WagonRules.PayStock(sim, party.Id, engine.Stock, spend: false) ? null : SiegeDayRules.NoStock;
    }

    /// <summary>
    /// The site the field camp's card offers for <paramref name="unitId"/>: the free ground tile nearest the point <see cref="PlatformDef.SiteTiles"/> behind
    /// the field camp (away from the target and its archers); -1 without a campaign in its field camp or without a free tile.
    /// </summary>
    public static int SiteFor(Simulation sim, string unitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Siege.Platform is not { } rules || sim.World is not { } world || !CampaignRules.TryGet(world, out PartyRecord party) || party.CampTile < 0
            || party.Phase != CampaignPhase.Camp || rules.EngineOf(unitId) is null || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp))
        {
            return -1;
        }

        int size = world.Size;
        int cx = party.CampTile % size;
        int cy = party.CampTile / size;
        (int fx, int fy) = CampaignRules.PointToward(size, cx, cy, camp.X, camp.Y, rules.SiteTiles);
        int x = Math.Clamp((2 * cx) - fx, 0, size - 1); // behind the field camp, away from the walls' archers
        int y = Math.Clamp((2 * cy) - fy, 0, size - 1);
        for (int r = 0; r <= rules.RadiusTiles; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && (uint)tx < (uint)size && (uint)ty < (uint)size
                        && IsSite(sim, world, party, (ty * size) + tx))
                    {
                        return (ty * size) + tx;
                    }
                }
            }
        }

        return -1;
    }

    /// <summary>The works of the player's campaign's platform for the card and the view, in order; empty without one.</summary>
    public static IReadOnlyList<PlatformSiteView> Sites(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Siege.Platform is not { } rules || !CampaignRules.TryGet(world, out PartyRecord party)
            || party.Platform is not { } platform)
        {
            return [];
        }

        List<EntityId> melee = Melee(sim, world, party);
        var views = new List<PlatformSiteView>(platform.Works.Count);
        foreach (PlatformWork work in platform.Works)
        {
            string id = sim.Content.Get(work.Unit).Id;
            int ticks = rules.EngineOf(id)?.BuildTicks ?? 1;
            views.Add(new PlatformSiteView(id, work.Tile, StageOf(work.Progress, ticks), work.Progress, ticks, work.IsBuilt, work.IsBuilt ? 0 : By(sim, world, melee, work.Tile)));
        }

        return views;
    }

    /// <summary>The stage of a work of <paramref name="progress"/> ticks out of <paramref name="buildTicks"/>: 0..<see cref="Stages"/> − 1.</summary>
    public static int StageOf(int progress, int buildTicks) =>
        buildTicks <= 0 ? Stages - 1 : (int)Math.Clamp((long)Math.Max(0, progress) * Stages / buildTicks, 0, Stages - 1);

    /// <summary>True when <paramref name="ladder"/> is a ladder a living siege tower of the player's campaign laid (the defenders cannot push it off).</summary>
    public static bool IsBridge(GameWorld world, EntityId ladder)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Platform is not { } platform)
            {
                continue;
            }

            foreach (PlatformWork work in platform.Works)
            {
                if (work.BridgeList.Contains(ladder))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Engines the campaign's platform built (for its report).</summary>
    internal static int BuiltOf(PartyRecord party) => party.Platform?.Works.Count(w => w.IsBuilt) ?? 0;

    /// <summary>Executes <see cref="BuildEngineCommand"/> with a tile (see the class remarks), or refuses it with an event.</summary>
    internal static void Order(Simulation sim, string unitId, int tile)
    {
        if (WhyNot(sim, unitId, tile) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, Fortifications.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", BuildEngineCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, BuildEngineCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        PlatformDef rules = sim.Content.Siege.Platform!;
        PlatformEngineDef engine = rules.EngineOf(unitId)!;
        sim.Content.TryGetId(unitId, out DefId unit);
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        PartyRecord party = world.Factions.PartiesList[index];
        WagonRules.PayStock(sim, party.Id, engine.Stock, spend: true, rules.Timber);
        party = world.Factions.PartiesList[index];
        SiegePlatform platform = party.Platform ?? new SiegePlatform([]);
        world.Factions.PartiesList[index] = party with { Platform = platform with { Works = [.. platform.Works, new PlatformWork(unit, tile, 0)] } };
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.PlatformOrdered, party.Target, unitId, tile, engine.Stock);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) builds a {unit} on the platform at {tile}", LogField.Of("id", party.Id),
            LogField.Of("unit", unitId), LogField.Of("tile", tile));
    }

    /// <summary>
    /// The platform's part of a campaign's tick (called by <see cref="CampaignRules"/> while it stands before its target, in the field camp or the storm):
    /// enemies ruin the sites, the builders work, the engines stand up, the tower lays its bridge, the engines are mended.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world, int index)
    {
        if (sim.Content.Siege.Platform is not { } rules || world.Factions.PartiesList[index].Platform is null)
        {
            return;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        bool camp = party.Phase == CampaignPhase.Camp;
        List<EntityId> melee = Melee(sim, world, party);
        var works = new List<PlatformWork>(party.Platform!.Works);
        int ruined = 0;
        int budget = OrdersPerTick;
        int slice = 0;
        for (int i = 0; i < works.Count;)
        {
            PlatformWork work = works[i];
            if (work.IsBuilt)
            {
                works[i] = Tower(sim, world, party, work, rules, ref budget);
                i++;
                continue;
            }

            List<EntityId> builders = [.. melee.Skip(slice * rules.BuildersMin).Take(rules.BuildersMin)];
            slice++;
            if (EnemyNear(sim, world, work.Tile, rules.RuinRadiusTiles))
            {
                Release(sim, world, builders);
                works.RemoveAt(i);
                ruined++;
                string unit = sim.Content.Get(work.Unit).Id;
                world.AddCampaignEvent(sim.Tick, CampaignEventKind.PlatformRuined, party.Target, unit, work.Tile, 0);
                sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The enemy ruins the {unit} of the campaign ({id}) at {tile}", LogField.Of("unit", unit),
                    LogField.Of("id", party.Id), LogField.Of("tile", work.Tile));
                continue;
            }

            if (!camp)
            {
                i++; // in the storm the work waits; the builders storm with the others
                continue;
            }

            PlatformEngineDef engine = rules.EngineOf(sim.Content.Get(work.Unit).Id)!;
            if (work.Progress < engine.BuildTicks && By(sim, world, melee, work.Tile) >= rules.BuildersMin)
            {
                work = work with { Progress = work.Progress + 1 };
            }

            if (work.Progress >= engine.BuildTicks)
            {
                work = Finish(sim, world, party, work);
                if (work.IsBuilt)
                {
                    Release(sim, world, builders);
                }
            }
            else
            {
                budget -= Lead(sim, world, builders, work.Tile, budget);
            }

            works[i] = work;
            i++;
        }

        party = world.Factions.PartiesList[index];
        world.Factions.PartiesList[index] = party with { Platform = new SiegePlatform(works, party.Platform!.Ruined + ruined) };
        if (camp)
        {
            Repair(sim, world, index, rules);
        }
    }

    /// <summary>The army leaves the map (or the campaign ends): the platform's engines are taken apart and its tower's ladders go; nothing comes home.</summary>
    internal static void Dismantle(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.Platform is not { } platform)
        {
            return;
        }

        bool ladders = false;
        var works = new List<PlatformWork>(platform.Works.Count);
        foreach (PlatformWork work in platform.Works)
        {
            foreach (EntityId bridge in work.BridgeList)
            {
                if (sim.Entities.IsAlive(bridge))
                {
                    sim.Entities.Destroy(bridge);
                    ladders = true;
                }
            }

            if (work.IsBuilt && sim.Entities.IsAlive(work.Engine))
            {
                world.PartyMembers.Remove(work.Engine);
                Projectiles.DropAimedAt(world, work.Engine);
                sim.Entities.Destroy(work.Engine);
            }

            works.Add(work with { Bridges = null, Goal = -1 });
        }

        world.Factions.PartiesList[index] = party with { Platform = platform with { Works = works } };
        if (ladders)
        {
            world.Walls.Refresh(sim);
        }
    }

    // Checks the platform of a loaded game: every living engine of a finished work is the player's fighter of its unit, every living bridge a ladder. The
    // first problem, or null.
    internal static string? CheckOnLoad(Simulation sim, PartyRecord party)
    {
        if (party.Platform is not { } platform)
        {
            return null;
        }

        GameWorld world = sim.World!;
        foreach (PlatformWork work in platform.Works)
        {
            if (work.IsBuilt && sim.Entities.IsAlive(work.Engine)
                && (!world.Combatants.TryGet(work.Engine, out Combatant c) || c.Faction != FactionIds.Player || c.Unit != work.Unit))
            {
                return $"the engine {work.Engine} of the siege platform is no engine of the player";
            }

            if (work.BridgeList.Any(b => sim.Entities.IsAlive(b) && !world.Ladders.Has(b)))
            {
                return "a bridge of the siege tower is no ladder";
            }
        }

        return null;
    }

    // A free ground tile within the platform's reach of the field camp: on the map, passable, no wall, tower, ladder or building, and no other work there.
    private static bool IsSite(Simulation sim, GameWorld world, PartyRecord party, int tile)
    {
        int size = world.Size;
        if (tile < 0 || tile >= size * size || party.CampTile < 0 || sim.Content.Siege.Platform is not { } rules)
        {
            return false;
        }

        int x = tile % size;
        int y = tile / size;
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        if (AgentMovement.Distance(x, y, party.CampTile % size, party.CampTile / size) > rules.RadiusTiles || !grid.Contains(x, y) || !grid.IsPassable(x, y)
            || world.SiegeHooks.RaiseAt(tile) != 0 || world.Tiles.GetOccupant(x, y) != EntityId.None
            || world.Pathfinder.Connectivity.GetComponent(tile) != world.Pathfinder.Connectivity.GetComponent(party.CampTile))
        {
            return false;
        }

        foreach (PlatformWork work in party.Platform?.Works ?? [])
        {
            if (!work.IsBuilt && AgentMovement.Distance(x, y, work.Tile % size, work.Tile / size) <= 1)
            {
                return false;
            }
        }

        return true;
    }

    // The melee fighters of the campaign alive on the map, by entity (no engine, no shooter, nobody fleeing, not the hero).
    private static List<EntityId> Melee(Simulation sim, GameWorld world, PartyRecord party)
    {
        var melee = new List<EntityId>();
        foreach (EntityId member in CampaignRules.LivingFighters(sim, world, party))
        {
            Combatant c = world.Combatants.Get(member);
            if ((c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0 && !Squads.IsFleeing(c)
                && sim.Content.Get<UnitDef>(c.Unit) is { Engine: null, IsRanged: false, StructuresOnly: false, Flees: false })
            {
                melee.Add(member);
            }
        }

        return melee;
    }

    // The melee fighters of `melee` by the site (Chebyshev 1).
    private static int By(Simulation sim, GameWorld world, List<EntityId> melee, int tile)
    {
        int size = world.Size;
        int count = 0;
        foreach (EntityId fighter in melee)
        {
            if (sim.Positions.TryGet(fighter, out Position p) && AgentMovement.Distance(p.TileX, p.TileY, tile % size, tile / size) <= 1)
            {
                count++;
            }
        }

        return count;
    }

    // An enemy fighter (alive, not down or sheltered, no fleeing figure) within `radius` of the tile.
    private static bool EnemyNear(Simulation sim, GameWorld world, int tile, int radius)
    {
        int size = world.Size;
        int x = tile % size;
        int y = tile / size;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0 && FactionRules.IsHostile(sim, FactionIds.Player, c.Faction)
                && sim.Positions.TryGet(owners[i], out Position p) && AgentMovement.Distance(p.TileX, p.TileY, x, y) <= radius
                && sim.Content.Get(c.Unit) is UnitDef { Flees: false })
            {
                return true;
            }
        }

        return false;
    }

    // The builders walk to the tiles round the site (those standing by it or with the player's own order are left alone); returns the orders given.
    private static int Lead(Simulation sim, GameWorld world, List<EntityId> builders, int tile, int budget)
    {
        int size = world.Size;
        List<int> round = Round(world, tile);
        int given = 0;
        for (int k = 0; k < builders.Count && round.Count > 0 && given < budget; k++)
        {
            EntityId hand = builders[k];
            bool has = world.CombatOrders.TryGet(hand, out CombatOrder own);
            if ((has && own.ByPlayer) || (sim.Positions.TryGet(hand, out Position p) && AgentMovement.Distance(p.TileX, p.TileY, tile % size, tile / size) <= 1)
                || (has && own.Kind is CombatOrderKind.Move or CombatOrderKind.Hold && own.Tile >= 0
                    && AgentMovement.Distance(own.Tile % size, own.Tile / size, tile % size, tile / size) <= 1))
            {
                continue;
            }

            CombatRules.SetOrder(sim, hand, new CombatOrder(CombatOrderKind.Move, round[k % round.Count], EntityId.None, CombatStance.Hold, sim.Tick));
            given++;
        }

        return given;
    }

    // The builders' posts are given up (their orders cleared, but the player's own): they follow the hero again.
    private static void Release(Simulation sim, GameWorld world, List<EntityId> builders)
    {
        foreach (EntityId hand in builders)
        {
            if (world.CombatOrders.TryGet(hand, out CombatOrder order) && !order.ByPlayer && order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold)
            {
                CombatRules.ClearOrder(sim, hand);
            }
        }
    }

    // The work is done: the engine stands on the site (a trebuchet joins the campaign); unchanged when it cannot stand yet (next tick).
    private static PlatformWork Finish(Simulation sim, GameWorld world, PartyRecord party, PlatformWork work)
    {
        EntityId engine = CombatRules.Spawn(sim, work.Unit, FactionIds.Player, work.Tile);
        if (engine == EntityId.None)
        {
            return work;
        }

        UnitDef unit = sim.Content.Get<UnitDef>(work.Unit);
        if (Siege.Assault.Batteries.IsGun(sim.Content, unit))
        {
            world.PartyMembers.Set(engine, new PartyMember(party.Id, PartyRole.Fighter));
        }

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.PlatformBuilt, party.Target, unit.Id, work.Tile, 0);
        world.AddCombatEvent(sim.Tick, CombatEventKind.EngineBuilt, engine, EntityId.None, unit.Id, "platform", work.Tile % world.Size, work.Tile / world.Size);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The {unit} ({engine}) of the campaign ({id}) stands on the platform at {tile}",
            LogField.Of("unit", unit.Id), LogField.Of("engine", engine.ToString()), LogField.Of("id", party.Id), LogField.Of("tile", work.Tile));
        return work with { Engine = engine };
    }

    // A finished siege tower: gone, its ladders fall; in the storm it walks to the foot of the wall nearest to it and lays its bridge there.
    private static PlatformWork Tower(Simulation sim, GameWorld world, PartyRecord party, PlatformWork work, PlatformDef rules, ref int budget)
    {
        if (sim.Content.Get<UnitDef>(work.Unit) is not { Engine: "tower" })
        {
            return work;
        }

        List<EntityId> standing = [.. work.BridgeList.Where(b => sim.Entities.IsAlive(b) && world.Ladders.Has(b))];
        if (!CombatRules.IsAlive(sim, work.Engine) || !sim.Positions.TryGet(work.Engine, out Position at))
        {
            foreach (EntityId bridge in standing)
            {
                LadderRules.Damage(sim, bridge, int.MaxValue); // it falls in the next construction tick
            }

            return work.BridgeList.Count == 0 ? work : work with { Bridges = null };
        }

        if (standing.Count != work.BridgeList.Count)
        {
            work = work with { Bridges = standing.Count == 0 ? null : standing };
        }

        if (party.Phase != CampaignPhase.Assault || standing.Count > 0 || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp))
        {
            return work;
        }

        int size = world.Size;
        int own = (at.TileY * size) + at.TileX;
        if (work.Goal < 0 || WallAt(sim, world, camp, work.Goal) < 0)
        {
            work = work with { Goal = Foot(sim, world, camp, at.TileX, at.TileY) };
        }

        if (work.Goal < 0)
        {
            return work;
        }

        if (own == work.Goal && !(world.Movers.TryGet(work.Engine, out Mover mover) && mover.IsMoving))
        {
            List<EntityId> laid = Bridge(sim, world, camp, party, work.Goal, rules.BridgeWidthTiles);
            if (laid.Count > 0)
            {
                world.AddCampaignEvent(sim.Tick, CampaignEventKind.TowerBridge, party.Target, string.Empty, work.Goal, laid.Count);
                sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The siege tower ({engine}) lays {count} ladders at {tile}", LogField.Of("engine", work.Engine.ToString()),
                    LogField.Of("count", laid.Count), LogField.Of("tile", work.Goal));
                return work with { Bridges = laid };
            }

            return work;
        }

        bool has = world.CombatOrders.TryGet(work.Engine, out CombatOrder order);
        if (budget > 0 && !(has && (order.ByPlayer || (order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold && order.Tile == work.Goal))))
        {
            CombatRules.SetOrder(sim, work.Engine, new CombatOrder(CombatOrderKind.Move, work.Goal, EntityId.None, CombatStance.Hold, sim.Tick));
            budget--;
        }

        return work;
    }

    // The foot tile (a ladder's) of the camp's whole wall nearest to (x, y), ties by the lower tile; -1 without one.
    private static int Foot(Simulation sim, GameWorld world, SettlementRecord camp, int x, int y)
    {
        int size = world.Size;
        int best = -1;
        int bestDistance = int.MaxValue;
        foreach (int wall in WallTiles(sim, world, camp))
        {
            int foot = LadderRules.FootTileOf(sim, wall);
            if (foot < 0)
            {
                continue;
            }

            int distance = AgentMovement.Distance(x, y, foot % size, foot / size);
            if (distance < bestDistance || (distance == bestDistance && foot < best))
            {
                (best, bestDistance) = (foot, distance);
            }
        }

        return best;
    }

    // The camp's whole wall tile a ladder from `foot` leans on, or -1.
    private static int WallAt(Simulation sim, GameWorld world, SettlementRecord camp, int foot)
    {
        foreach (int wall in WallTiles(sim, world, camp))
        {
            if (LadderRules.FootTileOf(sim, wall) == foot)
            {
                return wall;
            }
        }

        return -1;
    }

    // The tiles of the camp's whole walls (a defense of kind wall with health), by building in entity order, row by row.
    private static List<int> WallTiles(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        int size = world.Size;
        var tiles = new List<int>();
        foreach (EntityId building in SettlementMaterializer.BuildingsOf(world, camp.Id))
        {
            Buildings.Building b = world.Buildings.Get(building);
            if (SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is not { Kind: "wall" } || !world.Durabilities.TryGet(building, out Durability d) || d.Hp <= 0)
            {
                continue;
            }

            (int width, int height) = Buildings.Construction.FootprintOf(Buildings.Construction.DefOf(sim.Content, b), b.Rotation);
            for (int ty = b.Y; ty < b.Y + height; ty++)
            {
                for (int tx = b.X; tx < b.X + width; tx++)
                {
                    tiles.Add((ty * size) + tx);
                }
            }
        }

        return tiles;
    }

    // The tower at `foot` lays its ladders: one against the wall the foot leans on, then against the next wall tiles beside it whose feet are next to the
    // foot, at most `width` and none where a ladder stands. Returns the ladders laid.
    private static List<EntityId> Bridge(Simulation sim, GameWorld world, SettlementRecord camp, PartyRecord party, int foot, int width)
    {
        var laid = new List<EntityId>();
        int wall = WallAt(sim, world, camp, foot);
        if (wall < 0)
        {
            return laid;
        }

        int size = world.Size;
        var feet = new List<(int Wall, int Foot)> { (wall, foot) };
        foreach (int other in WallTiles(sim, world, camp))
        {
            if (feet.Count >= width)
            {
                break;
            }

            int otherFoot = other == wall ? -1 : LadderRules.FootTileOf(sim, other);
            if (otherFoot >= 0 && otherFoot != foot && AgentMovement.Distance(other % size, other / size, wall % size, wall / size) == 1
                && AgentMovement.Distance(otherFoot % size, otherFoot / size, foot % size, foot / size) == 1 && !feet.Exists(f => f.Foot == otherFoot))
            {
                feet.Add((other, otherFoot));
            }
        }

        foreach ((int w, int f) in feet)
        {
            if (!LadderAt(world, f))
            {
                laid.Add(LadderRules.RaiseBridge(sim, w, f, party.Id));
            }
        }

        if (laid.Count > 0)
        {
            world.Walls.Refresh(sim);
        }

        return laid;
    }

    private static bool LadderAt(GameWorld world, int foot)
    {
        foreach (Ladder ladder in world.Ladders.Values)
        {
            if (ladder.FootTile == foot)
            {
                return true;
            }
        }

        return false;
    }

    // Once an hour in the field camp of a campaign with a platform: every engine of the player by the camp below half its health is mended for the
    // stock (above half the wounds heal as a fighter's do, free; the wood stays for the ladders).
    private static void Repair(Simulation sim, GameWorld world, int index, PlatformDef rules)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        long hour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        if (rules.RepairHpPerHour <= 0 || party.CampTile < 0 || sim.Tick % hour != 0) // at the turn of the hour, as the wounds heal
        {
            return;
        }

        int size = world.Size;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        var hurt = new List<EntityId>();
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = world.Combatants.Values[i];
            if (c.Faction == FactionIds.Player && c.Hp > 0 && sim.Content.Get(c.Unit) is UnitDef { Engine: not null } unit && !WagonRules.IsWagon(sim.Content, unit)
                && (long)c.Hp * 2 < Combatants.MaxHp(sim, owners[i]) && sim.Positions.TryGet(owners[i], out Position p)
                && AgentMovement.Distance(p.TileX, p.TileY, party.CampTile % size, party.CampTile / size) <= rules.RadiusTiles)
            {
                hurt.Add(owners[i]);
            }
        }

        foreach (EntityId engine in hurt)
        {
            if (!WagonRules.PayStock(sim, party.Id, rules.RepairStockPerHour, spend: true, rules.Timber))
            {
                return;
            }

            ref Combatant c = ref world.Combatants.Get(engine);
            c = c with { Hp = Math.Min(Combatants.MaxHp(sim, engine), c.Hp + rules.RepairHpPerHour) };
        }
    }

    // The open ground tiles round `tile` (Chebyshev 1), in a fixed order: the builders' places.
    private static List<int> Round(GameWorld world, int tile)
    {
        int size = world.Size;
        int x = tile % size;
        int y = tile / size;
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        var round = new List<int>(8);
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int tx = x + dx;
                int ty = y + dy;
                if ((dx != 0 || dy != 0) && grid.Contains(tx, ty) && grid.IsPassable(tx, ty) && world.SiegeHooks.RaiseAt((ty * size) + tx) == 0)
                {
                    round.Add((ty * size) + tx);
                }
            }
        }

        return round;
    }
}
