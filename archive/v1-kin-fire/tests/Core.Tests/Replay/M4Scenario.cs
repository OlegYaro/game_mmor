using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Replay;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Replay;

/// <summary>
/// The M4 acceptance scenario (golden <c>scenario_m4</c>, ADR 0014 ж, slice C6), played by a bot that decides from the
/// running simulation: on a new 512² game with an orc camp the hero founds a village (campfire, storages, houses, town hall,
/// a forge of level <see cref="ForgeLevel"/>), <see cref="Guards"/> guards, <see cref="Archers"/> archers and
/// <see cref="Farmers"/> farmers are spawned; a forced orc raid of <see cref="RaidPoints"/> points is beaten; then the hero
/// with <see cref="RaidFighters"/> guards walks to the camp, the raid breaks the gate, kills the garrison, plunders the
/// camp for four hours and destroys its hall; the party walks home and the fighters go back to their posts; the orcs'
/// retaliation comes 3–7 days later and is beaten too. The scenario ends <see cref="TailTicks"/> after the retaliation is
/// over and the alarm is off; it must fit in <see cref="TickBudget"/>.
/// </summary>
internal static class M4Scenario
{
    /// <summary>Raid points of the forced raid at the start.</summary>
    public const int RaidPoints = 150;

    /// <summary>Guards spawned (the raid takes <see cref="RaidFighters"/> of them).</summary>
    public const int Guards = 12;

    /// <summary>Archers spawned (they stay home).</summary>
    public const int Archers = 4;

    /// <summary>Farmers spawned.</summary>
    public const int Farmers = 4;

    /// <summary>Fighters that go with the hero (ADR 0014 ж: "герой с 8 бойцами").</summary>
    public const int RaidFighters = 8;

    /// <summary>Level of the forge the soldiers' weapons come from.</summary>
    public const int ForgeLevel = 2;

    /// <summary>The limit for the whole scenario: twelve game days.</summary>
    public const long TickBudget = 12 * 9000;

    /// <summary>Ticks recorded after the retaliation is over.</summary>
    public const long TailTicks = 50;

    /// <summary>Hero legs on the way to the camp and back, in tiles.</summary>
    private const int Leg = 10;

    /// <summary>New-game parameters (the shared 512² map with a site of each race).</summary>
    public static NewGameOptions Options { get; } = new(0xFAC1, 512, Difficulty.Normal);

    /// <summary>Called every 250 ticks while the bot waits (diagnostics of a failing run); null otherwise.</summary>
    public static Action<Simulation>? Probe { get; set; }

    /// <summary>The stage the bot reached (for failure messages).</summary>
    public static string Stage { get; private set; } = string.Empty;

