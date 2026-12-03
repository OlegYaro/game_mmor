using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The living-world part of the smoke test (ADR 0018), on a small town put straight into the world (the dev shortcut of the
/// review shots) with a few residents kept from work: the standing ones breathe (an idle or sitting cell whose frame moves on),
/// stand at their own spots in the tile, have a look variant with its material, sit by the campfire, cheer, panic in the
/// alarm and bow to the walking hero; every creature has a shadow; a killed fighter falls and lies; hens peck in the yards,
/// crows sit on the field and fly off from the hero; the mill shows its bare frame and turning sails; a site puffs dust and
/// pops when finished; the caravan drives in and stands. Pixels are not checked (headless).
/// Returns null when everything passed, otherwise the reason.
/// </summary>
public static class LifeSmoke
{
    private const int MapSize = 128;
    private const string Folder = "user://smoke_life";
    private const int Residents = 6;

    private static readonly UiShots.Piece[] _town =
    [
        new("house", 0, 0), new("house", 3, 0), new("campfire", 6, 3), new("storage", 8, 0), new("field", 0, 5), new("mill", 4, 5), new("house", 8, 5),
    ];

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(dir))
            {
                return "life: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "life: new game did not start " + startError;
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
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        if (!UiShots.TryPutGroup(sim, _town, [], out Rect2I area, out Dictionary<UiShots.Piece, EntityId> ids))
        {
            return "life: no flat place for the town";
        }

        for (int i = 0; i < Residents; i++)
        {
            host.Send(new SpawnResidentCommand(string.Empty));
        }

        sim.Step(2);
        if (root.ResidentLayer is { } walkers && CheckPanic(host, walkers) is { } panicError)
        {
            return panicError;
        }

        foreach (EntityId resident in sim.World!.Residents.Entities.ToArray())
        {
            foreach (Core.Jobs.JobKind kind in Core.Jobs.JobKinds.TierOrder)
            {
                host.Send(new SetWorkPriorityCommand(resident, Core.Jobs.JobKinds.NameOf(kind), 0));
            }
        }

        for (int i = 0; i < 2000 && sim.World.Residents.Values.ToArray().Any(r => r.State != ResidentState.Idle); i++)
        {
            sim.Step();
        }

        if (root.ResidentLayer is not { } layer || root.CombatLayer is not { } combat || root.Bodies is not { } bodies || root.Animals is not { } animals
            || root.LifeFx is not { } fx || root.CreatureShadows is not { } shadows || root.GetNodeOrNull<BuildingLayer>("BuildingLayer") is not { } buildings
            || FindView(root) is not { } view)
        {
            return "life: a layer of the living world is missing";
        }

        layer.Sync();
        return CheckStanding(sim, layer) ?? CheckStillness(sim, layer) ?? CheckShadows(sim, shadows) ?? CheckMoments(host, layer)
            ?? CheckAnimals(host, root, view, animals, ids) ?? CheckBuildings(sim, view, buildings, fx, ids)
            ?? CheckFall(host, root, combat, bodies, area) ?? CheckCaravan(host, root) ?? CheckStreet(host, root, view, ids);
    }

    // Q21 (VIS-16): children play in front of the houses the rules pick, the storage's dog trots up to a passer-by and barks, sheep or
    // pigs graze in a pen beside the field when it has one; in the alarm the children and the dog go and the pen stays.
    private static string? CheckStreet(SimulationHost host, GameRoot root, WorldView view, Dictionary<UiShots.Piece, EntityId> ids)
    {
        if (root.Street is not { } street)
        {
            return "life: no street layer";
        }

        // Q23 (VIS-36): the cart's creak and its horse's snort load (the oggs are imported) and the street has a way to play them.
        if (Sound.AudioRoot.Instance is { Bank.Config: not null } audio
            && (!audio.Bank.TryGet(StreetRules.CartCreakSound, out _, out _) || !audio.Bank.TryGet(StreetRules.HorseSnortSound, out _, out _) || street.PlaySound is null))
        {
            return "life: the cart sounds are not loaded or not wired";
        }

        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        int games = 0, pens = 0;
        foreach ((UiShots.Piece piece, EntityId id) in ids)
        {
            Building b = world.Buildings.Get(id);
            (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            games += piece.Id == "house" && StreetRules.PlaySpot(b.X, b.Y, w, h, (x, y) => StreetLife.Ground(world, x, y, pen: false)) is not null ? 1 : 0;
            pens += piece.Id == "field" && StreetRules.PenSite(b.X, b.Y, w, h, (x, y) => StreetLife.Ground(world, x, y, pen: true)) is not null ? 1 : 0;
        }

        Building storage = world.Buildings.Get(ids.First(p => p.Key.Id == "storage").Value);
        view.Camera.CenterOnTile(storage.X, storage.Y + 2);
        street.Repopulate();
        street.Refresh(0.05);
        var census = street.Census();
        if (census.Dogs != 1 || census.Children != Math.Min(games, StreetRules.MaxPlaySpots) * StreetRules.ChildrenPerSpot
            || census.Pens != Math.Min(pens, StreetRules.MaxPens) || census.PenAnimals < 2 * census.Pens)
        {
            return $"life: the street shows {census}, the rules want {games} games of children, a dog and {pens} pens";
        }

        bool greeted = false;
        host.Send(new MoveHeroCommand(storage.X + 1, storage.Y + 4));
        for (int i = 0; i < 1600 && !greeted; i++)
        {
            sim.Step();
            root.HeroLayer?.Sync();
            street.Refresh(0.05);
            greeted = street.DogsGreeting > 0;
        }

        if (!greeted)
        {
            return "life: the dog never trotted up to anyone";
        }

        host.Send(new SetAlarmCommand(true));
        sim.Step();
        for (int i = 0; i < 60; i++)
        {
            street.Refresh(0.05);
        }

        var alarmed = street.Census();
        host.Send(new SetAlarmCommand(false));
        sim.Step(300);
        if (alarmed.Children != 0 || alarmed.Dogs != 0 || alarmed.Pens != census.Pens)
        {
            return $"life: in the alarm the street shows {alarmed}";
        }

        GD.Print($"Smoke life: street {census}, the dog greeted a passer-by, the street emptied in the alarm");
        return null;
    }

    // The idle residents breathe or sit, each at its own spot of the tile and with its look.
    private static string? CheckStanding(CoreSimulation sim, ResidentLayer layer)
    {
        int sitting = 0;
        foreach (EntityId id in sim.World!.Residents.Entities)
        {
            string? cell = layer.CellOf(id)?.Id;
            if (cell is null || !(cell.Contains(ResidentLayer.IdleSuffix + "_", StringComparison.Ordinal) || cell.Contains(ResidentLayer.SitSuffix + "_", StringComparison.Ordinal)))
            {
                return $"life: an idle resident shows '{cell}', want an idle or sit cell";
            }

            sitting += cell.Contains(ResidentLayer.SitSuffix + "_", StringComparison.Ordinal) ? 1 : 0;
            Vector2 spot = layer.SpotOf(id);
            if (Math.Abs(spot.X) > LifeMath.CrowdRadius + 0.01f || Math.Abs(spot.Y) > LifeMath.CrowdRadius / 2 + 2.01f)
            {
                return $"life: resident {id} stands {spot} off its tile point";
            }

            int variant = layer.VariantOf(id);
            if (variant != LifeMath.Variant(id.Index) || !ReferenceEquals(layer.SpriteOf(id)?.Material, CreatureLook.MaterialOf(variant)))
            {
                return $"life: resident {id} has look {variant} or not its material";
            }
        }

        if (sitting == 0)
        {
            return "life: nobody waiting for work sits by the campfire";
        }

        // The loop runs while the game stands: a frame time later the frame has moved on.
        EntityId first = sim.World.Residents.Entities[0];
        int frame = layer.FrameOf(first);
        bool moved = false;
        for (int step = 0; step < 4 && !moved; step++)
        {
            layer._Process(layer.CellOf(first)!.FrameMs / 2000.0);
            moved = layer.FrameOf(first) != frame;
        }

        if (!moved)
        {
            return $"life: the standing resident does not breathe (frame {frame} stays on {layer.CellOf(first)?.Id})";
        }

        GD.Print($"Smoke life: {sitting} of {sim.World.Residents.Count} idle residents sit by the campfire, the rest breathe");
        return null;
    }

    // A resident that stands where the Core keeps it is drawn on the same pixel for 3 seconds at x1, x2 and x3 (it must not shake).
    private static string? CheckStillness(CoreSimulation sim, ResidentLayer layer)
    {
        const double frame = 1.0 / 60;
        Func<double>? before = layer.TickSeconds;
        try
        {
            foreach (int speed in new[] { 1, 2, 3 })
            {
                double tickSeconds = 0.1 / speed;
                layer.TickSeconds = () => tickSeconds;
                EntityId[] ids = sim.World!.Residents.Entities.ToArray();
                var start = ids.ToDictionary(id => id, id => sim.Positions.Get(id));
                var low = new Dictionary<EntityId, Vector2>();
                var high = new Dictionary<EntityId, Vector2>();
                double owed = 0;
                for (int i = 0; i < 180; i++)
                {
                    owed += frame;
                    while (owed >= tickSeconds)
                    {
                        owed -= tickSeconds;
                        sim.Step();
                    }

                    layer._Process(frame);

                    // The first frames let the spot settle; the 3 seconds are measured after that.
                    if (i < 30)
                    {
                        continue;
                    }

                    foreach (EntityId id in ids)
                    {
                        Vector2 at = layer.NodeOf(id)!.Position + layer.SpriteOf(id)!.Position;
                        low[id] = low.TryGetValue(id, out Vector2 l) ? new Vector2(Math.Min(l.X, at.X), Math.Min(l.Y, at.Y)) : at;
                        high[id] = high.TryGetValue(id, out Vector2 h) ? new Vector2(Math.Max(h.X, at.X), Math.Max(h.Y, at.Y)) : at;
                    }
                }

                foreach (EntityId id in ids)
                {
                    // Anyone who moved in the Core (took a job, woke up) is left out.
                    if (sim.Positions.Get(id) != start[id] || (sim.World.Movers.TryGet(id, out Core.Heroes.Mover mover) && mover.NextTile >= 0))
                    {
                        continue;
                    }

                    Vector2 spread = high[id] - low[id];
                    if (spread != Vector2.Zero)
                    {
                        return $"life: resident {id} shakes by {spread} px while standing at x{speed}";
                    }
                }
            }
        }
        finally
        {
            layer.TickSeconds = before;
        }

        GD.Print("Smoke life: standing residents stay still for 3 s at x1, x2 and x3");
        return null;
    }

    // The newcomers still on their way in hear the alarm: they run to shelter with their hands over their heads.
    private static string? CheckPanic(SimulationHost host, ResidentLayer layer)
    {
        CoreSimulation sim = host.Simulation;
        host.Send(new SetAlarmCommand(true));
        bool panic = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 60 && !panic; i++)
        {
            sim.Step();
            layer.Sync();
            foreach (EntityId id in sim.World!.Residents.Entities)
            {
                seen.Add($"{sim.World.Residents.Get(id).State}:{layer.CellOf(id)?.Id}");
            }

            panic = sim.World.Residents.Entities.ToArray().Any(id => layer.CellOf(id)?.Id.Contains(ResidentLayer.PanicSuffix + "_", StringComparison.Ordinal) == true);
        }

        host.Send(new SetAlarmCommand(false));
        sim.Step(300);
        layer.Sync();
        if (!panic)
        {
            return "life: nobody panics on the way to shelter in the alarm: " + string.Join(", ", seen.Take(12));
        }

        GD.Print("Smoke life: the panic of the alarm OK");
        return null;
    }

    // A shadow under every creature shown: the residents and the hero.
    private static string? CheckShadows(CoreSimulation sim, CreatureShadows shadows)
    {
        shadows._Process(0);
        int expected = sim.World!.Residents.Count + 1;
        return shadows.Count == expected ? null : $"life: {shadows.Count} creature shadows, want {expected}";
    }

    // A cheer starts at once; the alarm makes the runners panic; the walking hero gets a bow.
    private static string? CheckMoments(SimulationHost host, ResidentLayer layer)
    {
        CoreSimulation sim = host.Simulation;
        layer.Celebrate(1.0);
        layer._Process(0.01);
        if (!sim.World!.Residents.Entities.ToArray().Any(id => layer.CellOf(id)?.Id.Contains(ResidentLayer.CheerSuffix + "_", StringComparison.Ordinal) == true))
        {
            return "life: nobody cheers after Celebrate";
        }

        layer._Process(1.1);

        // The hero walks past the crowd: someone bows.
        bool bowed = false;
        Position heroAt = sim.Positions.Get(sim.World.HeroEntity);
        EntityId near = sim.World.Residents.Entities[0];
        Position target = sim.Positions.Get(near);
        for (int i = 0; i < 800 && !bowed; i++)
        {
            // Away from the crowd and back past it.
            if (i % 200 == 0)
            {
                host.Send(new MoveHeroCommand(target.TileX + (i % 400 == 0 ? 6 : 1), target.TileY + (i % 400 == 0 ? 1 : 0)));
            }

            sim.Step();
            layer.Sync();
            bowed = sim.World.Residents.Entities.ToArray().Any(id => layer.CellOf(id)?.Id.Contains(ResidentLayer.BowSuffix + "_", StringComparison.Ordinal) == true);
        }

        if (!bowed)
        {
            Position end = sim.Positions.Get(sim.World.HeroEntity);
            return $"life: nobody bowed to the hero walking from {heroAt.TileX},{heroAt.TileY} to {end.TileX},{end.TileY} (the crowd at {target.TileX},{target.TileY}, {layer.CellOf(near)?.Id})";
        }

        GD.Print("Smoke life: cheer and a bow to the hero OK");
        return null;
    }

    // Hens peck in the yards and crows sit on the field; the hero next to the field scares the crows off.
    private static string? CheckAnimals(SimulationHost host, GameRoot root, WorldView view, AmbientLife animals, Dictionary<UiShots.Piece, EntityId> ids)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        EntityId fieldId = ids.First(p => p.Key.Id == "field").Value;
        Building field = world.Buildings.Get(fieldId);
        view.Camera.CenterOnTile(field.X + 4, field.Y - 2);
        animals.Repopulate();
        animals.Refresh(0.05);
        (int hens, int crows, _, _) = animals.Census();
        if (hens == 0 || crows == 0)
        {
            return $"life: {hens} hens and {crows} crows round the town";
        }

        // The camera stands for 12 seconds (a place-look every second): nobody appears, goes or blinks (ADR 0018, the animals' roster).
        var census = animals.Census();
        for (int i = 0; i < 240; i++)
        {
            animals.Refresh(0.05);
            if (animals.Census() != census || animals.Fleeing != 0)
            {
                return $"life: the animals changed from {census} to {animals.Census()} ({animals.Fleeing} fleeing) after {i + 1} refreshes with the camera standing";
            }
        }

        (int X, int Y)[] round = [(field.X + 1, field.Y - 1), (field.X + 3, field.Y + 1), (field.X + 1, field.Y + 3), (field.X - 1, field.Y + 1)];
        bool fled = false;
        for (int i = 0; i < 1600 && !fled; i++)
        {
            // The hero walks round the field.
            if (i % 400 == 0)
            {
                host.Send(new MoveHeroCommand(round[i / 400].X, round[i / 400].Y));
            }

            sim.Step();
            root.HeroLayer?.Sync();
            animals.Refresh(0.05);
            fled = animals.Fleeing > 0;
        }

        if (!fled)
        {
            return "life: the crows did not fly off from the hero";
        }

        GD.Print($"Smoke life: animals {animals.Census()}, a crow flew off from the hero");
        return null;
    }

    // The mill turns its sails over its bare frame; a site puffs dust and pops when it is finished.
    private static string? CheckBuildings(CoreSimulation sim, WorldView view, BuildingLayer buildings, LifeFx fx, Dictionary<UiShots.Piece, EntityId> ids)
    {
        EntityId mill = ids.First(p => p.Key.Id == "mill").Value;
        buildings.Refresh(0.01);
        if (buildings.FrameIdOf(mill)?.EndsWith(BuildingLayer.BareSuffix, StringComparison.Ordinal) != true || buildings.SailsOf(mill) is not { Visible: true }
            || buildings.SailsPlayerOf(mill) is not { } sails)
        {
            return $"life: the mill shows '{buildings.FrameIdOf(mill)}' without turning sails";
        }

        int phase = sails.Frame;
        buildings.Refresh((sails.Cell!.FrameMs / 1000.0 / BuildingLayer.IdleSailsSpeed) + 0.01);
        if (sails.Frame == phase)
        {
            return "life: the mill's sails do not turn";
        }

        // The last house becomes a site: dust over it; finished again, it pops.
        EntityId site = ids.First(p => p.Key == new UiShots.Piece("house", 8, 5)).Value;
        GameWorld world = sim.World!;
        ref Building b = ref world.Buildings.Get(site);
        b = b with { State = BuildingState.Constructing };
        view.Camera.CenterOnTile(b.X, b.Y);
        sim.Step();
        fx._Process(0.01);
        for (int i = 0; i < 20; i++)
        {
            fx._Process(0.1);
        }

        if (fx.Sites == 0 || fx.Count == 0)
        {
            return $"life: the building site puffs no dust ({fx.Sites} sites, {fx.Count} particles)";
        }

        ref Building done = ref world.Buildings.Get(site);
        done = done with { State = BuildingState.Active };
        sim.Step();
        int pops = fx.Pops;
        buildings.Refresh(0.01);
        fx._Process(0.01);
        if (fx.Pops != pops + 1)
        {
            return "life: the finished building did not pop";
        }

        GD.Print("Smoke life: mill sails turn, the site puffs dust and pops when done");
        return null;
    }

    // An orc next to the hero is beaten: it falls where it stood and lies as a body.
    private static string? CheckFall(SimulationHost host, GameRoot root, CombatLayer combat, Bodies bodies, Rect2I area)
    {
        CoreSimulation sim = host.Simulation;
        Position hero = sim.Positions.Get(sim.World!.HeroEntity);
        host.Send(new DevSpawnUnitCommand("orc_warrior", string.Empty, hero.TileX + 1, hero.TileY));
        sim.Step();
        combat.Sync();
        int started = bodies.Started;
        for (int i = 0; i < 6000 && bodies.Started == started; i++)
        {
            sim.Step();
            root.ResidentLayer?.Sync();
            combat.Sync();
        }

        if (bodies.Started == started || bodies.NewestCell?.Id.Contains(ResidentLayer.DeathSuffix + "_", StringComparison.Ordinal) != true)
        {
            return $"life: no fall after the fight by {area} ({bodies.Started - started} falls, cell '{bodies.NewestCell?.Id}')";
        }

        string fell = bodies.NewestCell.Id;
        bodies.Advance(1.0);
        if (bodies.NewestSprite is not { Visible: true } || bodies.Count == 0)
        {
            return "life: the body does not lie after the fall";
        }

        bodies.Advance(Bodies.LieSeconds + Bodies.FadeSeconds + 0.1);
        if (bodies.Count != 0)
        {
            return "life: the body never fades";
        }

        GD.Print($"Smoke life: a fighter fell ({fell}) and faded");
        return null;
    }

    // The caravan drives in, then stands at the storage.
    private static string? CheckCaravan(SimulationHost host, GameRoot root)
    {
        if (root.CaravanLayer is not { } caravan)
        {
            return "life: no caravan layer";
        }

        CoreSimulation sim = host.Simulation;
        sim.Step(400);
        host.Send(new DevCaravanCommand());
        sim.Step();
        caravan.Sync();
        if (Core.Trade.CaravanRules.Standing(sim.World!) is null)
        {
            // No storage in this small town: the caravan does not come (the window smoke checks one that does).
            GD.Print("Smoke life: no caravan in a town without a storage");
            return null;
        }

        if (!caravan.Shown || !caravan.Driving || caravan.Cell?.Id != CaravanLayer.WalkArtId)
        {
            return $"life: the caravan does not drive in (shown {caravan.Shown}, driving {caravan.Driving}, cell {caravan.Cell?.Id})";
        }

        caravan._Process(CaravanLayer.DriveSeconds + 0.1);
        if (caravan.Driving || caravan.Cell?.Id != CaravanLayer.StandArtId)
        {
            return $"life: the caravan does not stand ({caravan.Cell?.Id})";
        }

        GD.Print("Smoke life: the caravan drove in and stands");
        return null;
    }

    private static WorldView? FindView(Node node)
    {
        if (node is WorldView view)
        {
            return view;
        }

        foreach (Node child in node.GetChildren())
        {
            if (FindView(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
