using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;

namespace Core.Tests.War;

/// <summary>
/// Helpers for the campaign tests (wave 5b-2, ADR 0029): a town on the shared 512² map with food in its storage, the first orc camp of
/// the table explored, and resident soldiers by the hero.
/// </summary>
internal static class CampaignTestWorld
{
    /// <summary>
    /// A new game with <paramref name="guards"/> guards and <paramref name="archers"/> archers (residents that do no work) by the hero at
    /// home, <paramref name="food"/> berries in the storage and the first orc camp explored (seen once, then left behind).
    /// </summary>
    public static (Simulation Sim, EntityId Storage, SettlementRecord Camp, List<EntityId> Soldiers) NewGame(int guards, int archers = 0, int food = 400)
    {
        (Simulation sim, EntityId storage, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        JobTestWorld.Fill(sim, storage, "berries", food);
        Explore(sim, camp);
        var soldiers = new List<EntityId>();
        (int hx, int hy) = CombatTestWorld.TileOf(sim, sim.World!.HeroEntity);
        foreach (string profession in Enumerable.Repeat("guard", guards).Concat(Enumerable.Repeat("archer", archers)))
        {
            (int x, int y) = CombatTestWorld.PassableAt(sim, hx, hy, 1 + (soldiers.Count / 8));
            soldiers.Add(Construction.SettlementPopulation(sim) < sim.Content.Economy.MaxResidents
                ? CombatTestWorld.Soldier(sim, profession, x, y)
                : Serviceman(sim, profession, x, y));
        }

        return (sim, storage, PlayerRaidTestWorld.Record(sim, camp.Id), soldiers);
    }

    // Step 4, wave 4.5 (A3-22): past the residents' limit the army is the levy's servicemen — a town of 100 residents keeps 240 fighters.
    private static EntityId Serviceman(Simulation sim, string profession, int x, int y)
    {
        GameWorld world = sim.World!;
        Assert.True(sim.Content.TryGetId(profession, out Core.Content.DefId id));
        EntityId entity = ResidentRules.SpawnServiceman(sim, world, (y * world.Size) + x, id, (ulong)world.Levy.Servicemen.Count + 1);
        world.Levy.AddServiceman(entity);
        CombatTestWorld.Put(sim, entity, x, y);
        return entity;
    }

    /// <summary>The hero sees the camp once (it comes onto the map) and goes home again.</summary>
    public static void Explore(Simulation sim, SettlementRecord camp)
    {
        PlayerRaidTestWorld.Materialize(sim, camp);
        PlayerRaidTestWorld.HeroHome(sim);
        sim.Step();
    }

    /// <summary>Calls the campaign on <paramref name="camp"/> (one tick; step 4, wave 4.10: with a train of <paramref name="wagon"/>) and returns its record.</summary>
    public static PartyRecord Start(Simulation sim, int camp, string mode = "plunder", IEnumerable<EntityId>? units = null, WagonSize wagon = WagonSize.None)
    {
        sim.Enqueue(new CampaignSetCommand(camp, mode, new UnitSelection(units ?? []), Wagon: wagon));
        sim.Step();
        Assert.True(CampaignRules.TryGet(sim.World!, out PartyRecord party), LastRefusal(sim));
        return party;
    }

    /// <summary>Gives the campaign an order (one tick).</summary>
    public static void Order(Simulation sim, string order, int tile = -1)
    {
        sim.Enqueue(new CampaignOrderCommand(order, tile));
        sim.Step();
    }

    /// <summary>The campaign's record now (fails without one).</summary>
    public static PartyRecord Party(Simulation sim)
    {
        Assert.True(CampaignRules.TryGet(sim.World!, out PartyRecord party));
        return party;
    }

    /// <summary>The campaign's phase now, <see cref="CampaignPhase.None"/> without one.</summary>
    public static CampaignPhase Phase(Simulation sim) => CampaignRules.TryGet(sim.World!, out PartyRecord party) ? party.Phase : CampaignPhase.None;

    /// <summary>Steps until the campaign is in <paramref name="phase"/> (at most <paramref name="limit"/> ticks).</summary>
    public static void StepUntil(Simulation sim, CampaignPhase phase, int limit = 20000) =>
        CombatTestWorld.StepUntil(sim, () => Phase(sim) == phase, limit);

    /// <summary>Steps until the campaign is home and over (at most <paramref name="limit"/> ticks); returns its report.</summary>
    public static CampaignReport StepUntilHome(Simulation sim, int limit = 20000)
    {
        CombatTestWorld.StepUntil(sim, () => !CampaignRules.TryGet(sim.World!, out _), limit);
        return Assert.IsType<CampaignReport>(sim.World!.CampaignEvents.Last(e => e.Kind == CampaignEventKind.Report).Report);
    }

    /// <summary>The reason of the latest refused campaign command, or an empty string.</summary>
    public static string LastRefusal(Simulation sim) =>
        sim.World!.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason ?? string.Empty;

    /// <summary>The campaign's members alive on the map, without the hero.</summary>
    public static List<EntityId> Fighters(Simulation sim)
    {
        GameWorld world = sim.World!;
        return [.. PlayerRaidRules.Members(world).Where(m => m != world.HeroEntity && CombatRules.IsAlive(sim, m) && sim.Positions.Has(m))];
    }

    /// <summary>The huts of the camp on the map.</summary>
    public static List<EntityId> Huts(Simulation sim, int camp) =>
        [.. SettlementMaterializer.BuildingsOf(sim.World!, camp).Where(b => Core.Buildings.Construction.DefOf(sim.Content, sim.World!.Buildings.Get(b)).Id == "orc_hut")];

    /// <summary>True when <paramref name="entity"/> stands within <paramref name="radius"/> tiles (Chebyshev) of tile index <paramref name="tile"/>.</summary>
    public static bool Within(Simulation sim, EntityId entity, int tile, int radius)
    {
        (int x, int y) = CombatTestWorld.TileOf(sim, entity);
        int size = sim.World!.Size;
        return Math.Max(Math.Abs(x - (tile % size)), Math.Abs(y - (tile / size))) <= radius;
    }

    /// <summary>A passable ground tile of the player's side nearest (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static int GroundNear(Simulation sim, int x, int y)
    {
        PassabilityGrid grid = sim.World!.PathfinderFor(PathSide.Player).Grid;
        for (int r = 0; r < 16; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.Contains(tx, ty) && grid.IsPassable(tx, ty))
                    {
                        return grid.Index(tx, ty);
                    }
                }
            }
        }

        throw new InvalidOperationException($"nothing passable near {x},{y}");
    }
}