    /// <summary>Plays the script on a new game (of <paramref name="content"/>, the real data by default) and records it.</summary>
    public static ReplayFile Record(Core.Content.ContentCatalog? content = null)
    {
        Simulation sim = Simulation.CreateNewGame(content ?? SimTestData.Real, Options);
        GameWorld world = sim.World!;
        SettlementRecord camp = world.Factions.Settlements.FirstOrDefault(s => s.Faction == OrcFaction(sim));
        if (camp.Id == 0)
        {
            throw new InvalidOperationException("The scenario's map has no orc camp.");
        }

        var recorder = new ReplayRecorder(sim);
        void Order(ISimCommand command)
        {
            recorder.Enqueue(command);
            sim.Step();
        }

        Stage = "village";
        // Gold for the soldiers' wages (wave 3, К8: unpaid, one leaves a day); the lumber is also the archers' arrows (К10).
        foreach ((string item, int count) in new[] { ("wood", 600), ("stone", 200), ("berries", 400), ("lumber", 60), ("stone_block", 40), ("ingot", 10), ("gold", 1000) })
        {
            Order(new GiveItemCommand(item, count));
        }

        (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
        EntityId campfire = Place(sim, Order, "campfire", (hx, hy));
        Building center = world.Buildings.Get(campfire);
        (int cx, int cy) = (center.X, center.Y);
        EntityId storage = Place(sim, Order, "storage", (cx, cy));
        Place(sim, Order, "storage", (cx, cy));
        // Wave 3 (MOT-003): the camp allows four houses; the other six come with the village below.
        for (int i = 0; i < 4; i++)
        {
            Place(sim, Order, "house", (cx, cy));
        }

        StepUntil(sim, () => world.Buildings.Values.ToArray().All(b => b.State == BuildingState.Active));
        Order(M3aScenario.WalkNextTo(sim, storage));
        StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving);
        Order(new DepositHeroItemsCommand(storage));
        foreach (string profession in Enumerable.Repeat("farmer", Farmers).Concat(Enumerable.Repeat("guard", Guards)).Concat(Enumerable.Repeat("archer", Archers)))
        {
            Order(new SpawnResidentCommand(profession));
        }

        // Village era (wave 5a: the town hall needs the chief's fame), then the forge for the soldiers' weapons.
        Order(new DevFameCommand(sim.Content.Chief.LevelFame[1]));
        EntityId hall = Place(sim, Order, "town_hall", (cx, cy));
        StepUntil(sim, () => world.Buildings.Get(hall).State == BuildingState.Active);
        for (int i = 0; i < 6; i++)
        {
            Place(sim, Order, "house", (cx, cy));
        }

        StepUntil(sim, () => world.Buildings.Values.ToArray().All(b => b.State == BuildingState.Active));
        EntityId forge = Place(sim, Order, "forge", (cx, cy));
        StepUntil(sim, () => world.Buildings.Get(forge).State == BuildingState.Active);
        for (int level = 2; level <= ForgeLevel; level++)
        {
            Order(new UpgradeBuildingCommand(forge));
            StepUntil(sim, () => world.Buildings.Get(forge).State == BuildingState.Active);
        }

        // 1. A raid on the village is beaten. Step 4 wave 4.6: with regiments of 24 the twelve guards would stand in one, so the eight
        // that go with the hero are made regiment 1 first (squadMax 8 made them a squad of their own before) and fight the raid together.
        Stage = "first raid";
        List<EntityId> regiment = [.. Soldiers(sim, "guard").Take(RaidFighters)];
        Order(new SetSquadCommand(1, new UnitSelection(regiment)));
        Order(new DevForceRaidCommand("orc", RaidPoints));
        StepUntil(sim, () => world.Factions.Parties.Count > 0 && world.Factions.Parties.All(p => p.State == PartyState.Returning) || world.Factions.Parties.Count == 0
            && world.FactionEvents.Any(e => e.Kind is FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated));
        StepUntil(sim, () => !world.Combat.Alarm.On);

        // 2. The hero and eight guards go for the camp.
        Stage = "march";
        List<EntityId> party = Soldiers(sim, "guard").OrderBy(e => regiment.Contains(e) ? 0 : 1).Take(RaidFighters).ToList(); // the regiment first
        Order(UnitOrderCommand.Follow(new UnitSelection(party)));
        Order(CampaignSetCommand.Raid(camp.Id, "plunder")); // step 4, wave 4.13: set_raid_mode merged into campaign_set
        WalkTo(sim, Order, () => Target(sim, camp, 40), party);
        WalkTo(sim, Order, () => Target(sim, camp, 20), party);

        // 3. The assault: the gate, the garrison, then four hours of plunder.
        Stage = "assault";
        StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SettlementPlundered) || !PlayerRaidRules.HasParty(world));
        if (!world.FactionEvents.Any(e => e.Kind == FactionEventKind.SettlementPlundered))
        {
            throw new InvalidOperationException("The hero's raid ended without the plunder.");
        }

        // 4. Then the hall (step 4, wave 4.13: «Разорить» again while the camp recovers burns it).
        Stage = "destroy";
        Order(CampaignSetCommand.Raid(camp.Id, "plunder"));
        StepUntil(sim, () => StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord s) && s.State == SettlementState.Destroyed || !PlayerRaidRules.HasParty(world));
        if (!StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord destroyed) || destroyed.State != SettlementState.Destroyed)
        {
            throw new InvalidOperationException("The hero's raid ended without destroying the camp.");
        }

        // 5. Home, the soldiers back to their posts.
        Stage = "home";
        List<EntityId> back = party.Where(e => CombatRules.IsAlive(sim, e)).ToList();
        WalkTo(sim, Order, () => (cx, cy), back);
        back = back.Where(e => CombatRules.IsAlive(sim, e)).ToList();
        if (back.Count > 0)
        {
            Order(UnitOrderCommand.Release(new UnitSelection(back)));
        }

        // 6. The retaliation comes and is beaten.
        Stage = "retaliation";
        long destroyedAt = world.FactionEvents.Last(e => e.Kind == FactionEventKind.SettlementDestroyed).Tick;
        StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidArrived && e.Tick > destroyedAt)
            || !world.Factions.Parties.Any(p => p.Kind == PartyKind.Retaliation));
        StepUntil(sim, () => !world.Factions.Parties.Any(p => p.Kind == PartyKind.Retaliation && p.State != PartyState.Returning) && !world.Combat.Alarm.On);
        sim.Step((int)TailTicks);
        Stage = "done";
        return recorder.ToReplay();
    }

    /// <summary>The orcs' faction.</summary>
    public static byte OrcFaction(Simulation sim) => FactionIds.TryOfRace(sim.Content, "orc", out byte orc) ? orc : throw new InvalidOperationException("no orcs");

    // Residents of `profession` that can be ordered, by entity order.
    private static List<EntityId> Soldiers(Simulation sim, string profession)
    {
        GameWorld world = sim.World!;
        var soldiers = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (sim.Content.Get(residents[i].Profession).Id == profession && CommandOrders.IsCommandable(sim, owners[i]))
            {
                soldiers.Add(owners[i]);
            }
        }

        soldiers.Sort((a, b) => a.Index.CompareTo(b.Index));
        return soldiers;
    }

    // The point `distance` tiles from the camp on the line towards the village center.
    private static (int X, int Y) Target(Simulation sim, SettlementRecord camp, int distance)
    {
        Territory territory = Construction.GetTerritory(sim)!.Value;
        long dx = territory.CenterX - camp.X;
        long dy = territory.CenterY - camp.Y;
        long length = RaidParty.ISqrt((dx * dx) + (dy * dy));
        return ((int)(camp.X + (dx * distance / length)), (int)(camp.Y + (dy * distance / length)));
    }

    // The passable ground tile nearest to (x, y), ring by ring.
    private static (int X, int Y) Near(Simulation sim, int x, int y)
    {
        GameWorld world = sim.World!;
        PassabilityGrid grid = world.PathfinderFor(PathSide.Player).Grid;
        (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
        for (int r = 0; r < 32; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.Contains(tx, ty) && grid.IsPassable(tx, ty)
                        && world.SiegeHooks.RaiseAt(grid.Index(tx, ty)) == 0 && world.Fog.GetState(tx, ty) != Core.Fog.FogState.Unknown
                        && world.PathfinderFor(PathSide.Player).IsReachable(hx, hy, tx, ty))
                    {
                        return (tx, ty);
                    }
                }
            }
        }

        throw new InvalidOperationException($"Nothing reachable near {x},{y}.");
    }

    // The hero walks to the goal (a point; the passable explored tile nearest to it at the end) in legs of at most `Leg`
    // tiles (the hero walks only to explored tiles); after each leg it waits (at most a game hour) for the fighters to come
    // within a few tiles.
    private static void WalkTo(Simulation sim, Action<ISimCommand> order, Func<(int X, int Y)> goal, List<EntityId> followers)
    {
        GameWorld world = sim.World!;
        (int gx, int gy) = goal();
        for (int legs = 0; legs < 200; legs++)
        {
            (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
            int distance = AgentMovement.Distance(hx, hy, gx, gy);
            (int lx, int ly) = distance <= Leg ? Near(sim, gx, gy) : Near(sim, hx + ((gx - hx) * Leg / distance), hy + ((gy - hy) * Leg / distance));
            if (distance <= Leg && (lx, ly) == (hx, hy))
            {
                return;
            }

            order(new MoveHeroCommand(lx, ly));
            StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving);
            long waitUntil = sim.Tick + 375;
            StepUntil(sim, () => sim.Tick >= waitUntil || followers.All(f => !CombatRules.IsAlive(sim, f)
                || AgentMovement.Distance(sim.Positions.Get(f).TileX, sim.Positions.Get(f).TileY, lx, ly) <= 6));
        }

        throw new InvalidOperationException($"The hero did not get to {gx},{gy}.");
    }

    // Places `id` near `near` (the first valid spot with a free tile all around, so no pocket of buildings traps anyone)
    // and returns the new building.
    private static EntityId Place(Simulation sim, Action<ISimCommand> order, string id, (int X, int Y) near)
    {
        (int x, int y) = Spaced(sim, id, near);
        order(new PlaceBuildingCommand(id, x, y));
        BuildingEvent placed = sim.World!.BuildingEvents[^1];
        if (placed.Result != BuildResult.Ok)
        {
            throw new InvalidOperationException($"{id} at {x},{y}: {placed.Result}");
        }

        return placed.Building;
    }

    // The valid placement of `id` nearest to `near` (rings outwards, rows, columns) whose footprint has two free tiles
    // around it on every side, so the buildings never close a pocket.
    private static (int X, int Y) Spaced(Simulation sim, string id, (int X, int Y) near)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGet(id, out Core.Content.BuildingDef def))
        {
            throw new InvalidOperationException($"No building {id}.");
        }

        (int width, int height) = Construction.FootprintOf(def, 0);
        for (int ring = 2; ring < 64; ring++)
        {
            for (int y = near.Y - ring; y <= near.Y + ring; y++)
            {
                for (int x = near.X - ring; x <= near.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - near.X), Math.Abs(y - near.Y)) == ring && Construction.CheckPlacement(sim, id, x, y, 0).IsOk
                        && Free(world, x - 2, y - 2, width + 4, height + 4))
                    {
                        return (x, y);
                    }
                }
            }
        }

        throw new InvalidOperationException($"No spaced place for {id} near {near.X},{near.Y}.");
    }

    private static bool Free(GameWorld world, int x0, int y0, int width, int height)
    {
        for (int y = y0; y < y0 + height; y++)
        {
            for (int x = x0; x < x0 + width; x++)
            {
                if (world.Tiles.IsOccupied(x, y))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void StepUntil(Simulation sim, Func<bool> done)
    {
        while (!done())
        {
            sim.Step();
            if (Probe is not null && sim.Tick % 250 == 0)
            {
                Probe(sim);
            }

            if (sim.Tick > TickBudget)
            {
                throw new InvalidOperationException($"The M4 scenario did not finish within {TickBudget} ticks (stage: {Stage}).");
            }
        }
    }
}
