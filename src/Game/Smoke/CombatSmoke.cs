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
/// drawn by <see cref="CombatLayer"/> with the orc art, a hurt combatant must get a health bar, and a combat event (a kill)
/// must appear within <see cref="FightTicks"/>. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class CombatSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_combat";
    private const int BuildTicks = 130;
    private const int FightTicks = 600;
    private const int SpawnDistance = 5;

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

        if (layer.HasBar(enemy))
        {
            return "combat: an unhurt orc has a health bar";
        }

        bool barSeen = false;
        bool killed = false;
        long events = world.LastCombatEventSequence;
        for (int tick = 0; tick < FightTicks && !killed; tick++)
        {
            sim.Step();
            layer.Sync();
            foreach (EntityId fighter in new[] { enemy, guard })
            {
                if (world.Combatants.TryGet(fighter, out Combatant c) && c.Hp > 0 && c.Hp < Combatants.MaxHp(sim, fighter) && layer.HasBar(fighter))
                {
                    barSeen = true;
                }
            }

            killed = world.CombatEvents.Any(e => e.Sequence > events && e.Kind is CombatEventKind.EnemyKilled or CombatEventKind.ResidentKilled);
        }

        if (!killed)
        {
            return $"combat: the fight did not end in {FightTicks} ticks";
        }

        if (!barSeen)
        {
            return "combat: no health bar was shown over a hurt fighter";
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

        GD.Print($"Smoke combat: orc drawn, health bars, fight resolved ({(enemyGone ? "orc" : "guard")} fell) OK");
        return null;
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
