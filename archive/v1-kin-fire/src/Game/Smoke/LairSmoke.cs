using Core.Combat;
using Core.Entities;
using Core.Loot;
using Core.Sim;
using Core.WorldGen;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The places of power of wave 4 in the game scene (ADR 0025): every lair has the art of its kind and of a taken place; the card of
/// a place and its map label are worded (no raw key); the hero next to a place brings out its guard, whose fighters have their
/// art (the wolf's own); the guard's fall hands the place over with the words of the letter «Найдено…»; an outpost without a
/// garrison shows its stock and its cart in the inspector (step 2 wave 2.4б). Returns null when everything passed, otherwise the reason.
/// </summary>
public static class LairSmoke
{
    private const int MapSize = 512;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_lairs")))
            {
                return "lairs: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "lairs: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Run(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (!LairSites.IsEnabled(sim) || LairSites.All(sim).Count == 0)
        {
            return "lairs: no place of power on the map (loot.json lairs, a 512² map)";
        }

        if (!WorldArt.TryGetShared(out WorldArt art, out string artError))
        {
            return "lairs: no world art: " + artError;
        }

        foreach (int point in LairSites.All(sim))
        {
            string kind = LairSites.KindOf(sim, point).Id;
            if (WorldArt.LairObjectOf(kind) == WorldObject.PoiLair || !art.Table.TryGet("poi_lair_" + kind, out _))
            {
                return $"lairs: the {kind} has no art of its own";
            }

            foreach (string text in new[] { LairText.Card(root, sim, point), LairText.MapLabel(root, sim, point) })
            {
                if (text.Contains("lair.", StringComparison.Ordinal) || text.Contains("unit.", StringComparison.Ordinal) || text.Length < 8)
                {
                    return $"lairs: a raw key in the words of the {kind}: '{text}'";
                }
            }
        }

        if (!art.Table.TryGet("poi_lair_taken", out _) || !CellAnimation.TryGetFacingCells(art.Table, "enemy_wolf_walk", new AtlasCell[CellAnimation.FacingCount]))
        {
            return "lairs: no art of a taken place or of the wolf";
        }

        // The hero next to the nearest place brings its guard out; the guard falls and the place is the player's.
        Position at = sim.Positions.Get(world.HeroEntity);
        int nearest = LairSites.All(sim).OrderBy(p => Math.Max(Math.Abs(world.Pois.Get(p).X - at.TileX), Math.Abs(world.Pois.Get(p).Y - at.TileY))).First();
        PointOfInterest poi = world.Pois.Get(nearest);
        (int hx, int hy) = Near(world, poi.X, poi.Y, 5);
        sim.Positions.Get(world.HeroEntity) = CoreSimulation.TileCenter(hx, hy);
        for (int i = 0; i < 40 && LairSites.OccupantsOf(sim, nearest).Count == 0; i++)
        {
            sim.Step();
        }

        List<EntityId> guard = LairSites.OccupantsOf(sim, nearest);
        if (guard.Count == 0 || !world.LairEvents.Any(e => e.Kind == LairEventKind.GuardSeen && e.Point == nearest))
        {
            return "lairs: the hero next to a place did not bring its guard out";
        }

        foreach (EntityId fighter in guard)
        {
            host.Send(new DevKillCommand(fighter));
        }

        sim.Step(2);
        if (!world.Pois.IsOpened(nearest) || !world.LairEvents.Any(e => e.Kind == LairEventKind.Taken && e.Point == nearest))
        {
            return "lairs: the guard fell but the place was not taken";
        }

        var moment = new Game.Cinema.Moment(Game.Cinema.MomentKind.LairTaken, sim.Tick, poi.X, poi.Y) { Name = LairSites.KindOf(sim, nearest).Id };
        Game.Cinema.MomentCard card = Game.Cinema.MomentText.For(moment, Construction(sim), sim.Calendar.TicksPerDay / Calendar.HoursPerDay, sim.Content);
        string title = card.LetterTitle?.Key is { } key ? root.Tr(key) : string.Empty;
        if (title.Length == 0 || title.Contains("letter.", StringComparison.Ordinal))
        {
            return $"lairs: the letter «Найдено…» has no words ('{title}')";
        }

        // Step 2 wave 2.4б (ADR 0041): an outpost without a garrison shows its stock «N из 500» and its cart, no rule about soldiers.
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 5, 5, out int x, out int y))
        {
            return "lairs: no free area for an outpost";
        }

        EntityId outpost = BuildingRenderSmoke.PutFinished(sim, "outpost", x + 1, y + 1, 0, made);
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        inspector.Show(outpost);
        int capacity = Core.Economy.Storages.CapacityOf(sim.Content, world.Buildings.Get(outpost));
        string fill = string.Format(System.Globalization.CultureInfo.InvariantCulture, root.Tr("ui.inspector.outpost.fill"), 0, capacity);
        if (inspector.Ribbon.Text != fill)
        {
            return $"lairs: the outpost's line says '{inspector.Ribbon.Text}', want '{fill}'";
        }

        string cart = inspector.OutpostCartText;
        return cart.Length > 8 && !cart.Contains("ui.", StringComparison.Ordinal) && inspector.WorkStatusText.Length == 0
            ? null
            : $"lairs: the outpost's cart line is '{cart}' (status '{inspector.WorkStatusText}')";
    }

    // The era id the letters address the ruler by.
    private static string Construction(CoreSimulation sim) => Core.Buildings.Construction.CurrentEra(sim).Id;

    // A passable tile `distance` tiles from (x, y), ring order.
    private static (int X, int Y) Near(GameWorld world, int x, int y, int distance)
    {
        for (int ty = y - distance; ty <= y + distance; ty++)
        {
            for (int tx = x - distance; tx <= x + distance; tx++)
            {
                if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == distance && world.Pathfinder.Grid.Contains(tx, ty) && world.Pathfinder.Grid.IsPassable(tx, ty))
                {
                    return (tx, ty);
                }
            }
        }

        return (x, y);
    }
}
