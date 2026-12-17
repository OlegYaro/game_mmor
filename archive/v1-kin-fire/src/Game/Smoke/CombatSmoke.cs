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
/// Combat on the map part of the smoke test (M4, slice С2): a guard stands next to the settlement center, an orc warrior is
/// put a few tiles away with <see cref="DevSpawnUnitCommand"/>, and the simulation runs until the fight is over. The orc must be
/// drawn by <see cref="CombatLayer"/> with the orc art, a hurt fighter must get the plaque of its squad (iteration 2, Б3: fighters of
/// no squad share one by block of the map), the blows must come through Core's channel of hits, the drawn bodies of the guard and the orc must
/// never be closer than <see cref="CrowdSolver.MinGap"/> (frames played between the ticks, the lunges and recoils in), and a combat
/// event (a kill) must appear within <see cref="FightTicks"/>. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class CombatSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_combat";
    private const int BuildTicks = 130;
    private const int FightTicks = 600;
    private const int SpawnDistance = 5;
    private const int FramesPerTick = 4;
    private const double FrameSeconds = 0.025;
    private const float GapTolerance = 0.01f;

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
                return "combat: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "combat: new game did not start " + startError;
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
        CombatLayer? layer = root.CombatLayer;
        if (layer is null || !layer.IsBound)
        {
            return "combat: the combat layer is missing or not bound";
        }

        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new RevealAllCommand());
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        var start = world.Map.Start;
        bool placed = false;
        for (int ring = 2; ring < MapSize && !placed; ring++)
        {
            for (int x = start.X - ring; x <= start.X + ring && !placed; x++)
            {
                if (Construction.CheckPlacement(sim, "campfire", x, start.Y + ring, 0).IsOk)
                {
                    host.Send(new PlaceBuildingCommand("campfire", x, start.Y + ring));
                    placed = true;
                }
            }
        }

        sim.Step(BuildTicks);
        host.Send(new SpawnResidentCommand("guard"));
        sim.Step(3);
        if (world.Residents.Count == 0)
        {
            return "combat: no guard appeared";
        }

        EntityId guard = world.Residents.Entities[0];

        // Q18: the guard is squad 2, whose colour is the second of the player's family.
        host.Send(new SetSquadCommand(2, new UnitSelection([guard])));
        sim.Step();
        EntityId enemy = SpawnOrc(host, world, guard);
        if (enemy == EntityId.None)
        {
            return "combat: the orc warrior did not appear";
        }

        layer.Sync();
        if (layer.EnemyCount != 1 || layer.SpriteOf(enemy) is not { } sprite || !sprite.Visible)
        {
            return $"combat: the orc is not drawn ({layer.EnemyCount} enemies shown)";
        }

        if (layer.ArtIdOf(enemy) != "enemy_orc_warrior" || layer.CellOf(enemy) is not { } cell || !cell.Id.StartsWith("enemy_orc_warrior_", StringComparison.Ordinal))
        {
            return $"combat: the orc has art {layer.ArtIdOf(enemy)} / {layer.CellOf(enemy)?.Id}";
        }

        if (layer.HasPlaque(enemy) || layer.HasBar(enemy))
        {
            return "combat: an unhurt orc has a plaque or a health bar";
        }

        if (TunicOf(sprite.Material) is not { } orcTunic || layer.ColourOf(enemy) != 0 || !Near(orcTunic, SquadColors.Of(SquadColors.OtherSide, 0)))
        {
            return $"combat: the orc's tunic is not the orcs' first colour (colour {layer.ColourOf(enemy)}, tunic {TunicOf(sprite.Material)})";
        }

        ResidentLayer? residents = root.ResidentLayer;
        bool plaqueSeen = false;
        bool bannerSeen = false;
        string? tunicMiss = "the guard was never drawn";
        bool killed = false;
        float least = float.PositiveInfinity;
        long events = world.LastCombatEventSequence;
        for (int tick = 0; tick < FightTicks && !killed; tick++)
        {
            sim.Step();
            residents?.Sync();
            layer.Sync();
            least = Math.Min(least, GapOf(layer, residents, enemy, guard));
            for (int frame = 0; frame < FramesPerTick; frame++)
            {
                // The frames between the ticks, in the order of the tree: the residents first, the combat layer (and its crowd) last.
                residents?._Process(FrameSeconds);
                layer._Process(FrameSeconds);
                least = Math.Min(least, Math.Min(GapOf(layer, residents, enemy, guard), layer.MinSideGap));
            }

            bannerSeen |= layer.BannerTiltOf(guard) is not null && layer.BannerCount > 0;
            if (tunicMiss is not null && residents?.SpriteOf(guard) is { } guardSprite)
            {
                // Step 4 wave 4.8 (VIS-20): a regiment wears its colour of the family's palette of eight.
                (float, float, float) gold = FamilyCrest.ColourOf(FamilyArmsStore.Current, SquadColors.PlayerSide, FamilyCrest.WornIndex(FamilyArmsStore.Current, 2, false, false));
                tunicMiss = !ReferenceEquals(guardSprite.Material, layer.LookOf(guard, residents.VariantOf(guard)))
                    ? "the guard of squad 2 does not wear its squad's material"
                    : TunicOf(guardSprite.Material) is not { } guardTunic || !Near(guardTunic, gold)
                        ? $"the guard's tunic is {TunicOf(guardSprite.Material)}, not squad 2's {gold}"
                        : null;
            }

            foreach (EntityId fighter in new[] { enemy, guard })
            {
                if (world.Combatants.TryGet(fighter, out Combatant c) && c.Hp > 0 && c.Hp < Combatants.MaxHp(sim, fighter) && layer.HasPlaque(fighter))
                {
                    plaqueSeen = true;
                }
            }

            killed = world.CombatEvents.Any(e => e.Sequence > events && e.Kind is CombatEventKind.EnemyKilled or CombatEventKind.ResidentKilled);
        }

        if (!killed)
        {
            return $"combat: the fight did not end in {FightTicks} ticks";
        }

        if (!plaqueSeen)
        {
            return "combat: no squad plaque was shown over a hurt fighter";
        }

        if (tunicMiss is not null)
        {
            return "combat: " + tunicMiss;
        }

        if (!bannerSeen)
        {
            return "combat: squad 2 raised no banner in its fight";
        }

        if (CheckMinimapDesk(root, sim, world, guard) is { } deskMiss)
        {
            return "combat: " + deskMiss;
        }

        int hits = layer.HitsSeen;
        if (hits == 0)
        {
            return "combat: no blow came through the channel of hits";
        }

        if (least < CrowdSolver.MinGap - GapTolerance)
        {
            return $"combat: the guard and the orc were drawn {least:0.00} px apart (at least {CrowdSolver.MinGap} px)";
        }

        layer.Sync();
        bool enemyGone = !world.Combatants.Has(enemy);
        if (enemyGone && layer.SpriteOf(enemy) is not null)
        {
            return "combat: a dead orc is still drawn";
        }

        layer.Unbind();
        if (layer.EnemyCount != 0 || layer.PoolSize != 0)
        {
            return "combat: Unbind left sprites behind";
        }

        GD.Print($"Smoke combat: orc drawn, squad plaques, {hits} hits from the feed, bodies at least {least:0.00} px apart, "
            + $"tunics by squad and a banner, minimap marks and right-click order, fight resolved ({(enemyGone ? "orc" : "guard")} fell) OK");
        return null;
    }

    // Q19 (UX-27): the minimap marks the guard of squad 2 and, with the guard selected, a right click on it sends a move order;
    // without a selection it sends nothing. Null when all is well (or the guard fell, then there is nobody to order).
    private static string? CheckMinimapDesk(GameRoot root, CoreSimulation sim, GameWorld world, EntityId guard)
    {
        if (root.Minimap is not { } minimap || root.CommandMode is not { } mode)
        {
            return "the minimap or the army control is missing";
        }

        if (!world.Combatants.Has(guard) || !sim.Positions.TryGet(guard, out Position at))
        {
            return null;
        }

        sim.Step(10);
        int tile = (at.TileY * world.Size) + at.TileX;
        if (!sim.Positions.TryGet(guard, out at) || !minimap.Marks.Any(m => m.Kind == MinimapMarkKind.Own && m.Tile == (at.TileY * world.Size) + at.TileX))
        {
            return $"the minimap does not mark the guard of squad 2 ({minimap.Marks.Count} marks, guard at tile {tile})";
        }

        (int px, int py) = Core.Geometry.IsoProjection.TileCenter(at.TileX + 2, at.TileY);
        Vector2 local = minimap.WorldToMinimap(new Vector2(px, py));
        mode.ClearSelection();
        if (minimap.OrderFrom(local))
        {
            return "a right click on the minimap sent an order with nobody selected";
        }

        // The army control learns its fighters in its frame (as CommandSmoke does).
        mode._Process(0);
        mode.Refresh();
        mode.SetSelection([guard], add: false);
        if (!minimap.OrderFrom(local) || mode.LastOrder.Kind != CombatOrderKind.Move)
        {
            Vector2 back = minimap.MinimapToWorld(local);
            return $"a right click on the minimap sent no move order for the selected guard (last order {mode.LastOrder.Kind}, "
                + $"selected {mode.Selected.Count}, running {mode.Simulation is not null}, minimap {minimap.Size}, local {local}, "
                + $"world {back} for {px},{py}, wired {minimap.OrderAt is not null}, direct {mode.OrderToTile(at.TileX + 2, at.TileY)})";
        }

        mode.ClearSelection();
        return null;
    }

    // Q18: the tunic colour a creature material puts on, or null when it recolours no tunic.
    private static (float, float, float)? TunicOf(Material? material)
    {
        if (material is not ShaderMaterial shader || shader.GetShaderParameter("tunic_on").AsSingle() < 0.5f)
        {
            return null;
        }

        Vector3 c = shader.GetShaderParameter("tunic_color").AsVector3();
        return (c.X, c.Y, c.Z);
    }

    private static bool Near((float R, float G, float B) a, (float R, float G, float B) b) =>
        Math.Abs(a.R - b.R) < 0.01f && Math.Abs(a.G - b.G) < 0.01f && Math.Abs(a.B - b.B) < 0.01f;

    // The distance between the drawn feet of the orc and the guard now, or +∞ when one of them is not drawn.
    private static float GapOf(CombatLayer layer, ResidentLayer? residents, EntityId enemy, EntityId guard)
    {
        if (layer.NodeOf(enemy) is not { Visible: true } orcNode || layer.SpriteOf(enemy) is not { } orcSprite
            || residents?.NodeOf(guard) is not { Visible: true } guardNode || residents.SpriteOf(guard) is not { } guardSprite)
        {
            return float.PositiveInfinity;
        }

        return (orcNode.Position + orcSprite.Position).DistanceTo(guardNode.Position + guardSprite.Position);
    }

    // Puts an orc warrior a few tiles from the guard; tries a few directions until one tile takes it.
    private static EntityId SpawnOrc(SimulationHost host, GameWorld world, EntityId guard)
    {
        CoreSimulation sim = host.Simulation;
        if (!sim.Positions.TryGet(guard, out Position at))
        {
            return EntityId.None;
        }

        (int dx, int dy)[] offsets = [(SpawnDistance, 0), (0, SpawnDistance), (-SpawnDistance, 0), (0, -SpawnDistance), (SpawnDistance, SpawnDistance)];
        foreach ((int dx, int dy) in offsets)
        {
            int before = world.Combatants.Count;
            host.Send(new DevSpawnUnitCommand("orc_warrior", string.Empty, at.TileX + dx, at.TileY + dy));
            sim.Step();
            if (world.Combatants.Count > before)
            {
                foreach (EntityId entity in world.Combatants.Entities)
                {
                    if (!world.Residents.Has(entity) && !world.Heroes.Has(entity))
                    {
                        return entity;
                    }
                }
            }
        }

        return EntityId.None;
    }
}
