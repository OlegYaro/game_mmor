using Core.Content;
using Core.Entities;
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
/// The atmosphere part of the smoke test (ADR 0016): the data file loads; the layers of the world view exist in the right z order
/// against the chunk layers, the fog and the overlays; the effects quality turns the passes on and off (grade, clouds, wind,
/// water, mist, particles); the state follows the alarm; a finished house gets a shadow and lit windows, a forge a halo and
/// sparks, a construction neither; the settings page offers the three qualities. Pixels are not checked (headless).
/// Returns null when everything passed, otherwise the reason.
/// </summary>
public static class AtmosphereSmoke
{
    private const int MapSize = 96;

    // The largest map the new game offers: its deepest chunk ground layer must still lie under the ground effects.
    private const int LargestMap = 2048;

    /// <summary>Runs the checks with nodes parented under <paramref name="host"/> (freed before returning).</summary>
    public static string? Check(Node host, ContentCatalog content, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!Atmosphere.TryGetShared(out AtmosphereFile data, out string error))
        {
            return "atmosphere: " + error;
        }

        if (data.Presets.Count < AtmosphereFile.MinPresets || data.PresetOf(data.DefaultPreset) is null)
        {
            return $"atmosphere: {data.Presets.Count} presets, default '{data.DefaultPreset}'";
        }

