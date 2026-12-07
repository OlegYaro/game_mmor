using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Gameplay;
using Game.World;
using Godot;

namespace Game.Smoke;

/// <summary>
/// Building part of the smoke test: build mode (preview colours, rotation anchor, flags, command), the building sprites under the
/// y-sorted objects root (frame follows the construction stage), the campfire flame, the chimney smoke of a level 2 house and the
/// selection frame. Pixels are not checked (headless).
/// Returns null when everything passed, otherwise the reason.
/// </summary>
public static class BuildingRenderSmoke
{
    private const int SearchRadius = 16;
    private const int MaxSteps = 300;

    /// <summary>Runs the checks on a revealed new game shown by <paramref name="view"/>; the nodes it adds are freed again.</summary>
    public static string? Check(WorldView view, Simulation sim)
    {
        var layer = new BuildingLayer();
        var overlay = new FootprintOverlay();
        var mode = new BuildMode();
        view.AddChild(layer);
        view.AddChild(overlay);
        view.AddChild(mode);
        try
        {
            var selection = new BuildingSelection();
            var input = new GameInputState();
            layer.Attach(view);
            overlay.Attach(view, selection);
            mode.Attach(view, input, selection, overlay, command => sim.Enqueue(command));
            return Run(view, sim, layer, overlay, mode, selection, input) ?? CheckContinuousBuilding(sim, layer, overlay, mode, input) ?? CheckFortificationFrames(sim)
                ?? CheckTowerDrawing(sim, layer) ?? CheckTurnedBuilding(sim, layer) ?? CheckForestSite(sim, layer, overlay, mode)
                ?? CheckRoadsAndSquare(sim, layer, overlay, mode) ?? CheckRingAndGoodLand(sim, overlay, mode);
        }
        finally
        {
            mode.Cancel();
            view.RemoveChild(layer);
            view.RemoveChild(overlay);
            view.RemoveChild(mode);
            layer.Free();
            overlay.Free();
            mode.Free();
        }
    }

    private static string? Run(WorldView view, Simulation sim, BuildingLayer layer, FootprintOverlay overlay, BuildMode mode, BuildingSelection selection, GameInputState input)
    {
        GameWorld world = sim.World!;
        GiveWood(sim, 50);
        if (!FindSpot(sim, "campfire", EntityId.None, world.Map.Start.X, world.Map.Start.Y, out int cx, out int cy))
        {
            return "buildings: no free spot for a campfire near the start";
        }

        // Build mode flags, preview colours and the rotation anchor.
        if (mode.Begin("no_such_building") || mode.IsActive || input.BuildModeActive)
        {
            return "buildings: build mode started for an unknown building";
        }

        if (!mode.Begin("campfire") || !input.BuildModeActive || !mode.IsActive)
        {
            return "buildings: build mode did not set BuildModeActive";
        }

        if (!mode.Preview(cx, cy) || !overlay.PreviewIsOk)
        {
            return $"buildings: campfire preview at {cx},{cy} is not green ({mode.Placement.Reason})";
        }

        if (mode.Preview(-1, -1) || mode.Placement.Reason != BuildResult.OutOfMap || overlay.PreviewIsOk || !overlay.HasPreview)
        {
            return $"buildings: preview outside the map is not red OutOfMap ({mode.Placement.Reason})";
        }

        mode.Cancel();
        if (input.BuildModeActive || mode.IsActive || overlay.HasPreview)
        {
            return "buildings: leaving build mode kept the flag or the preview";
        }

        if (!mode.Begin("storage"))
        {
            return "buildings: storage build mode did not start";
        }

        mode.Preview(cx, cy);

        if (overlay.PreviewRect != (cx, cy, 3, 2))
        {
            return $"buildings: storage preview {overlay.PreviewRect}, want ({cx}, {cy}, 3, 2)";
        }

        // The preview carries the building's picture, mirrored with a quarter turn (ADR 0010, «Поворот зданий: картинка»).
        if (overlay.Ghosts.Count != 1 || overlay.Ghosts[0].X != cx || overlay.Ghosts[0].Y != cy || overlay.GhostFlipped)
        {
            return $"buildings: the storage preview shows {overlay.Ghosts.Count} pictures (flipped {overlay.GhostFlipped}), want one unturned at {cx},{cy}";
        }

        mode.RotateStep();
        if (mode.Rotation != 1 || overlay.PreviewRect != (cx, cy, 2, 3))
        {
            return $"buildings: rotated storage preview {overlay.PreviewRect} rotation {mode.Rotation}, want ({cx}, {cy}, 2, 3) rotation 1";
        }

        if (overlay.Ghosts.Count != 1 || !overlay.GhostFlipped || overlay.GhostRotation != 1)
        {
            return $"buildings: the rotated storage preview shows {overlay.Ghosts.Count} pictures (flipped {overlay.GhostFlipped}), want one mirrored";
        }

        mode.Cancel();

        // Placing through the mode sends the command and leaves the mode.
        if (!mode.Begin("campfire") || !mode.Preview(cx, cy) || !mode.Confirm() || input.BuildModeActive)
        {
            return "buildings: confirming the campfire did not send it and leave the mode";
        }

        sim.Step();
        layer.Refresh();
        if (world.Buildings.Count != 1 || layer.SpriteCount != 1)
        {
            return $"buildings: {world.Buildings.Count} buildings and {layer.SpriteCount} sprites after the placement";
        }

        EntityId campfire = world.Buildings.Entities[0];
        string? sprites = CheckStages(view, sim, layer, campfire);
        if (sprites is not null)
        {
            return sprites;
        }

        // Selection frame and a red preview over the standing building.
        selection.Select(campfire);
        overlay._Process(0);
        if (overlay.SelectionRect != (cx, cy, 1, 1))
        {
            return $"buildings: selection frame {overlay.SelectionRect}, want ({cx}, {cy}, 1, 1)";
        }

        if (!mode.Begin("house") || mode.Preview(cx, cy) || mode.Placement.Reason == BuildResult.Ok || overlay.PreviewIsOk)
        {
            return $"buildings: a house over the campfire is not red ({mode.Placement.Reason})";
        }

        if (overlay.Ghosts.Count != 1 || overlay.Ghosts[0].State != LineState.Refused)
        {
            return "buildings: a red house preview does not keep its (red) picture";
        }

        mode.Cancel();
        selection.Clear();
        overlay._Process(0);
        if (overlay.SelectionRect is not null)
        {
            return "buildings: the selection frame stayed after clearing";
        }

        return CheckMove(sim, layer, mode, input, campfire, cx, cy);
    }

