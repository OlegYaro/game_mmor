using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Siege;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The assault both ways of wave 5b-1 in the game scene (ADR 0028): the barracks' inspector offers a ram with its cost in words (no raw
/// key) and builds it; the ram is drawn with the player's own cells (not an orc's, not the fallback) and is no enemy for the right
/// click; the gate's inspector fits a cauldron and the siege layer draws it over the gate (and no effect without a pour). The pour itself
/// is covered by the Core tests and the screenshots (<c>UI_SHOTS_SCENE=siege</c>). Returns null when everything passed, otherwise the reason.
/// </summary>
public static class SiegeSmoke
{
    private const int MapSize = 128;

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
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_siege")))
            {
                return "siege: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "siege: new game did not start " + error;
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
        sim.Step(2);
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 8, 4, out int x, out int y))
        {
            return "siege: no free area for the barracks and the gate";
        }

        EntityId barracks = BuildingRenderSmoke.PutFinished(sim, "barracks", x, y, 0, made);
        EntityId gate = BuildingRenderSmoke.PutFinished(sim, "gate", x + 5, y, 0, made);
        Fortifications.EnsureDurability(sim, gate);
        host.Send(new GiveItemCommand("wood", 120));
        host.Send(new GiveItemCommand("lumber", 40));
        sim.Step(2);

        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        root.Selection.Select(barracks);
        inspector.Refresh();
        string text = inspector.SiegeText;
        if (text.Length < 10 || text.Contains("ui.", StringComparison.Ordinal) || text.Contains("unit.", StringComparison.Ordinal) || !inspector.SiegeButton.Visible
            || inspector.SiegeButton.Disabled)
        {
            return $"siege: the barracks' siege block has no words, raw keys or no ready button: '{text}'";
        }

        inspector.SiegeButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        if (!SiegeWorks.TryGetOrder(world, barracks, out EngineOrder order))
        {
            return "siege: the barracks' button ordered no ram";
        }

        sim.Step((int)(order.ReadyTick - sim.Tick) + 2);
        EntityId ram = world.Combatants.Entities.ToArray().FirstOrDefault(e => SiegeWorks.IsEngine(sim, e) && world.Combatants.Get(e).Faction == FactionIds.Player);
        if (ram == EntityId.None)
        {
            return "siege: no ram stands at the barracks";
        }

        host.Send(new RevealAllCommand());
        sim.Step(2);
        if (root.CombatLayer is not { } combat || root.SiegeLayer is not { } siege)
        {
            return "siege: the combat or the siege layer is missing";
        }

        combat._Process(0.1);
        if (combat.ArtIdOf(ram) != CombatLayer.OwnEnginePrefix + "ram")
        {
            return $"siege: the player's ram is drawn as '{combat.ArtIdOf(ram)}', not with its own cells";
        }

        if (combat.Enemies.Contains(ram))
        {
            return "siege: the player's ram counts as an enemy for the right click";
        }

        // The gate: the inspector fits a cauldron, the layer draws it (the hero's backpack holds its cost: no storage in this game).
        host.Send(new GiveItemCommand("wood", 20));
        host.Send(new GiveItemCommand("lumber", 10));
        sim.Step(2);
        root.Selection.Select(gate);
        inspector.Refresh();
        if (!inspector.SiegeButton.Visible || inspector.SiegeButton.Disabled || inspector.SiegeText.Contains("ui.", StringComparison.Ordinal))
        {
            return $"siege: the gate's siege block offers no cauldron: '{inspector.SiegeText}'";
        }

        inspector.SiegeButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        siege._Process(0.1);
        if (!SiegeWorks.TryGetCauldron(world, gate, out _) || siege.CauldronSpriteOf(gate) is not { Visible: true })
        {
            return "siege: the cauldron was not fitted or is not drawn over the gate";
        }

        if (!siege.IsBound || siege.EffectCount != 0)
        {
            return "siege: the siege layer is not bound or draws effects without a pour";
        }

        return CheckCollapse(sim, root, siege, gate, ram);
    }

    // Q16 (VIS-24): the gate broken by the ram falls as a picture — its copy leans and fades, its own sprite hides, a heap of stones stays.
    private static string? CheckCollapse(CoreSimulation sim, GameRoot root, SiegeLayer siege, EntityId gate, EntityId ram)
    {
        if (root.GetNodeOrNull<BuildingLayer>("BuildingLayer") is not { } buildings)
        {
            return "siege: no building layer";
        }

        buildings.Refresh();
        int before = siege.CollapsesStarted;
        Fortifications.Damage(sim, gate, int.MaxValue / 2, ram);
        siege._Process(0.1);
        if (siege.CollapsesStarted != before + 1 || siege.FallingCount == 0 || buildings.SpriteOf(gate) is { Visible: true })
        {
            return $"siege: the broken gate did not fall (falls {siege.CollapsesStarted - before}, falling {siege.FallingCount}, own sprite shown {buildings.SpriteOf(gate)?.Visible}, "
                + $"miss '{siege.LastCollapseMiss}', gate hp {(sim.World!.Durabilities.TryGet(gate, out Durability d) ? d.Hp : -1)})";
        }

        siege._Process(CollapseFx.Seconds + 0.1);
        return siege.FallingCount == 0 && siege.GatePileCount == 1 ? null
            : $"siege: after the fall {siege.FallingCount} copies still fall and {siege.GatePileCount} gates lie in heaps (want 0 and 1)";
    }
}