        CoreSimulation sim = CoreSimulation.CreateNewGame(content, new NewGameOptions(seed, MapSize, Difficulty.Normal));
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        WorldView view = GD.Load<PackedScene>(WorldView.ScenePath).Instantiate<WorldView>();
        host.AddChild(view);
        EffectsQuality before = UserSettings.Effects;
        try
        {
            view.Bind(sim);
            view.BuildNow();
            return CheckLayers(view) ?? CheckQuality(view) ?? CheckStates(view, sim) ?? CheckBuildings(view, sim) ?? CheckMist(data) ?? CheckSettings(host, before);
        }
        finally
        {
            view.Atmosphere.SetQuality(before);
            view.Unbind();
            host.RemoveChild(view);
            view.Free();
        }
    }

    // Every layer exists under the world view, and the z order is ground < ground effects < objects < air effects < mist < fog
    // < grade < territory < footprints and floating text.
    private static string? CheckLayers(WorldView view)
    {
        int deepestGround = -1000 + (2 * (ChunkCoord.CountPerSide(LargestMap) - 1));
        (string Name, int Z)[] order =
        [
            ("chunk ground", deepestGround), ("GroundFx", view.GroundFx.ZIndex), ("Objects", view.ObjectsRoot.ZIndex), ("Lights", view.Lights.ZIndex),
            ("Mist", view.Mist.ZIndex), ("Fog", view.Fog.ZIndex), ("PostFx", view.PostFx.ZIndex), ("Territory", TerritoryOverlay.OverlayZIndex),
            ("Footprints", FootprintOverlay.OverlayZIndex),
        ];
        for (int i = 1; i < order.Length; i++)
        {
            if (order[i].Z <= order[i - 1].Z)
            {
                return $"atmosphere: layer {order[i].Name} (z {order[i].Z}) is not above {order[i - 1].Name} (z {order[i - 1].Z})";
            }
        }

        if (view.Ambient.ZIndex != Atmosphere.AirFxZ || FloatingText.ZLayer <= view.PostFx.ZIndex)
        {
            return $"atmosphere: particles at z {view.Ambient.ZIndex}, floating text at {FloatingText.ZLayer} (grade {view.PostFx.ZIndex})";
        }

        if (view.Shadows is not CanvasGroup || view.Shadows.GetParent() != view.GroundFx || view.Pools.GetParent() != view.GroundFx
            || view.Ambient.Ground.GetParent() != view.GroundFx || view.Atmosphere.GetParent() != view || view.PostFx.Camera != view.Camera)
        {
            return "atmosphere: the ground effects are not grouped under GroundFx (shadows a canvas group) or the grade has no camera";
        }

        Chunk(view, out WorldChunk? chunk);
        return chunk is not null && chunk.Ground.ZIndex < view.GroundFx.ZIndex ? null : "atmosphere: no chunk or a chunk ground above the ground effects";
    }

    private static void Chunk(WorldView view, out WorldChunk? chunk) => chunk = view.Chunks.Active.Values.FirstOrDefault();

    // Low quality turns off the costly passes, high turns everything on; the wind and the clouds follow.
    private static string? CheckQuality(WorldView view)
    {
        Atmosphere atmosphere = view.Atmosphere;
        atmosphere.SetQuality(EffectsQuality.Low);
        float lowClouds = view.Fog.FogMaterial!.GetShaderParameter("cloud_strength").AsSingle();
        float lowWind = WorldArt.WindMaterial.GetShaderParameter("amplitude").AsSingle();
        if (view.PostFx.Visible || lowClouds != 0f || lowWind != 0f || RiverLayer.Styled || view.Ambient.Capacity != 0 || view.Lights.Visible || !view.Shadows.Visible)
        {
            return $"atmosphere: low quality left grade {view.PostFx.Visible}, clouds {lowClouds}, wind {lowWind}, water {RiverLayer.Styled}, "
                + $"particles {view.Ambient.Capacity}, glow {view.Lights.Visible} on, shadows {view.Shadows.Visible}";
        }

        atmosphere.SetQuality(EffectsQuality.High);
        float clouds = view.Fog.FogMaterial.GetShaderParameter("cloud_strength").AsSingle();
        float wind = WorldArt.WindMaterial.GetShaderParameter("amplitude").AsSingle();
        if (!view.PostFx.Visible || clouds <= 0f || wind <= 0f || !RiverLayer.Styled || view.Ambient.Capacity <= 0 || !view.Lights.Visible)
        {
            return $"atmosphere: high quality has grade {view.PostFx.Visible}, clouds {clouds}, wind {wind}, water {RiverLayer.Styled}, particles {view.Ambient.Capacity}";
        }

        if (CheckOmen(view) is { } omen)
        {
            return omen;
        }

        // The wind is the material of the object and decor layers; its mask bends crowns and grass, never rocks.
        WorldChunk chunk = view.Chunks.Active.Values.First();
        TileSetAtlasSource objects = (TileSetAtlasSource)view.Chunks.Art!.TileSet.GetSource(WorldArt.ObjectSource);
        Vector2I tree = view.Chunks.Art.TreeTile(TreeSpecies.Broadleaf, 0) * objects.TextureRegionSize;
        Vector2I rock = view.Chunks.Art.RockTile(0) * objects.TextureRegionSize;
        int slot = (int)WorldArt.WindMaterial.GetShaderParameter("cell").AsSingle();
        if (chunk.Objects.Material != WorldArt.WindMaterial || chunk.Decor.Material != WorldArt.WindMaterial || WorldArt.WindMask is not { } mask
            || mask.GetPixel(tree.X / slot, tree.Y / slot).R < 0.5f || mask.GetPixel(rock.X / slot, rock.Y / slot).R > 0.5f)
        {
            return "atmosphere: the wind is not on the object layers, or its mask does not bend the trees only";
        }

        return null;
    }

    // Q24 (VIS-37): a new game shows no omen; a raid coming from the east raises smoke at the right edge of the view and sends crows
    // circling; the omen goes when the news does.
    private static string? CheckOmen(WorldView view)
    {
        AmbientFx ambient = view.Ambient;
        ambient._Process(0.05);
        if (ambient.Omen != OmenStage.None)
        {
            return $"atmosphere: a new game already shows the omen {ambient.Omen}";
        }

        ambient.ForcedOmen = (OmenStage.Coming, Vector2.Right);
        for (int i = 0; i < 60; i++)
        {
            ambient._Process(0.05);
        }

        (int smoke, int crows) = ambient.OmenCensus();
        Rect2 seen = view.Camera.VisibleWorldRect;
        bool right = ambient.OmenSide.X > 0.9f;
        ambient.ForcedOmen = (OmenStage.None, Vector2.Up);
        // The last puffs may start up to a look (1 s) later and live 5 s at most.
        for (int i = 0; i < 130; i++)
        {
            ambient._Process(0.05);
        }

        (int smokeAfter, _) = ambient.OmenCensus();
        ambient.ForcedOmen = null;
        if (smoke < 10 || crows < 3 || !right || ambient.Omen != OmenStage.None || smokeAfter > 0)
        {
            return $"atmosphere: a coming raid shows {smoke} puffs of smoke and {crows} crows on side {ambient.OmenSide} of view {seen}; {smokeAfter} puffs after the news is gone";
        }

        GD.Print($"Smoke atmosphere: a coming raid from the east smokes at the right edge ({smoke} puffs) and sends {crows} crows; the omen goes with the news");
        return null;
    }

    // The bell turns the state to alarm and back; a forced state settles at once with all its weight.
    private static string? CheckStates(WorldView view, CoreSimulation sim)
    {
        Atmosphere atmosphere = view.Atmosphere;
        if (Atmosphere.StateOf(sim) != AtmosphereState.Normal)
        {
            return $"atmosphere: a new game is in state {Atmosphere.StateOf(sim)}";
        }

        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        AtmosphereState alarm = Atmosphere.StateOf(sim);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        if (alarm != AtmosphereState.Alarm || Atmosphere.StateOf(sim) != AtmosphereState.Normal)
        {
            return $"atmosphere: the bell gave state {alarm}, then {Atmosphere.StateOf(sim)}";
        }

        atmosphere.ForcedState = AtmosphereState.Siege;
        atmosphere.Settle();
        bool settled = atmosphere.State == AtmosphereState.Siege && atmosphere.Weights[(int)AtmosphereState.Siege] == 1f && atmosphere.GlowScale > 1f;
        atmosphere.ForcedState = null;
        atmosphere.Settle();
        return settled && atmosphere.Weights[(int)AtmosphereState.Normal] == 1f ? null : "atmosphere: a forced siege did not settle (or did not brighten the fires)";
    }

    // A finished level 2 house: shadow and lit windows; a finished forge: a halo and sparks; a construction: no lit windows.
    private static string? CheckBuildings(WorldView view, CoreSimulation sim)
    {
        var layer = new BuildingLayer();
        view.AddChild(layer);
        try
        {
            layer.Attach(view);
            Gameplay.UiShots.Piece[] pieces = [new("house", 0, 0, Level: 2), new("forge", 3, 0), new("house", 6, 0)];
            if (!UiShots.TryPutGroup(sim, pieces, [], out _, out Dictionary<UiShots.Piece, EntityId> ids))
            {
                return "atmosphere: no flat place for the test buildings";
            }

            EntityId house = ids[pieces[0]];
            EntityId forge = ids[pieces[1]];
            EntityId site = ids[pieces[2]];
            Core.Buildings.Building building = sim.World!.Buildings.Get(site);
            sim.World.Buildings.Set(site, building with { State = Core.Buildings.BuildingState.Constructing });
            layer.Refresh();
            Sprite2D? body = layer.SpriteOf(house);
            Sprite2D? emit = layer.EmitOf(house);
            if (body is null || emit is null || emit.GetParent() != body || emit.RegionRect != body.RegionRect || emit.Material != view.Atmosphere.EmitMaterial)
            {
                return $"atmosphere: the house has no lit windows over its frame ({layer.FrameIdOf(house)})";
            }

            if (layer.EmitOf(site) is not null)
            {
                return "atmosphere: a construction site has lit windows";
            }

            if (layer.Shadows is not { } shadows || shadows.CastOf(house) is not { Length: >= 4 } cast || shadows.CastOf(site) is null)
            {
                return "atmosphere: the buildings have no shadows";
            }

            // The cast reaches away from the light (down and to the left on screen) past the footprint.
            Vector2? bottom = layer.BottomOf(house);
            if (bottom is null || cast.Min(p => p.X) >= bottom.Value.X - 32)
            {
                return $"atmosphere: the house shadow does not reach left past its footprint ({cast.Min(p => p.X)} vs bottom {bottom})";
            }

            if (layer.HaloOf(forge) is not { } halo || halo.GetParent() != view.Lights || view.Ambient.FireCount < 1 || layer.HaloOf(house) is not null)
            {
                return $"atmosphere: the forge has no halo or sparks (fires {view.Ambient.FireCount}), or the house has one";
            }

            GD.Print($"Smoke atmosphere: {shadows.Count} shadows, house lit by {layer.FrameIdOf(house)}, forge halo at {halo.Position}");
            return null;
        }
        finally
        {
            view.RemoveChild(layer);
            layer.Free();
        }
    }

    // The mist rises from dawn, is thickest at its peak hour and has burned off by its end hour.
    private static string? CheckMist(AtmosphereFile data)
    {
        MistSettings m = data.Mist;
        bool ok = Atmosphere.MistAt(m, m.StartHour) == 0f && Mathf.IsEqualApprox(Atmosphere.MistAt(m, m.PeakHour), 1f) && Atmosphere.MistAt(m, m.EndHour) == 0f
            && Atmosphere.MistAt(m, 12f) == 0f;
        return ok ? null : "atmosphere: the mist does not rise and burn off by its hours";
    }

    // The settings page offers low, medium and high, shows the stored one and stores a choice.
    private static string? CheckSettings(Node host, EffectsQuality before)
    {
        var panel = new SettingsPanel();
        host.AddChild(panel);
        try
        {
            Game.Ui.Kit.Segmented effects = panel.EffectsSelector;
            if (effects.Count != 3 || effects.Selected != (int)before || SettingsPanel.EffectsKeys.Length != 3)
            {
                return $"atmosphere: the settings offer {effects.Count} effects choices, selected {effects.Selected}";
            }

            EffectsQuality other = before == EffectsQuality.Low ? EffectsQuality.Medium : EffectsQuality.Low;
            effects.Press((int)other);
            bool stored = UserSettings.Effects == other;
            UserSettings.SetEffects(before);
            return stored ? null : "atmosphere: choosing an effects quality did not store it";
        }
        finally
        {
            host.RemoveChild(panel);
            panel.Free();
        }
    }
}