    // The sprite sits under the y-sorted root and its frame follows the construction stage s0..s3.
    private static string? CheckStages(WorldView view, Simulation sim, BuildingLayer layer, EntityId campfire)
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < MaxSteps; i++)
        {
            layer.Refresh();
            Building building = sim.World!.Buildings.Get(campfire);
            (int level, int stage) = BuildingLayer.FrameOf(sim.Content, building);
            string want = $"campfire_l{level}_s{stage}";
            string? have = layer.FrameIdOf(campfire);
            if (have != want)
            {
                return $"buildings: frame {have} at progress {Construction.ProgressPermille(sim.Content, building)}, want {want}";
            }

            Sprite2D? sprite = layer.SpriteOf(campfire);
            if (sprite is null || sprite.GetParent() != view.ObjectsRoot || !sprite.RegionEnabled || sprite.RegionRect.Size.X <= 0)
            {
                return "buildings: the sprite is not a region sprite under the objects root";
            }

            seen.Add(have);
            if (building.State == BuildingState.Active)
            {
                break;
            }

            if (layer.FireOf(campfire) is not null)
            {
                return $"buildings: the campfire burns while it is built ({have})";
            }

            sim.Step();
        }

        string[] all = ["campfire_l1_s0", "campfire_l1_s1", "campfire_l1_s2", "campfire_l1_s3"];
        if (!all.All(seen.Contains) || sim.World!.Buildings.Get(campfire).State != BuildingState.Active)
        {
            return $"buildings: construction showed frames [{string.Join(", ", seen)}], want all four stages and an active building";
        }

        // Q14 (A1-36): the finished campfire popped: a dust ring with the words over it under the objects root.
        if (layer.PopCount < 1 || layer.LastPopText.Length == 0 || !view.ObjectsRoot.GetChildren().OfType<BuildPopFx>().Any(p => p.Text == layer.LastPopText))
        {
            return $"buildings: the finished campfire did not pop (pops {layer.PopCount}, words '{layer.LastPopText}')";
        }

        return CheckFire(view, layer, campfire);
    }

    // An active campfire gets the flame loop over it, its frames running on with time.
    private static string? CheckFire(WorldView view, BuildingLayer layer, EntityId campfire)
    {
        layer.Refresh(0);
        Sprite2D? fire = layer.FireOf(campfire);
        CellPlayer? player = layer.FirePlayerOf(campfire);
        if (fire is null || player?.Cell is not { } cell || cell.Id != BuildingLayer.FireArtId || !fire.Visible || fire.GetParent() != view.ObjectsRoot
            || fire.Texture is not AtlasTexture texture || texture.Region != CellAnimation.FrameRegion(cell, player.Frame))
        {
            return "buildings: the active campfire has no flame sprite under the objects root";
        }

        if (fire.Position.Y <= layer.SpriteOf(campfire)!.Position.Y)
        {
            return "buildings: the flame is not sorted in front of the campfire";
        }

        layer.Refresh((cell.FrameMs / 1000.0) + 0.001);
        return player.Frame == 1 && texture.Region == CellAnimation.FrameRegion(cell, 1) ? null : $"buildings: the flame did not advance (frame {player.Frame})";
    }

    // A move keeps the old sprite finished and marks the target with a ghost until it ends.
    private static string? CheckMove(Simulation sim, BuildingLayer layer, BuildMode mode, GameInputState input, EntityId campfire, int cx, int cy)
    {
        if (!mode.BeginMove(campfire) || !input.BuildModeActive || mode.MovingBuilding != campfire)
        {
            return "buildings: move mode did not start";
        }

        if (!FindSpot(sim, "campfire", campfire, cx + 4, cy + 4, out int tx, out int ty) || (tx == cx && ty == cy))
        {
            return "buildings: no free spot to move the campfire to";
        }

        if (!mode.Preview(tx, ty) || !mode.Confirm() || input.BuildModeActive)
        {
            return $"buildings: moving to {tx},{ty} was not accepted ({mode.Placement.Reason})";
        }

        sim.Step();
        layer.Refresh();
        if (layer.GhostOf(campfire) is null || layer.FrameIdOf(campfire) != "campfire_l1_s3")
        {
            return $"buildings: during a move want a ghost and the finished frame, got {layer.FrameIdOf(campfire)}";
        }

        for (int i = 0; i < MaxSteps && sim.World!.Buildings.Get(campfire).State != BuildingState.Active; i++)
        {
            sim.Step();
        }

        layer.Refresh();
        Building moved = sim.World!.Buildings.Get(campfire);
        if (layer.GhostOf(campfire) is not null || moved.X != tx || moved.Y != ty)
        {
            return $"buildings: after the move the ghost stayed or the place is {moved.X},{moved.Y}, want {tx},{ty}";
        }

        GD.Print($"Smoke buildings: campfire {cx},{cy} built through s0-s3, moved to {tx},{ty}; build mode, preview and selection ok");
        return CheckChimneySmoke(sim, layer, tx, ty);
    }

    // A house smokes only while active at level 2+: not while built, not at level 1, not while upgrading; the puff's origin stands
    // on the chimney anchor of the finished frame and sorts in front of the house; demolition removes it.
    private static string? CheckChimneySmoke(Simulation sim, BuildingLayer layer, int cx, int cy)
    {
        GameWorld world = sim.World!;
        GiveItem(sim, "wood", 60);
        GiveItem(sim, "stone", 20);
        if (!FindSpot(sim, "house", EntityId.None, cx + 2, cy, out int hx, out int hy))
        {
            return "chimney smoke: no free spot for a house next to the campfire";
        }

        sim.Enqueue(new PlaceBuildingCommand("house", hx, hy));
        sim.Step();
        EntityId house = EntityId.None;
        for (int i = 0; i < world.Buildings.Count; i++)
        {
            if (world.Buildings.Values[i].X == hx && world.Buildings.Values[i].Y == hy)
            {
                house = world.Buildings.Entities[i];
            }
        }

        if (house == EntityId.None)
        {
            return $"chimney smoke: the house at {hx},{hy} was not placed";
        }

        layer.Refresh();
        if (layer.SmokeOf(house) is not null)
        {
            return "chimney smoke: a house under construction smokes";
        }

        string? active = WaitActive(sim, house);
        layer.Refresh();
        if (active is not null || layer.SmokeOf(house) is not null)
        {
            return active ?? "chimney smoke: a level 1 house smokes";
        }

        string? yards = CheckYard(sim, layer, hx, hy);
        if (yards is not null)
        {
            return yards;
        }

        string? looks = CheckEraLook(layer, house);
        if (looks is not null)
        {
            return looks;
        }

        sim.Enqueue(new UpgradeBuildingCommand(house));
        sim.Step();
        layer.Refresh();
        if (world.Buildings.Get(house).State != BuildingState.Upgrading || layer.SmokeOf(house) is not null)
        {
            return $"chimney smoke: the house is {world.Buildings.Get(house).State} after the upgrade order, smoke {layer.SmokeOf(house) is not null} (want upgrading, none)";
        }

        active = WaitActive(sim, house);
        layer.Refresh(0);
        Sprite2D? smoke = layer.SmokeOf(house);
        CellPlayer? player = layer.SmokePlayerOf(house);
        Sprite2D body = layer.SpriteOf(house)!;
        if (active is not null || world.Buildings.Get(house).Level != 2 || smoke is null || player?.Cell is not { } cell || cell.Id != BuildingLayer.SmokeArtId
            || !smoke.Visible || smoke.GetParent() != body.GetParent())
        {
            return active ?? $"chimney smoke: the active level 2 house ({layer.FrameIdOf(house)}) has no '{BuildingLayer.SmokeArtId}' sprite next to it";
        }

        if (!WorldArt.TryGetShared(out WorldArt art, out _)
            || !art.Table.TryGet(layer.FrameIdOf(house)!, out AtlasCell frame) || frame.AnchorOf(BuildingLayer.ChimneyAnchor) is not { } anchor)
        {
            return $"chimney smoke: the frame '{layer.FrameIdOf(house)}' has no '{BuildingLayer.ChimneyAnchor}' anchor";
        }

        int anchorX = body.FlipH ? frame.Region.Size.X - 1 - (2 * frame.Origin.X) - anchor.X : anchor.X;
        Vector2 want = layer.BottomOf(house)!.Value + new Vector2(anchorX, anchor.Y);
        Vector2 origin = smoke.Position + smoke.Offset + new Vector2(cell.Origin.X, cell.Origin.Y);
        if (origin.DistanceTo(want) > 0.01f)
        {
            return $"chimney smoke: the puff starts at {origin}, the chimney anchor of '{frame.Id}' is at {want}";
        }

        if (smoke.Position.Y <= body.Position.Y)
        {
            return "chimney smoke: the smoke is not sorted in front of the house";
        }

        layer.Refresh((cell.FrameMs / 1000.0) + 0.001);
        if (player.Frame != 1)
        {
            return $"chimney smoke: the smoke did not advance (frame {player.Frame})";
        }

        sim.Enqueue(new DemolishBuildingCommand(house));
        sim.Step();
        layer.Refresh();
        if (world.Buildings.Has(house) || layer.SmokeOf(house) is not null || (GodotObject.IsInstanceValid(smoke) && !smoke.IsQueuedForDeletion()))
        {
            return "chimney smoke: the smoke stayed after the house was demolished";
        }

        GD.Print($"Smoke buildings: house {hx},{hy} smokes at level 2 from the '{frame.Id}' chimney anchor {anchor}, not while built, at level 1 or upgrading; demolition removes it");
        return null;
    }

    // Step 3a (VIS-10, VIS-11): a finished house shows the plain frame in the village look and the frame of its era in the others, each with
    // its shader material (the marks of the frame recoloured); the look changes at once on a quick setting of the effects and with a wave
    // otherwise (here: houses at the centre go first, nothing is left waiting after the wave's time).
    private static string? CheckEraLook(BuildingLayer layer, EntityId house)
    {
        var table = new[] { (BuildingLook.Village, "house_l1_s3"), (BuildingLook.Town, "house_l1_s3_town"), (BuildingLook.Fortress, "house_l1_s3_fortress") };
        try
        {
            foreach ((BuildingLook look, string frame) in table)
            {
                layer.LookOverride = look;
                layer.Refresh(0);
                layer.Refresh(BuildingLooks.WaveSeconds + 1);
                if (layer.FrameIdOf(house) != frame || layer.LookOf(house) != look || layer.WavePending != 0
                    || layer.SpriteOf(house)?.Material is not ShaderMaterial { Shader: not null })
                {
                    return $"era look: with {look} the house shows '{layer.FrameIdOf(house)}' as {layer.LookOf(house)}, {layer.WavePending} waiting, material {layer.SpriteOf(house)?.Material}; want '{frame}'";
                }
            }

            GD.Print("Smoke era look: the house takes its village, town and fortress frame with a recolouring material, and the wave leaves nothing waiting");
            return null;
        }
        finally
        {
            layer.LookOverride = null;
            layer.Refresh(0);
            layer.Refresh(BuildingLooks.WaveSeconds + 1);
        }
    }

    // Q17 (VIS-12): a finished house of the player gets yard items on free tiles along its sides (a look only: they sit on no building
    // tile, no more than YardRules.MaxPerHouse, as sprites under the objects root); the same tiles again after a new plan.
    private static string? CheckYard(Simulation sim, BuildingLayer buildings, int hx, int hy)
    {
        if (buildings.GetParent() is not WorldView view)
        {
            return "yards: the building layer is not under the world view";
        }

        var yards = new YardLayer();
        view.AddChild(yards);
        try
        {
            yards.Attach(view);
            yards.Refresh();
            var first = yards.Items.ToList();
            if (first.Count == 0 || first.Count > YardRules.MaxPerHouse * sim.World!.Buildings.Count || yards.ItemCount != first.Count)
            {
                return $"yards: {first.Count} items and {yards.ItemCount} sprites beside the house at {hx},{hy} (want 1..{YardRules.MaxPerHouse} per house, one sprite each)";
            }

            if (first.Any(i => i.X >= hx && i.X < hx + 2 && i.Y >= hy && i.Y < hy + 2))
            {
                return "yards: an item stands on the house";
            }

            for (int i = 0; i < YardLayer.PlanTicks; i++)
            {
                sim.Step();
            }

            yards.Refresh();
            if (!yards.Items.SequenceEqual(first))
            {
                return "yards: the same house drew other items after a new plan";
            }

            GD.Print($"Smoke yards: {first.Count} items beside the house at {hx},{hy}, the same after a new plan");
            return null;
        }
        finally
        {
            view.RemoveChild(yards);
            yards.Free();
        }
    }

    // ADR 0010 «Стены: автосоединение и непрерывная стройка»: a placement keeps the mode (only the center and a move end it; Esc,
    // the right button and B leave), a dragged line is planned piece by piece against the stock (the pieces beyond it are not
    // sent), and a wall's frame follows its neighbours.
    private static string? CheckContinuousBuilding(Simulation sim, BuildingLayer layer, FootprintOverlay overlay, BuildMode mode, GameInputState input)
    {
        GameWorld world = sim.World!;
        ClearItem(sim, "wood");
        GiveItem(sim, "wood", 50); // two houses (20 wood each) and a little over
        Building start = world.Buildings.Values[0];
        if (!FindSpot(sim, "house", EntityId.None, start.X, start.Y, out int hx, out int hy))
        {
            return "continuous build: no free spot for a house";
        }

        int before = world.Buildings.Count;
        if (!mode.Begin("house") || !mode.Preview(hx, hy) || !mode.Confirm() || !mode.IsActive || !input.BuildModeActive)
        {
            return $"continuous build: the mode ended after the first house ({mode.Placement.Reason})";
        }

        sim.Step();
        if (!FindSpot(sim, "house", EntityId.None, hx, hy, out int nx, out int ny) || (nx == hx && ny == hy))
        {
            return "continuous build: no free spot for the second house";
        }

        if (!mode.Preview(nx, ny) || !mode.Confirm() || !mode.IsActive)
        {
            return $"continuous build: the second house in a row was not placed ({mode.Placement.Reason}) or the mode ended";
        }

        sim.Step();
        mode.Cancel();
        if (mode.IsActive || input.BuildModeActive || world.Buildings.Count != before + 2)
        {
            return $"continuous build: want two houses ({before + 2} buildings) and the mode left, got {world.Buildings.Count} buildings, active {mode.IsActive}";
        }

        // The pure line helpers: an L for single tiles, straight steps of one footprint for bigger ones.
        if (BuildMode.LinePieces(0, 0, 3, 0, 1, 1).Count != 4 || BuildMode.LinePieces(0, 0, 2, 2, 1, 1).Count != 5
            || !BuildMode.LinePieces(5, 5, 12, 5, 2, 1).SequenceEqual([(5, 5), (7, 5), (9, 5), (11, 5)])
            || !BuildMode.LinePieces(5, 5, 5, 0, 2, 2).SequenceEqual([(5, 5), (5, 3), (5, 1)]))
        {
            return "continuous build: LinePieces gives the wrong pieces";
        }

        // Budget: 50 wood less the two houses is 10, so no house is affordable; with 50 more wood the line passes three of them.
        ClearItem(sim, "wood");
        GiveItem(sim, "wood", 70);
        BuildingDef house = sim.Content.Get<BuildingDef>(sim.Content.TryGetId("house", out DefId houseId) ? houseId : default);
        if (BuildMode.AffordableCount(sim, house) != 3)
        {
            return $"continuous build: 70 wood buys {BuildMode.AffordableCount(sim, house)} houses, want 3";
        }

        List<LineTile> line = [];
        if (!FindFreeRow(sim, house, hx, hy, out int rx, out int ry))
        {
            return "continuous build: no free row of five houses";
        }

        BuildMode.BuildLine(sim, house, rx, ry, rx + 8, ry, 0, line);
        string states = string.Join(",", line.Select(t => t.State));
        if (line.Count != 5 || !line.Take(3).All(t => t.State == LineState.Ok) || !line.Skip(3).All(t => t.State == LineState.OverBudget))
        {
            return $"continuous build: five houses with stock for three planned as {states}";
        }

        // The line goes to the overlay with its amber pieces; sending it places only the paid ones.
        if (!mode.Begin("house"))
        {
            return "continuous build: the house mode did not start again";
        }

        before = world.Buildings.Count;
        mode.Preview(rx, ry);
        overlay.ShowLine(line, 2, 2);
        overlay.SetGhosts(line, "house", 0);
        if (overlay.Line.Count != 5 || overlay.Line.Count(t => t.State == LineState.OverBudget) != 2)
        {
            return "continuous build: the overlay does not show the two amber pieces";
        }

        overlay.HideLine();
        overlay.ClearGhosts();
        mode.Cancel();
        return null;
    }

    // A wall's frame follows the neighbour mask (the frame id, the fall back to the plain frame) and the stairs' frame the wall they
    // lean on.
    private static string? CheckFortificationFrames(Simulation sim)
    {
        if (!WorldArt.TryGetShared(out WorldArt art, out string error))
        {
            return "wall frames: " + error;
        }

        BuildingDef wall = sim.Content.Get<BuildingDef>(sim.Content.TryGetId("wall", out DefId wallId) ? wallId : default);
        BuildingDef stairs = sim.Content.Get<BuildingDef>(sim.Content.TryGetId("wall_stairs", out DefId stairsId) ? stairsId : default);
        foreach ((int level, int stage, int mask, string want) in new[] { (1, 3, 5, "wall_l1_s3_m5"), (2, 3, 15, "wall_l2_s3_m15"), (1, 2, 1, "wall_l1_s2_m1"), (1, 3, 0, "wall_l1_s3"), (1, 1, 5, "wall_l1_s1") })
        {
            if (!BuildingLayer.TryGetFrame(art.Table, wall, level, stage, mask, out AtlasCell cell) || cell.Id != want)
            {
                return $"wall frames: level {level} stage {stage} mask {mask} gives '{(BuildingLayer.TryGetFrame(art.Table, wall, level, stage, mask, out AtlasCell got) ? got.Id : "nothing")}', want '{want}'";
            }
        }

        foreach ((int side, string want) in new[] { (2, "wall_stairs_l1_s3_d2"), (0, "wall_stairs_l1_s3_d0"), (-1, "wall_stairs_l1_s3") })
        {
            if (!BuildingLayer.TryGetFrame(art.Table, stairs, 1, 3, side, out AtlasCell cell) || cell.Id != want)
            {
                return $"wall frames: stairs side {side} gives '{cell?.Id}', want '{want}'";
            }
        }

        GD.Print("Smoke buildings: a placement keeps the build mode, a line is planned against the stock, wall frames follow their neighbours");
        return null;
    }

    // ADR 0010, «Стены, ворота, башня»: a finished tower with a wall beside its back row and a gate, put straight into the world
    // for the check and taken out again. The wall sorts in front of the tower, the tower has its front parapet sprite, a
    // creature on the tower's back tile stands on the deck between the two, the gate's sprite stands on its footprint's
    // bottom corner, and the sort lift of large footprints is as documented.
    private static string? CheckTowerDrawing(Simulation sim, BuildingLayer layer)
    {
        if (BuildingLayer.SortLift(1, 1) != 0f || BuildingLayer.SortLift(2, 2) != 7.5f || BuildingLayer.SortLift(2, 1) != 7.5f || BuildingLayer.SortLift(3, 2) != 15.5f)
        {
            return "towers: the sort lift of footprints is not 0 / 7.5 / 7.5 / 15.5 for 1x1, 2x2, 2x1, 3x2";
        }

        GameWorld world = sim.World!;
        if (!TryFreeArea(sim, 5, 3, out int x, out int y))
        {
            return "towers: no free 5x3 area";
        }

        var made = new List<EntityId>();
        try
        {
            EntityId tower = PutFinished(sim, "tower", x, y, 0, made);
            EntityId wall = PutFinished(sim, "wall", x + 2, y, 0, made);
            EntityId gate = PutFinished(sim, "gate", x + 3, y, 1, made);
            if (tower == EntityId.None || wall == EntityId.None || gate == EntityId.None)
            {
                return "towers: cannot put a tower, a wall and a gate into the world";
            }

            layer.Refresh();
            Sprite2D? body = layer.SpriteOf(tower);
            Sprite2D? beside = layer.SpriteOf(wall);
            Sprite2D? front = layer.FrontOf(tower);
            if (body is null || beside is null || layer.FrameIdOf(tower) != "tower_l1_s3")
            {
                return $"towers: the tower or the wall has no sprite (tower frame '{layer.FrameIdOf(tower)}')";
            }

            if (beside.Position.Y <= body.Position.Y)
            {
                return $"towers: the wall beside the tower's back row sorts at {beside.Position.Y}, behind the tower at {body.Position.Y}";
            }

            if (front is null || !front.Visible || front.Position.Y <= body.Position.Y)
            {
                return "towers: the finished tower has no front parapet sprite sorted in front of it";
            }

            float deck = EntityMotion.SiegeRaise(world, x, y);
            float wallTop = EntityMotion.SiegeRaise(world, x + 2, y);
            if (deck != 32f || wallTop != 16f)
            {
                return $"towers: a creature is lifted {deck} px on the tower and {wallTop} px on the wall, want the deck 32 and the wall top 16";
            }

            int u = Core.Entities.Position.UnitsPerTile;
            float root = EntityMotion.GroundPoint(new Core.Entities.Position((x * u) + (u / 2), (y * u) + (u / 2))).Y + EntityMotion.SortBias(deck);
            if (root <= body.Position.Y || root >= front.Position.Y)
            {
                return $"towers: a creature on the tower's back tile sorts at {root}, not between the tower ({body.Position.Y}) and its parapet ({front.Position.Y})";
            }

            Vector2? bottom = layer.BottomOf(gate);
            Vector2 want = BuildingGeometry.BottomPixel(WorldArt.TryGetShared(out WorldArt art, out _) ? art : null!, world, x + 3, y, 1, 2);
            if (bottom != want || layer.SpriteOf(gate) is not { FlipH: true } gateSprite || gateSprite.Position.Y != want.Y - BuildingLayer.SortLift(1, 2))
            {
                return $"towers: the turned gate stands on {bottom}, want its footprint's bottom corner {want}, mirrored and sorted 7.5 px above it";
            }

            GD.Print("Smoke buildings: a wall beside a tower sorts in front of it, the tower's parapet is drawn over the soldiers on its deck");
            return null;
        }
        finally
        {
            foreach (EntityId id in made)
            {
                if (world.Buildings.TryGet(id, out Building b))
                {
                    (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
                    for (int ty = b.Y; ty < b.Y + h; ty++)
                    {
                        for (int tx = b.X; tx < b.X + w; tx++)
                        {
                            world.Tiles.Release(tx, ty, id);
                        }
                    }
                }

                sim.Entities.Destroy(id);
            }

            layer.Refresh();
        }
    }

    // ADR 0010, «Поворот зданий: картинка»: a storage turned a quarter (2x3) put straight into the world, finished and then under
    // construction. Its sprite is mirrored, stands on the bottom corner of the turned footprint (the mirrored origin pixel on it)
    // and its frame spans that footprint; the build preview's picture rectangle puts the origin on the same pixel.
    private static string? CheckTurnedBuilding(Simulation sim, BuildingLayer layer)
    {
        GameWorld world = sim.World!;
        if (!TryFreeArea(sim, 2, 3, out int x, out int y) || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return "turned building: no free 2x3 area or no art";
        }

        var made = new List<EntityId>();
        try
        {
            EntityId storage = PutFinished(sim, "storage", x, y, 1, made);
            Vector2 bottom = BuildingGeometry.BottomPixel(art, world, x, y, 2, 3);

            // Step 2 wave 2.3г: 60 % of its capacity in units shows three heaps of its goods in the yard; under construction none.
            sim.Content.TryGetId("wood", out DefId wood);
            int capacity = Core.Economy.Storages.CapacityOf(sim.Content, world.Buildings.Get(storage));
            PutIntoStorage(sim, storage, wood, capacity * 6 / 10);
            foreach (string want in new[] { "storage_l1_s3", "storage_l1_s1" })
            {
                layer.Refresh();
                Sprite2D? sprite = layer.SpriteOf(storage);
                if (sprite is null || layer.FrameIdOf(storage) != want || !sprite.FlipH || layer.BottomOf(storage) != bottom || !art.Table.TryGet(want, out AtlasCell cell))
                {
                    return $"turned building: frame '{layer.FrameIdOf(storage)}' flipped {sprite?.FlipH} on {layer.BottomOf(storage)}, want '{want}' mirrored on {bottom}";
                }

                IReadOnlyList<string> heaps = layer.HeapsOf(storage);
                bool finished = want == "storage_l1_s3";
                if (finished ? heaps.Count != 3 || heaps.Any(h => h != "wood") : heaps.Count != 0)
                {
                    return $"storage heaps: the {(finished ? "finished storage at 60 %" : "storage under construction")} shows heaps [{string.Join(", ", heaps)}]";
                }

                // A flipped sprite draws region pixel px at width - 1 - px from its left edge.
                float left = sprite.Position.X + sprite.Offset.X;
                float top = sprite.Position.Y + sprite.Offset.Y;
                float width = sprite.RegionRect.Size.X;
                float origin = left + width - 1 - cell.Origin.X;
                if (origin < bottom.X - 1 || origin > bottom.X || left > bottom.X - (16 * 2) || left + width < bottom.X + (16 * 3))
                {
                    return $"turned building: '{want}' mirrored origin at x {origin}, frame {left}..{left + width}, want the origin on {bottom.X} and the 2x3 footprint {bottom.X - 32}..{bottom.X + 48} inside";
                }

                Rect2 ghost = FootprintOverlay.GhostTarget(cell, bottom, 1);
                if (ghost.Position != new Vector2(left, top) || ghost.Size.X != -width)
                {
                    return $"turned building: the preview picture rectangle {ghost} does not cover the sprite ({left}, {top}) mirrored";
                }

                // Then the same storage under construction (about a third done: stage 1).
                ref Building b = ref world.Buildings.Get(storage);
                Building constructing = b with { State = BuildingState.Constructing };
                int total = Construction.TotalTicks(sim.Content, constructing);
                b = constructing with { TicksLeft = total - (total * 350 / 1000) };
            }

            GD.Print("Smoke buildings: a quarter-turned storage is drawn mirrored on its 2x3 footprint, finished (three heaps at 60 %) and under construction");
            return null;
        }
        finally
        {
            foreach (EntityId id in made)
            {
                if (world.Buildings.TryGet(id, out Building b))
                {
                    for (int ty = b.Y; ty < b.Y + 3; ty++)
                    {
                        for (int tx = b.X; tx < b.X + 2; tx++)
                        {
                            world.Tiles.Release(tx, ty, id);
                        }
                    }
                }

                sim.Entities.Destroy(id);
            }

            layer.Refresh();
        }
    }

    // A finished building put straight into the world (this check only; taken out again by the caller).
    internal static EntityId PutFinished(Simulation sim, string id, int x, int y, int rotation, List<EntityId> made)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGet(id, out BuildingDef def) || !sim.Content.TryGetId(id, out DefId defId))
        {
            return EntityId.None;
        }

        EntityId entity = sim.Entities.Create();
        made.Add(entity);
        (int w, int h) = Construction.FootprintOf(def, rotation);
        for (int ty = y; ty < y + h; ty++)
        {
            for (int tx = x; tx < x + w; tx++)
            {
                world.Tiles.TryOccupy(tx, ty, entity);
            }
        }

        world.Buildings.Add(entity, new Building(defId, 1, BuildingState.Active, 0, x, y, rotation, Building.NoTarget, Building.NoTarget, Building.NoTarget, Building.PlayerSettlement));
        return entity;
    }

    /// <summary>
    /// Puts up to <paramref name="count"/> of <paramref name="item"/> straight into <paramref name="storage"/>, as Core keeps a stock
    /// (step 2 wave 2.3г: one pile per item, at most the storage's capacity in units); gives a storage put by a smoke its empty stock
    /// first. Returns how many went in.
    /// </summary>
    internal static int PutIntoStorage(Simulation sim, EntityId storage, DefId item, int count)
    {
        GameWorld world = sim.World!;
        if (!world.Inventories.Has(storage))
        {
            world.Inventories.Add(storage, Inventory.Create(0, 0));
        }

        int room = Core.Economy.Storages.CapacityOf(sim.Content, world.Buildings.Get(storage)) - Core.Economy.Storages.TotalStored(world, storage);
        int added = Math.Clamp(count, 0, Math.Max(0, room));
        ref Inventory stock = ref world.Inventories.Get(storage);
        stock = stock.AddPile(item, added);
        return added;
    }

    // A free, passable, level area near the hero.
    internal static bool TryFreeArea(Simulation sim, int width, int height, out int x, out int y)
    {
        GameWorld world = sim.World!;
        Core.Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        Position hero = sim.Positions.Get(world.HeroEntity);
        for (int r = 3; r < 60; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    (x, y) = (hero.TileX + dx, hero.TileY + dy);
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && IsFreeArea(world, grid, x, y, width, height))
                    {
                        return true;
                    }
                }
            }
        }

        x = y = 0;
        return false;
    }

    // Step 3a (A1-16, A1-03): a house on the forest is no red refusal but an amber site that waits for its clearing (the plate shows the
    // clock), its site stands at once (the construction frame s0) and waits in the queue; a house without wood is an amber blueprint;
    // the clearing tool marks the trees of an area. Everything placed here is taken back at the end.
    private static string? CheckForestSite(Simulation sim, BuildingLayer layer, FootprintOverlay overlay, BuildMode mode)
    {
        GameWorld world = sim.World!;
        if (Construction.CenterTile(sim) is not { } center)
        {
            return "forest site: no settlement center";
        }

        GiveWood(sim, 40);
        if (!FindForestSpot(sim, center.X, center.Y, out int fx, out int fy, out int trees))
        {
            return $"forest site: no house spot on the forest near {center.X},{center.Y}";
        }

        if (Construction.CheckPlacement(sim, "house", fx, fy, 0).Reason != BuildResult.ResourceInTheWay)
        {
            return $"forest site: the strict check at {fx},{fy} is {Construction.CheckPlacement(sim, "house", fx, fy, 0).Reason}, want resource_in_the_way";
        }

        if (!mode.Begin("house") || !mode.Preview(fx, fy) || !overlay.PreviewIsOk || overlay.AmberTiles != trees || mode.Placement.Clearing != trees
            || mode.Plate is not { Visible: true, Waits: true, Refused: false })
        {
            return $"forest site: the house preview at {fx},{fy} is not amber over {trees} trees (ok {overlay.PreviewIsOk}, amber {overlay.AmberTiles}, " +
                $"clearing {mode.Placement.Clearing}, plate waits {mode.Plate?.Waits})";
        }

        if (!mode.Confirm())
        {
            return "forest site: confirming the house on the forest sent nothing";
        }

        mode.Cancel();
        sim.Step();
        layer.Refresh();
        EntityId site = world.Tiles.GetOccupant(fx, fy);
        if (site == EntityId.None || !Blueprints.IsWaiting(world, site) || layer.FrameIdOf(site) != "house_l1_s0"
            || Blueprints.StatusOf(sim, site) is not { Clearing: > 0, WaitsForMaterials: false })
        {
            return $"forest site: no waiting house site at {fx},{fy} (frame {(site == EntityId.None ? "-" : layer.FrameIdOf(site))})";
        }

        // Without wood (the backpack and the storages emptied for the check, given back after it): an amber blueprint over the whole
        // footprint, the plate with the clock.
        sim.Content.TryGetId("wood", out DefId wood);
        int stocked = Construction.CountAvailable(sim, wood);
        ClearItem(sim, "wood");
        foreach (EntityId owner in world.Inventories.Entities.ToArray())
        {
            if (world.Buildings.Has(owner))
            {
                ref Inventory stock = ref world.Inventories.Get(owner);
                stock = stock.Remove(wood, int.MaxValue, out _);
            }
        }

        bool shortSpot = FindShortSpot(sim, center.X, center.Y, out int bx, out int by);
        bool amber = shortSpot && mode.Begin("house") && mode.Preview(bx, by) && mode.Placement.Waits && overlay.AmberTiles == 4 && mode.Plate is { Waits: true };
        PlacementResult blueprint = mode.Placement;
        mode.Cancel();
        GiveWood(sim, stocked);
        if (!amber)
        {
            return $"forest site: a house without wood at {bx},{by} is no amber blueprint ({blueprint}, amber {overlay.AmberTiles}, spot {shortSpot})";
        }

        // The clearing tool: an area around the site's trees, marked by a drag.
        (int ax, int ay) = (fx - 3, fy - 3);
        if (!mode.BeginClear() || !mode.IsClearing || !mode.PreviewClear(ax, ay, ax + 7, ay + 7) || mode.ClearMarkable <= 0 || !overlay.PreviewIsOk
            || mode.Plate is not { Visible: true, Refused: false })
        {
            return $"forest site: the clearing tool marks nothing around {fx},{fy} ({mode.ClearMarkable})";
        }

        int marked = mode.ClearMarkable;
        mode.BeginClearDrag(ax, ay);
        if (!mode.FinishClear(ax + 7, ay + 7, keep: false) || mode.IsActive)
        {
            return "forest site: releasing the clearing drag sent nothing or kept the tool";
        }

        sim.Step();
        if (world.ClearOrders.Count != marked)
        {
            return $"forest site: {world.ClearOrders.Count} tiles marked, the tool promised {marked}";
        }

        // Taken back: the marks and the site (its cancel is free).
        sim.Enqueue(new ClearAreaCommand(ax, ay, 8, 8, Cancel: true));
        sim.Enqueue(new CancelBuildingCommand(site));
        sim.Step();
        if (world.ClearOrders.Count != 0 || world.Buildings.Has(site))
        {
            return "forest site: the marks or the site stayed after taking them back";
        }

        GD.Print($"Smoke buildings: a house on {trees} trees at {fx},{fy} is an amber site waiting for its clearing, without wood an amber blueprint; "
            + $"the clearing tool marked {marked} tiles");
        return null;
    }

    // Step 3a (A1-18, A1-19): the road tool lays a trail along a dragged line and a square as a rectangle (green tiles, the plate with the
    // class), a house on the road is refused with on_road, R turns the tool to «take away» and a drag takes the road away again; the well and
    // the market are on the shelf (refused before the village with the era's reason) and drawn finished.
    private static string? CheckRoadsAndSquare(Simulation sim, BuildingLayer layer, FootprintOverlay overlay, BuildMode mode)
    {
        GameWorld world = sim.World!;
        if (Construction.CenterTile(sim) is not { } center || !FindRoadSpot(sim, center.X, center.Y, out int x, out int y))
        {
            return "roads: no free 6×3 spot near the center";
        }

        if (!mode.BeginRoad(area: false) || !mode.IsRoad || !mode.IsActive)
        {
            return "roads: the road tool did not start";
        }

        for (int turns = 0; turns < 4 && (mode.RoadKind != Core.Tiles.RoadClass.Trail || mode.RoadRemoves); turns++)
        {
            mode.CycleRoad();
        }

        mode.BeginRoadDrag(x, y);
        if (!mode.PreviewRoad(x, y, x + 5, y) || overlay.Line.Count != 6 || overlay.Line.Any(t => t.State != LineState.Ok)
            || mode.Plate is not { Visible: true, Refused: false } || mode.RoadPreview is not { Laid: 6 })
        {
            return $"roads: the trail preview from {x},{y} is not six green tiles ({overlay.Line.Count}, {mode.Placement.Reason})";
        }

        if (!mode.FinishRoad(x + 5, y) || !mode.IsRoad)
        {
            return "roads: releasing the drag sent nothing or ended the tool";
        }

        sim.Step();
        if (Enumerable.Range(0, 6).Any(i => world.Tiles.GetBuiltRoad(x + i, y) != Core.Tiles.RoadClass.Trail))
        {
            return $"roads: the trail from {x},{y} was not laid";
        }

        // The square: a rectangle of the same tool.
        mode.Cancel();
        mode.BeginRoad(area: true);
        for (int turns = 0; turns < 4 && (mode.RoadKind != Core.Tiles.RoadClass.Trail || mode.RoadRemoves); turns++)
        {
            mode.CycleRoad();
        }

        mode.BeginRoadDrag(x, y + 1);
        if (!mode.FinishRoad(x + 2, y + 2))
        {
            return "roads: the square sent nothing";
        }

        sim.Step();
        int square = Enumerable.Range(0, 3).Sum(dx => Enumerable.Range(1, 2).Count(dy => world.Tiles.GetBuiltRoad(x + dx, y + dy) == Core.Tiles.RoadClass.Trail));
        if (square != 6)
        {
            return $"roads: the square has {square} of its 6 tiles";
        }

        // Nothing but a gate stands on a road.
        mode.Cancel();
        GiveWood(sim, 40);
        if (!mode.Begin("house") || mode.Preview(x + 1, y) || mode.Placement.Reason != BuildResult.OnRoad || mode.Plate is not { Refused: true })
        {
            return $"roads: a house on the road is not refused with on_road ({mode.Placement.Reason})";
        }

        // Step 3a (A1-18): a house pointed two tiles off the trail is moved up to it (not with Alt), and the ghost shows its door there.
        (int sx, int sy) = mode.SnapToRoad(x + 3, y + 3);
        if ((sx, sy) != (x + 3, y + 1) || mode.SnapToRoad(x + 3, y + 3, free: true) != (x + 3, y + 3))
        {
            return $"roads: a house pointed at {x + 3},{y + 3} is not moved up to the trail (it stands at {sx},{sy})";
        }

        if (!mode.Preview(sx, sy) || overlay.PreviewEntrance is not { Side: EntranceSide.North } door || door.DoorY != y)
        {
            return $"roads: the house by the trail shows no door on the trail ({mode.Placement.Reason}, {overlay.PreviewEntrance})";
        }

        // The well and the market: on the shelf, refused with the era's reason before the village, drawn when they stand.
        mode.Cancel();
        bool beforeVillage = Construction.CurrentEra(sim).Order < 2;
        if (!mode.Begin("well") || mode.Preview(x + 6, y + 4) == beforeVillage || !mode.Begin("market") || mode.Preview(x + 7, y + 4) == beforeVillage)
        {
            return $"roads: the well or the market in the build mode: {mode.Placement.Reason} (before the village: {beforeVillage})";
        }

        mode.Cancel();
        var made = new List<EntityId>();
        EntityId well = PutFinished(sim, "well", x + 6, y + 4, 0, made);
        EntityId market = PutFinished(sim, "market", x + 7, y + 4, 0, made);
        layer.Refresh();
        string? drawn = layer.FrameIdOf(well) != "well_l1_s3" ? $"roads: the well is drawn as {layer.FrameIdOf(well)}"
            : layer.FrameIdOf(market) != "market_l1_s3" ? $"roads: the market is drawn as {layer.FrameIdOf(market)}" : null;
        foreach (EntityId id in made)
        {
            Building b = world.Buildings.Get(id);
            (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            for (int ty = b.Y; ty < b.Y + h; ty++)
            {
                for (int tx = b.X; tx < b.X + w; tx++)
                {
                    world.Tiles.Release(tx, ty, id);
                }
            }

            sim.Entities.Destroy(id);
        }

        layer.Refresh();
        if (drawn is not null)
        {
            return drawn;
        }

        // R turns the tool to «take away»; a drag over the line and the square takes the roads away again.
        mode.BeginRoad(area: true);
        for (int turns = 0; turns < 4 && !mode.RoadRemoves; turns++)
        {
            mode.CycleRoad();
        }

        mode.BeginRoadDrag(x, y);
        if (!mode.RoadRemoves || !mode.FinishRoad(x + 5, y + 2))
        {
            return "roads: taking the roads away sent nothing";
        }

        mode.Cancel();
        sim.Step();
        if (world.Tiles.BuiltRoadTiles != 0)
        {
            return $"roads: {world.Tiles.BuiltRoadTiles} built tiles stayed after taking them away";
        }

        GD.Print($"Smoke buildings: a trail of 6 tiles and a square of 6 laid at {x},{y}, a house on it refused, the well and the market drawn, the roads taken away");
        return null;
    }

    // Step 3a, wave 3а.5 (A1-27, A1-25): in a village (four residents and the town hall), the ring tool outlines a ring around the center — the
    // preview shows its tiles and the plate the walls, towers and gates —, the release sends one order and every piece waits in the queue as one
    // ring; cancelling them gives the queue back empty. A field's plate tells good land from ordinary land. Runs last: it leaves a village.
    private static string? CheckRingAndGoodLand(Simulation sim, FootprintOverlay overlay, BuildMode mode)
    {
        GameWorld world = sim.World!;
        int meeting = Core.Residents.Arrivals.MeetingTiles(sim).Count;
        for (int i = world.Residents.Count; i < 4; i++)
        {
            sim.Enqueue(new SpawnResidentCommand(string.Empty));
            sim.Step();
        }

        if (world.Residents.Count < 4)
        {
            return $"ring: {world.Residents.Count} residents of 4 spawned (center {Construction.FindCenter(sim)}, {meeting} meeting tiles)";
        }

        GiveWood(sim, 60);
        GiveItem(sim, "stone", 30);
        BuildResult placed = BuildResult.None;
        for (int attempt = 0; attempt < 5 && placed != BuildResult.Ok; attempt++)
        {
            if (Construction.CenterTile(sim) is not { } camp || !FindSpotFor(sim, "town_hall", camp.X, camp.Y, out int hx, out int hy))
            {
                return $"ring: no place for the town hall ({world.Residents.Count} residents)";
            }

            sim.Enqueue(new PlaceBuildingCommand("town_hall", hx, hy));
            sim.Step();
            placed = world.BuildingEvents[^1].Result;
        }

        for (int i = 0; i < sim.Calendar.TicksPerDay && !(Construction.FindCenter(sim) is var hall && hall != EntityId.None
            && world.Buildings.Get(hall) is { State: BuildingState.Active } b && Construction.DefOf(sim.Content, b).Id == "town_hall"); i++)
        {
            sim.Step();
        }

        // The settlement reaches the village when a resident comes to the finished town hall with four living there (the era then stays).
        for (int i = world.Residents.Count; i < 5; i++)
        {
            sim.Enqueue(new SpawnResidentCommand(string.Empty));
            sim.Step();
        }

        if (Construction.CurrentEra(sim).Order < 2 || Construction.CenterTile(sim) is not { } center)
        {
            return $"ring: the town hall did not make a village ({Construction.CurrentEra(sim).Id}, the order: {placed}, {world.Residents.Count} residents)";
        }

        // The ring: the smallest square around the center whose every piece goes up.
        RingPlan? found = null;
        for (int r = 3; r <= 9 && found is null; r++)
        {
            RingPlan plan = Rings.Plan(sim, center.X - r, center.Y - r, center.X + r, center.Y + r);
            found = plan is { Reason: BuildResult.Ok, Refused: 0 } ? plan : null;
        }

        if (found is not { } ring)
        {
            return "ring: no square around the center takes a whole ring";
        }

        int queued = world.BlueprintQueue.Count;
        if (!mode.BeginRing() || !mode.IsRing)
        {
            return "ring: the ring tool did not start";
        }

        mode.BeginRingDrag(ring.Left, ring.Top);
        if (!mode.PreviewRing(ring.Left, ring.Top, ring.Right, ring.Bottom) || overlay.Line.Count < ring.Placed || overlay.Ghosts.Count != ring.Walls
            || mode.Plate is not { Visible: true, Refused: false } plate || !plate.LineText.Contains(ring.Walls.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"ring: the preview shows {overlay.Line.Count} tiles and {overlay.Ghosts.Count} walls for {ring.Walls} walls ('{mode.Plate?.LineText}')";
        }

        if (!mode.FinishRing(ring.Right, ring.Bottom) || mode.IsActive)
        {
            return "ring: the release sent nothing or kept the tool";
        }

        sim.Step();
        BuildingEvent order = world.BuildingEvents.Last(e => e.Command == PlaceRingCommand.KindName);
        List<EntityId> sites = [.. ring.Pieces.Where(p => p.Ok).Select(p => world.Tiles.GetOccupant(p.X, p.Y)).Where(e => e != EntityId.None).Distinct()];
        int waiting = world.BlueprintQueue.Count(b => b.Ring > 0);
        if (order.Result != BuildResult.Ok || order.Upgraded != ring.Placed || sites.Count != ring.Placed || waiting == 0
            || world.BlueprintQueue.Count != queued + waiting || Blueprints.WaitingForMaterials(sim) > queued + 1)
        {
            return $"ring: the order set out {order.Upgraded} of {ring.Placed} pieces ({order.Result}), {sites.Count} sites stand, {waiting} wait in the queue";
        }

        foreach (EntityId site in sites)
        {
            sim.Enqueue(new CancelBuildingCommand(site));
        }

        sim.Step();
        if (world.BlueprintQueue.Any(b => b.Ring > 0) || ring.Pieces.Where(p => p.Ok).Any(p => world.Tiles.IsOccupied(p.X, p.Y)))
        {
            return "ring: cancelling the ring's sites left some standing or in the queue";
        }

        // A field's plate: «Хорошая земля: урожай +N %» on good land, «Обычная земля» elsewhere.
        string? land = CheckFieldPlate(sim, mode, center.X, center.Y);
        if (land is not null)
        {
            return land;
        }

        GD.Print($"Smoke ring: {ring.Walls} walls, {ring.Towers} towers, {ring.Gates} gate around the town hall at {center.X},{center.Y} in one order, cancelled; the field's plate tells the good land");
        return null;
    }

    // The field tool's plate names the good land and its bonus on a spot of good land, and ordinary land elsewhere.
    private static string? CheckFieldPlate(Simulation sim, BuildMode mode, int x, int y)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGet("field", out BuildingDef field))
        {
            return "ring: no field in the content";
        }

        GiveWood(sim, 40);
        (int X, int Y)? good = null;
        (int X, int Y)? plain = null;
        for (int r = 2; r <= 3 * SearchRadius && (good is null || plain is null); r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r || !Construction.CheckOrder(sim, "field", x + dx, y + dy, 0).IsOk)
                    {
                        continue;
                    }

                    bool isGood = Core.Economy.GoodLand.BonusPercent(sim.Content, world, field, x + dx, y + dy, 0) > 0;
                    good ??= isGood ? (x + dx, y + dy) : null;
                    plain ??= isGood ? null : (x + dx, y + dy);
                }
            }
        }

        if (good is not { } g || plain is not { } p)
        {
            return $"ring: no field spot on good land ({good}) or on ordinary land ({plain}) near the center";
        }

        int bonus = Core.Economy.GoodLand.BonusPercent(sim.Content, world, field, g.X, g.Y, 0);
        mode.Begin("field");
        mode.Preview(g.X, g.Y);
        string goodLine = mode.Plate?.LineText ?? string.Empty;
        mode.Preview(p.X, p.Y);
        string plainLine = mode.Plate?.LineText ?? string.Empty;
        mode.Cancel();
        string percent = "+" + bonus.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return goodLine.Contains(percent, StringComparison.Ordinal) && !plainLine.Contains(percent, StringComparison.Ordinal)
            ? null
            : $"ring: the field's plate reads '{goodLine}' on good land and '{plainLine}' on ordinary land";
    }

    // The placement of `id` nearest to (x, y) that the strict check takes now.
    private static bool FindSpotFor(Simulation sim, string id, int x, int y, out int foundX, out int foundY)
    {
        for (int r = 1; r <= 3 * SearchRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && Construction.CheckPlacement(sim, id, x + dx, y + dy, 0).IsOk)
                    {
                        (foundX, foundY) = (x + dx, y + dy);
                        return true;
                    }
                }
            }
        }

        (foundX, foundY) = (0, 0);
        return false;
    }

    // A 6×3 block of free plain ground nearest to (x, y) inside the territory (a trail takes every tile).
    private static bool FindRoadSpot(Simulation sim, int x, int y, out int foundX, out int foundY)
    {
        GameWorld world = sim.World!;
        for (int r = 3; r <= 3 * SearchRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    int sx = x + dx;
                    int sy = y + dy;
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r
                        && BuiltRoads.Plan(sim, sx, sy, sx + 5, sy + 2, true, Core.Tiles.RoadClass.Trail, false) is { Laid: 18, Clearing: 0 }
                        && Construction.CheckPlacement(sim, "well", sx + 6, sy + 4, 0).Reason is BuildResult.Ok or BuildResult.RequirementNotMet or BuildResult.NotEnoughMaterials
                        && Construction.CheckPlacement(sim, "market", sx + 7, sy + 4, 0).Reason is BuildResult.Ok or BuildResult.RequirementNotMet or BuildResult.NotEnoughMaterials)
                    {
                        (foundX, foundY) = (sx, sy);
                        return true;
                    }
                }
            }
        }

        (foundX, foundY) = (0, 0);
        return false;
    }

    // The house spot nearest to (x, y) where an order waits only for the clearing of trees and rocks (the wood is given).
    private static bool FindForestSpot(Simulation sim, int x, int y, out int foundX, out int foundY, out int clearing)
    {
        for (int r = 2; r <= 3 * SearchRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && Construction.CheckOrder(sim, "house", x + dx, y + dy, 0) is { IsOk: true, Waits: false, Clearing: > 0 } order)
                    {
                        (foundX, foundY, clearing) = (x + dx, y + dy, order.Clearing);
                        return true;
                    }
                }
            }
        }

        (foundX, foundY, clearing) = (0, 0, 0);
        return false;
    }

    // A house spot nearest to (x, y) that only the materials keep from being ready.
    private static bool FindShortSpot(Simulation sim, int x, int y, out int foundX, out int foundY)
    {
        for (int r = 2; r <= 3 * SearchRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && Construction.CheckPlacement(sim, "house", x + dx, y + dy, 0).Reason == BuildResult.NotEnoughMaterials)
                    {
                        (foundX, foundY) = (x + dx, y + dy);
                        return true;
                    }
                }
            }
        }

        (foundX, foundY) = (0, 0);
        return false;
    }

    private static bool IsFreeArea(GameWorld world, Core.Pathfinding.PassabilityGrid grid, int x, int y, int width, int height)
    {
        if (x < 1 || y < 1 || x + width >= world.Size || y + height >= world.Size)
        {
            return false;
        }

        int level = world.Map.Terrain.GetHeight(x, y);
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (!grid.IsPassable(tx, ty) || world.Tiles.IsOccupied(tx, ty) || world.Map.Terrain.GetHeight(tx, ty) != level || world.Map.Terrain.IsRiver(tx, ty))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static string? WaitActive(Simulation sim, EntityId building)
    {
        for (int i = 0; i < MaxSteps && sim.World!.Buildings.Get(building).State != BuildingState.Active; i++)
        {
            sim.Step();
        }

        return sim.World!.Buildings.Get(building).State == BuildingState.Active ? null : $"chimney smoke: the house did not finish ({sim.World.Buildings.Get(building).State})";
    }

    private static void GiveWood(Simulation sim, int count) => GiveItem(sim, "wood", count);

    private static void GiveItem(Simulation sim, string item, int count)
    {
        sim.Content.TryGetId(item, out DefId id);
        ref Inventory backpack = ref sim.World!.Inventories.Get(sim.World.HeroEntity);
        backpack = backpack.Add(id, count, sim.Content.Get<ItemDef>(id).StackSize, out _);
    }

    private static void ClearItem(Simulation sim, string item)
    {
        sim.Content.TryGetId(item, out DefId id);
        ref Inventory backpack = ref sim.World!.Inventories.Get(sim.World.HeroEntity);
        backpack = backpack.Remove(id, backpack.Count(id), out _);
    }

    // A row of five free house footprints along +x (two tiles apart), searched in rings around (x, y).
    private static bool FindFreeRow(Simulation sim, BuildingDef def, int x, int y, out int foundX, out int foundY)
    {
        for (int r = 0; r <= SearchRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                    {
                        continue;
                    }

                    bool free = true;
                    for (int k = 0; k < 5 && free; k++)
                    {
                        free = Construction.CheckPlacement(sim, def.Id, x + dx + (2 * k), y + dy, 0).Reason is BuildResult.Ok or BuildResult.NotEnoughMaterials;
                    }

                    if (free)
                    {
                        foundX = x + dx;
                        foundY = y + dy;
                        return true;
                    }
                }
            }
        }

        foundX = 0;
        foundY = 0;
        return false;
    }

    // The first tile, scanning rings around (x, y), where Core accepts the building.
    internal static bool FindSpot(Simulation sim, string building, EntityId moving, int x, int y, out int foundX, out int foundY)
    {
        for (int r = 0; r <= SearchRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && Construction.CheckPlacement(sim, building, x + dx, y + dy, 0, moving).IsOk)
                    {
                        foundX = x + dx;
                        foundY = y + dy;
                        return true;
                    }
                }
            }
        }

        foundX = 0;
        foundY = 0;
        return false;
    }
}
