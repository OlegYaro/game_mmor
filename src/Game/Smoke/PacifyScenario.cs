using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The world of the living-world checks and screenshots (wave 6): a town with food and soldiers that really subjugates an orc camp through
/// the campaign (the third aim), repels a raid and takes captives from it, and waits until a neighbour gives an order — all through Core's
/// commands and rules, nothing set by hand. Used by <see cref="PacifySmoke"/> and by the <c>pacify</c> screenshots (<c>UI_SHOTS_SCENE=pacify</c>).
/// </summary>
public static class PacifyScenario
{
    /// <summary>Soldiers the town raises: enough to break a camp's garrison and to defend against a raid after.</summary>
    public const int Guards = 14;

    /// <summary>Archers the town raises.</summary>
    public const int Archers = 4;

    /// <summary>The barracks' ram the campaign takes to the camp's gate.</summary>
    public const string RamUnit = "orc_ram";

    /// <summary>Steps until <paramref name="done"/> holds, at most <paramref name="limit"/>; returns whether it does.</summary>
    public static bool StepUntil(CoreSimulation sim, Func<bool> done, int limit)
    {
        for (int i = 0; i < limit && !done(); i++)
        {
            sim.Step();
        }

        return done();
    }

    /// <summary>Reveals the map, puts a campfire, a stocked storage and the soldiers in; returns null, or why it failed.</summary>
    public static string? BuildTown(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new RevealAllCommand());
        sim.Step(2);
        if (!BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
        {
            return "no room for the campfire";
        }

        BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
        sim.Step();
        EntityId storage = BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy) ? BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
        sim.Step();
        if (storage == EntityId.None || !sim.Content.TryGetId("berries", out Core.Content.DefId berries))
        {
            return "no storage or no berries";
        }

        if (!world.Inventories.Has(storage))
        {
            int stacks = Construction.LevelOf(sim.Content, world.Buildings.Get(storage)).Storage;
            world.Inventories.Add(storage, new Core.Heroes.Inventory(new Core.Heroes.ItemSlot[stacks], []));
        }

        ref Core.Heroes.Inventory stock = ref world.Inventories.Get(storage);
        stock = stock.Add(berries, 600, sim.Content.Get<Core.Content.ItemDef>(berries).StackSize, out _);
        for (int i = 0; i < Guards; i++)
        {
            host.Send(new SpawnResidentCommand("guard"));
        }

        for (int i = 0; i < Archers; i++)
        {
            host.Send(new SpawnResidentCommand("archer"));
        }

        // A full camp is the work of a machine (06_plan Б13, Б14; ядро 3a, поток 3a-4): the barracks' ram (siege.json engines) stands in
        // the town, put out as the barracks puts a finished one, and the campaign takes it along by default.
        if (!BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int rx, out int ry))
        {
            return "no room for the ram";
        }

        host.Send(new DevSpawnUnitCommand(RamUnit, "player", rx, ry));
        sim.Step(3);
        return null;
    }

    /// <summary>Puts <paramref name="amount"/> of item <paramref name="itemId"/> into the town's storage (as the town's own stock); returns false without a storage or the item.</summary>
    public static bool Stock(CoreSimulation sim, string itemId, int amount)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGetId(itemId, out Core.Content.DefId item))
        {
            return false;
        }

        foreach (EntityId entity in world.Buildings.Entities)
        {
            if (sim.Content.Get(world.Buildings.Get(entity).Def).Id == "storage" && world.Inventories.Has(entity))
            {
                ref Core.Heroes.Inventory stock = ref world.Inventories.Get(entity);
                stock = stock.Add(item, amount, sim.Content.Get<Core.Content.ItemDef>(item).StackSize, out int added);
                return added == amount;
            }
        }

        return false;
    }

    /// <summary>The nearest orc camp to the town that still stands, or null.</summary>
    public static SettlementRecord? NearestOrcCamp(CoreSimulation sim)
    {
        GameWorld world = sim.World!;
        Position hero = sim.Positions.Get(world.HeroEntity);
        return world.Factions.Settlements
            .Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed && !s.IsSubjugated)
            .OrderBy(s => Math.Abs(s.X - hero.TileX) + Math.Abs(s.Y - hero.TileY))
            .Cast<SettlementRecord?>().FirstOrDefault();
    }

    /// <summary>
    /// Calls the campaign against <paramref name="camp"/> with the subjugation aim and plays it through (the march, the camp, the storm,
    /// the hold); returns null once the camp is subjugated, otherwise why not.
    /// </summary>
    public static string? Subjugate(SimulationHost host, SettlementRecord camp, Action<string>? stage = null)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new CampaignSetCommand(camp.Id, FactionNames.AssaultModes[(int)AssaultMode.Subjugate], new UnitSelection([])));
        sim.Step(2);
        if (!CampaignRules.TryGet(world, out _))
        {
            return "the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason;
        }

        stage?.Invoke("muster");
        if (!StepUntil(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 12000))
        {
            return "the campaign did not pitch its camp";
        }

        stage?.Invoke("camp");
        sim.Step(60);
        host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
        stage?.Invoke("storm");
        return StepUntil(sim, () => IsSubjugated(world, camp.Id), 15000) ? null : "the camp was not subjugated in time (the hold or the storm failed)";
    }

    /// <summary>True when settlement <paramref name="id"/> is subjugated.</summary>
    public static bool IsSubjugated(GameWorld world, int id) => world.Factions.Settlements.Any(s => s.Id == id && s.IsSubjugated);

    /// <summary>Repels orc test raids (the console's <c>raidtest</c>; the real raids stop when the only camp is subjugated) until the player holds a captive; returns null, or why not.</summary>
    public static string? TakeCaptives(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        // Home first: the campaign must be over and the soldiers rested.
        StepUntil(sim, () => !CampaignRules.TryGet(world, out _), 8000);
        sim.Step(600);
        for (int attempt = 0; attempt < 4 && CaptiveRules.HeldCount(sim) == 0; attempt++)
        {
            host.Console.Execute("raidtest " + (10 + (attempt * 6)) + " auto");
            StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidRepelled) || CaptiveRules.HeldCount(sim) > 0, 14000);
            StepUntil(sim, () => world.Factions.Parties.All(p => p.Kind != PartyKind.Raid), 6000);
        }

        return CaptiveRules.HeldCount(sim) > 0 ? null
            : "no captive was taken from the repelled raids (events: " + string.Join(",", world.FactionEvents.Select(e => e.Kind + ":" + e.Shift + "/" + e.Total)) + "; parties "
                + string.Join(",", world.Factions.Parties.Select(p => p.Kind + "@" + p.Phase)) + ")";
    }

    /// <summary>Steps (days) until a neighbour of the good side has an open order; returns null, or why not.</summary>
    public static string? WaitForOrder(CoreSimulation sim)
    {
        GameWorld world = sim.World!;
        bool open() => FactionsView.Build(sim).Any(f => f.Order is not null);
        return StepUntil(sim, open, 14 * (int)sim.Calendar.TicksPerDay) ? null : "no neighbour gave an order in 14 days";
    }
}
