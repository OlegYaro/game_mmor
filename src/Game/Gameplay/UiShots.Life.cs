using System.Globalization;
using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The living-world review scene (<c>-- --ui-shots-scene=life</c>, <c>UI_SHOTS_SCENE=life tools/ui-shots.sh</c>; ADR 0018): the
/// atmosphere town with a building site beside it and sixty residents, then close shots of the crowd at the campfire (twice,
/// a moment apart, so the breathing and the sitting show), the hens in the yards, the crows on the fields, the mill's sails,
/// the dust over the site, the hero walking through the crowd (the bows), a cheer with confetti, the alarm (panic), a fight
/// with orcs (strikes, hit flashes, a fall), the caravan driving in and standing, and the deer at the forest's edge.
/// </summary>
public partial class UiShots
{
    private const int LifeResidents = 60;
    private const float LifeZoom = 8f;

    private async Task RunLifeAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!TryPutGroup(sim, _town, [], out Rect2I area, out Dictionary<Piece, EntityId> ids))
            {
                GD.PushError("UI_SHOTS: no flat place for the town");
                return;
            }

            GameWorld world = sim.World!;
            Vector2I fire = TileOf(world, ids, "campfire");
            Vector2I mill = TileOf(world, ids, "mill");
            Vector2I field = TileOf(world, ids, "wheat_field");
            Vector2I house = TileOf(world, ids, "house");
            for (int i = 0; i < LifeResidents; i++)
            {
                _host.Send(new SpawnResidentCommand(string.Empty));
            }

            sim.Step(300);
            Vector2I? site = PlaceSite(sim, area);
            sim.Step(2);
            WorldView? view = FindView(_root);
            if (view is null)
            {
                GD.PushError("UI_SHOTS: no world view");
                return;
            }

            view.Camera.FollowProvider = null;
            view.Camera.FollowTarget = null;
            view.Camera.KeyPanEnabled = true;
            view.Camera.Release();
            _root.GetNode<CanvasLayer>("Ui").Visible = false;
            if (GetParent()?.GetNodeOrNull<CanvasItem>("Overlay/Toasts") is { } toasts)
            {
                toasts.Visible = false;
            }

            Vector2I centre = area.Position + (area.Size / 2);
            GD.Print($"UI_SHOTS life town at {area}, campfire {fire}, mill {mill}, site {site}, {world.Residents.Count} residents");
            await FortShot(view, "life_town_z2", centre, 2);
            await LifeShot(view, "life_campfire_a", fire);
            await Seconds(0.5);
            await LifeShot(view, "life_campfire_b", fire);
            PrintPoses(sim);
            await LifeShot(view, "life_yard", house + new Vector2I(1, 2));
            await LifeShot(view, "life_field", field + new Vector2I(1, 1));
            await LifeShot(view, "life_mill", mill + new Vector2I(1, 1));
            if (site is { } s)
            {
                await LifeShot(view, "life_site_first", s);
                await Seconds(1.5);
                await LifeShot(view, "life_site", s);
                GD.Print($"UI_SHOTS site dust: {_root.LifeFx?.Sites} sites, {_root.LifeFx?.Count} particles, state {sim.World!.Buildings.Values.ToArray().Count(b => b.State == BuildingState.Constructing)} constructions");
            }

            AmbientLife? animals = _root.Animals;
            GD.Print($"UI_SHOTS animals {animals?.Census()}");

            // The hero walks through the crowd at the campfire: the idle ones near it bow.
            _host.Send(new MoveHeroCommand(fire.X + 2, fire.Y + 2));
            await RunTicks(sim, 25);
            await LifeShot(view, "life_bow", fire);

            // The caravan drives in to the storage and stands there.
            _host.Send(new DevCaravanCommand());
            sim.Step();
            await Seconds(1.2);
            if (_root.CaravanLayer is { Tile: >= 0 } caravan)
            {
                Vector2I at = new(caravan.Tile % world.Size, caravan.Tile / world.Size);
                await FortShot(view, "life_caravan_coming", at, 3, 4f);
                await Seconds(2.5);
                await FortShot(view, "life_caravan_standing", at, 3, 6f);
                GD.Print($"UI_SHOTS caravan at {at}, cell {caravan.Cell?.Id}");
            }
            else
            {
                GD.Print("UI_SHOTS caravan did not come");
            }

            // A cheer with confetti over the campfire.
            _root.ResidentLayer?.Celebrate(ResidentLayer.CheerSeconds);
            _root.LifeFx?.Celebrate();
            await Seconds(0.4);
            await FortShot(view, "life_cheer_z6", fire, 3, 6f);

            // The alarm: the residents run to shelter in panic.
            _host.Send(new SetAlarmCommand(true));
            await RunTicks(sim, 6);
            await FortShot(view, "life_panic_z6", fire, 3, 6f);
            _host.Send(new SetAlarmCommand(false));
            await RunTicks(sim, 80);

            // A fight on the open ground west of the town; the shots catch the blows, a hit and a fall.
            await Fight(view, sim, area.Position + new Vector2I(-7, area.Size.Y / 2));

            // Every new animation side by side on the open ground (still frames, the looks as the game draws them).
            await Gallery(view, area.Position + new Vector2I(-16, -16));

            // Deer at the forest's edge, out of the town.
            Vector2I? edge = Nearest(world, centre + new Vector2I(14, 14), (x, y) => world.Map.Terrain.GetBiome(x, y) is Biome.Meadow or Biome.Forest
                && world.Tiles.GetEffectiveResource(x, y) == ResourceKind.None && LifeMath.Hash((x * 7919) + y, 20) % AmbientLife.DeerRarity == 0
                && world.Tiles.GetEffectiveResource(x + 1, y) == ResourceKind.Tree, 120);
            if (edge is { } e)
            {
                await LifeShot(view, "life_deer", e);
                animals?.Repopulate();
                await Seconds(1.2);
                await LifeShot(view, "life_deer_later", e);
            }

            Vector2I? lake = Nearest(world, centre, (x, y) => world.Map.Terrain.GetBiome(x, y) == Biome.Water, 400);
            if (lake is { } l)
            {
                await FortShot(view, "life_lake_z2", l, 2);
                await Seconds(6.5);
                await FortShot(view, "life_lake_later_z2", l, 2);
            }

            GD.Print($"UI_SHOTS animals at the end {animals?.Census()}, fleeing {animals?.Fleeing}");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }
    }

    // Two orcs meet two guards of the player on open ground; the game runs until a fighter falls (or a minute of game time),
    // with shots of the fight.
    private async Task Fight(WorldView view, CoreSimulation sim, Vector2I spot)
    {
        GameWorld world = sim.World!;
        for (int k = 0; k < 2; k++)
        {
            _host.Send(new DevSpawnUnitCommand("orc_warrior", string.Empty, spot.X + 2, spot.Y + k));
            _host.Send(new DevSpawnUnitCommand("unit_guard", "player", spot.X - 1, spot.Y + k));
        }

        sim.Step();
        bool fought = false;
        Bodies? bodies = _root.Bodies;
        int before = bodies?.Started ?? 0;
        for (int tick = 0; tick < 600 && (bodies?.Started ?? 0) == before; tick++)
        {
            sim.Step();
            await Frames(1);
            if (!fought && FightingNear(world, sim, out Vector2I fighting))
            {
                fought = true;
                await Seconds(0.3);
                await LifeShot(view, "life_fight", fighting);
            }
        }

        if (bodies is { NewestSprite: { } body })
        {
            (int x, int y) = IsoProjection.TileAtPixel((int)body.Position.X, (int)body.Position.Y);
            await LifeShot(view, "life_fall", new Vector2I(x, y));
            await Seconds(0.6);
            await LifeShot(view, "life_body", new Vector2I(x, y));
        }

        GD.Print($"UI_SHOTS fight: fought {fought}, falls {(bodies?.Started ?? 0) - before}, last death cell {bodies?.NewestCell?.Id}");
    }

    // The sets and animations of the gallery: a row per set (three looks of a farmer, a guard, the hero, an orc, a townsperson).
    private static readonly (string Set, int Variant)[] _gallerySets =
    [
        ("resident_farmer", 0), ("resident_farmer", 1), ("resident_farmer", 2), ("resident_guard", 1), ("hero", 0), ("enemy_orc_warrior", 0), ("enemy_human_townsfolk", 2),
    ];

    private static readonly (string Anim, int Frame)[] _galleryAnims =
    [
        ("walk", 1), ("idle", 3), ("strike", 2), ("carry", 1), ("sit", 0), ("cheer", 1), ("panic", 1), ("bow", 1), ("death", 1), ("death", 3),
    ];

    // Still sprites of every animation of a few sets, facing se and ne, on open ground; then the animals, the caravan and the sails.
    private async Task Gallery(WorldView view, Vector2I corner)
    {
        if (!WorldArt.TryGetShared(out WorldArt art, out _) || !art.Table.TryGet("resident_farmer_idle_se", out AtlasCell probe)
            || CellAnimation.LoadAtlas(art.Table, probe.Atlas) is not { } atlas)
        {
            return;
        }

        (int cx, int cy) = IsoProjection.TileCenter(corner.X, corner.Y);
        var origin = new Vector2(cx, cy);
        var sprites = new List<Sprite2D>();
        void Put(string id, Vector2 at, int frame, Material? material)
        {
            if (!art.Table.TryGet(id, out AtlasCell cell))
            {
                return;
            }

            var sprite = new Sprite2D
            {
                Texture = new AtlasTexture { Atlas = atlas, Region = CellAnimation.FrameRegion(cell, Math.Min(frame, cell.Frames - 1)) },
                Centered = false,
                Position = at,
                Offset = -new Vector2(cell.Origin.X, cell.Origin.Y),
                Material = material,
            };
            view.ObjectsRoot.AddChild(sprite);
            sprites.Add(sprite);
        }

        for (int row = 0; row < _gallerySets.Length; row++)
        {
            (string set, int variant) = _gallerySets[row];
            Material? look = CreatureLook.MaterialOf(variant);
            for (int col = 0; col < _galleryAnims.Length; col++)
            {
                (string anim, int frame) = _galleryAnims[col];
                foreach ((string dir, int side) in new[] { ("se", 0), ("ne", 1) })
                {
                    Put($"{set}_{anim}_{dir}", origin + new Vector2((col * 44) + (side * 20), row * 30), frame, look);
                }
            }
        }

        string[] animals = ["animal_hen_v0", "animal_hen_v1", "animal_crow", "animal_crow_fly", "animal_deer", "animal_deer_run", "animal_splash", "creature_shadow"];
        for (int i = 0; i < animals.Length; i++)
        {
            Put(animals[i], origin + new Vector2(i * 32, (_gallerySets.Length * 30) + 10), 1, null);
        }

        // Loads in the arms of walking carriers: a log on the shoulder, a stone block at the chest (the layer's own offsets).
        if (art.Table.TryGet("carry_wood", out AtlasCell log) && CellAnimation.LoadAtlas(art.Table, log.Atlas) is { } objects)
        {
            foreach ((string load, Vector2 at, int k) in new[] { ("carry_wood", ResidentLayer.ShoulderLoad, 0), ("carry_stone_block", new Vector2(0, -ResidentLayer.HandsRise), 1) })
            {
                Vector2 feet = origin + new Vector2(-60 - (k * 30), 40);
                Put("resident_unemployed_carry_se", feet, 1, null);
                if (art.Table.TryGet(load, out AtlasCell icon))
                {
                    var sprite = new Sprite2D
                    {
                        Texture = new AtlasTexture { Atlas = objects, Region = new Rect2(icon.Region.Position, icon.Region.Size) },
                        Centered = false,
                        Position = feet + new Vector2(0, 0.5f),
                        Offset = at - new Vector2(icon.Origin.X, icon.Origin.Y),
                    };
                    view.ObjectsRoot.AddChild(sprite);
                    sprites.Add(sprite);
                }
            }
        }

        Put("caravan_walk", origin + new Vector2(300, (_gallerySets.Length * 30) + 20), 1, null);
        Put("mill_sails_l2", origin + new Vector2(400, (_gallerySets.Length * 30) + 10), 1, null);
        view.Camera.SetZoomIndex(3);
        view.Camera.Zoom = new Vector2(4f, 4f);
        view.Camera.CenterOnWorld(origin + new Vector2((_galleryAnims.Length * 22) - 40, _gallerySets.Length * 16));
        await Frames(4);
        await Shot("life_gallery");
        foreach (Sprite2D sprite in sprites)
        {
            sprite.QueueFree();
        }
    }

    // A tile where an enemy fighter strikes someone now.
    private static bool FightingNear(GameWorld world, CoreSimulation sim, out Vector2I spot)
    {
        spot = default;
        ReadOnlySpan<EntityId> ids = world.Combatants.Entities;
        Span<Combatant> fighters = world.Combatants.Values;
        for (int i = 0; i < ids.Length; i++)
        {
            if (fighters[i].Target != EntityId.None && !world.Residents.Has(ids[i]) && sim.Positions.TryGet(ids[i], out Position p))
            {
                spot = new Vector2I(p.TileX, p.TileY);
                return true;
            }
        }

        return false;
    }

    // A house site beside the town, put straight into the world like the town's pieces (the dev shortcut of the forts
    // scene), but left a construction: nobody builds it, its dust shows.
    private static Vector2I? PlaceSite(CoreSimulation sim, Rect2I area)
    {
        GameWorld world = sim.World!;
        foreach (Vector2I offset in new[] { new Vector2I(-4, 2), new Vector2I(-4, 6), new Vector2I(area.Size.X + 2, 2), new Vector2I(2, area.Size.Y + 2), new Vector2I(-4, 10) })
        {
            Vector2I at = area.Position + offset;
            if (!IsFlat(world, new Rect2I(at.X, at.Y, 2, 2)) || PutFinished(sim, "house", at.X, at.Y, 0, 1) is not { } id || id == EntityId.None)
            {
                continue;
            }

            // Two thirds built: the scaffolding stage of the frames.
            ref Building site = ref world.Buildings.Get(id);
            site = site with { State = BuildingState.Constructing };
            for (int left = 1; left < 100000 && Construction.ProgressPermille(sim.Content, site) > 650; left++)
            {
                site = site with { TicksLeft = left };
            }

            return at;
        }

        return null;
    }

    private static Vector2I TileOf(GameWorld world, Dictionary<Piece, EntityId> ids, string building)
    {
        foreach ((Piece piece, EntityId id) in ids)
        {
            if (piece.Id == building && world.Buildings.TryGet(id, out Building b))
            {
                return new Vector2I(b.X, b.Y);
            }
        }

        return world.Map.Start.X >= 0 ? new Vector2I(world.Map.Start.X, world.Map.Start.Y) : Vector2I.Zero;
    }

    // What the residents in sight play (the review log).
    private void PrintPoses(CoreSimulation sim)
    {
        if (_root.ResidentLayer is not { } layer)
        {
            return;
        }

        var poses = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (EntityId id in sim.World!.Residents.Entities)
        {
            if (layer.CellOf(id)?.Id is { } cell)
            {
                string[] parts = cell.Split('_');
                string pose = parts.Length >= 2 ? parts[^2] : cell;
                poses[pose] = poses.GetValueOrDefault(pose) + 1;
            }
        }

        GD.Print("UI_SHOTS poses " + string.Join(", ", poses.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key} {p.Value}"))));
    }

    private Task LifeShot(WorldView view, string name, Vector2I tile) => FortShot(view, name + "_z4", tile, 3, LifeZoom);

    // Lets the view run for `seconds` of wall time with the simulation paused (the animations go on).
    private async Task Seconds(double seconds)
    {
        ulong start = Time.GetTicksUsec();
        while ((Time.GetTicksUsec() - start) / 1e6 < seconds)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    // Steps the simulation `ticks` times, a frame each, so the layers glide and animate as in play.
    private async Task RunTicks(CoreSimulation sim, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            sim.Step();
            await Frames(1);
        }
    }
}
