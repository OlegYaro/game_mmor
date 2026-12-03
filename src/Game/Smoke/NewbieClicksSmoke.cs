using Core.Battle;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The newcomer's clicks of the general (iteration 2, 04_ui_design §C4 пп. 10, 11, 13, 16, 17; 06_plan В12, Б9, Б12): the real buttons, found by
/// their Kit ids and pressed, each press and each confirmation counted; a window opened by its key is no click. Hire six soldiers: «Нанять 6»
/// and «назад нельзя» (≤ 11). The short way without a single squad order: «Собрать войско» → «Выступить» on the target card → «Штурм!» at the
/// approaches (≤ 3), the clicks send nothing but the campaign's commands. Retreat from the storm: «Отступить» and the price confirmed (2). Back
/// to the city: «В город» on the card «Итог боя» (1). «Доверить командиру» (п. 15) comes with Б23. Returns null when everything passed,
/// otherwise the reason.
/// </summary>
public static class NewbieClicksSmoke
{
    private const int MapSize = 512;

    /// <summary>The goal of «Нанять 6 солдат» (04 §C4 п. 10).</summary>
    public const int HireGoal = 11;

    /// <summary>The goal of «собрать, цель, штурм» (06 В12).</summary>
    public const int StormGoal = 3;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed) =>
        Run(owner, seed, "user://smoke_clicks_hire", Hire) ?? Run(owner, seed, "user://smoke_clicks_storm", Storm) ?? Run(owner, seed, "user://smoke_clicks_trade", Trade);

    /// <summary>The goal of «Купить 30 дерева» (04 §C4 п. 9).</summary>
    public const int BuyGoal = 3;

    // П. 9: «Купить 30 дерева»: the Trade button of the toolbar, the wood's row (when not selected already), a click into the stepper's field
    // where 30 is typed, «Купить». Every click is counted.
    private static string? Trade(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        TradePane trade = root.GetNode<StorageWindow>("Ui/Root/StorageWindow").Trade;
        if (PacifyScenario.BuildTown(host) is { } town)
        {
            return "clicks: " + town;
        }

        if (!sim.Content.TryGetId("wood", out DefId wood))
        {
            return "clicks: no wood item";
        }

        // The caravan stands at the storage (its badge on «Склад и торговля»), then one press on the hub opens its trade (UI v2 wave 3).
        trade._Process(0); // the window starts reading the trade events here
        BuildingUiSmoke.Give(host, "gold", 500);
        host.Send(new DevCaravanCommand());
        sim.Step(2);
        trade._Process(0);
        root.CaravanLayer?.Sync();
        root._Process(0);
        int clicks = 0;
        Press(root.Hud.Dock.StockButton, ref clicks);
        trade.Refresh();
        int gold =Core.Trade.TradeRules.GoldOf(sim);
        int before = Core.Buildings.Construction.CountAvailable(sim, wood);
        trade.Refresh();
        if (!trade.IsOpen || trade.ShowsNoCaravan)
        {
            return $"clicks: «Склад и торговля» opened no trade with the caravan (open {trade.IsOpen})";
        }

        // The window selects its first row by itself: a click on the wood's row only when wood is not the one shown selected.
        if (trade.ChosenItem != "wood")
        {
            clicks++;
            trade.Pick("wood");
        }

        // The quantity is typed into the stepper (there is no ×30 preset): the click into its field counts, the keystrokes do not.
        clicks++;
        trade.AmountStepper.Type("30");
        trade.Refresh();
        if (trade.Quantity != 30)
        {
            return $"clicks: the typed quantity is {trade.Quantity}, not 30";
        }

        if (trade.BuyButton("wood") is not { Disabled: false } buy)
        {
            return $"clicks: «Купить ×30» is shut ('{trade.BuyButton("wood")?.Reason}')";
        }

        Press(buy, ref clicks);
        sim.Step(1);
        int bought = Core.Buildings.Construction.CountAvailable(sim, wood) - before;
        if (bought != 30 || Core.Trade.TradeRules.GoldOf(sim) >= gold || clicks > BuyGoal)
        {
            return $"clicks: buying 30 wood took {clicks} clicks (goal ≤ {BuyGoal}) and brought {bought}";
        }

        GD.Print($"Smoke clicks: buy 30 wood = {clicks} clicks (goal ≤ {BuyGoal}, was 5)");
        return null;
    }

    private static string? Run(Node owner, ulong seed, string folder, Func<SimulationHost, GameRoot, string?> body)
    {
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(ProjectSettings.GlobalizePath(folder)))
            {
                return "clicks: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "clicks: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return body(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
        }
    }

    // П. 10: a barracks, swords in the storage, eight builders; «Войско» proposes six, one press and one confirmation hire them.
    private static string? Hire(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new RevealAllCommand());
        sim.Step(2);
        if (!BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
        {
            return "clicks: no room for the campfire";
        }

        BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
        sim.Step();
        EntityId storage = BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy) ? BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
        EntityId barracks = BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int bx, out int by) ? BuildingRenderSmoke.PutFinished(sim, "barracks", bx, by, 0, []) : EntityId.None;
        sim.Step();
        if (storage == EntityId.None || barracks == EntityId.None || !world.Inventories.Has(storage) && !GiveStock(sim, storage))
        {
            return "clicks: no storage or barracks";
        }

        string sword = sim.Content.Combat.SoldierRules.WeaponFor("guard") ?? string.Empty;
        if (!PacifyScenario.Stock(sim, sword, 10))
        {
            return $"clicks: the storage took no swords ('{sword}')";
        }

        for (int i = 0; i < 8; i++)
        {
            host.Send(new SpawnResidentCommand("builder"));
        }

        sim.Step(3);
        if (root.Army is not { } army)
        {
            return "clicks: no window «Войско»";
        }

        army.Open(); // the key V: no click
        int clicks = 0;
        if (KitIds.Find<KitButton>(root, "ArmyHire") is not { Disabled: false } hire || army.Recruits.Count < 6)
        {
            return $"clicks: «Нанять» proposes {army.Recruits.Count} residents (shut: '{army.HireButton.Reason}')";
        }

        int before = Core.Economy.FoodSupply.Soldiers(sim);
        Press(hire, ref clicks);
        Confirm(army.LastQuestion, ref clicks);
        PacifyScenario.StepUntil(sim, () => Core.Economy.FoodSupply.Soldiers(sim) >= before + 6, 6000);
        int hired = Core.Economy.FoodSupply.Soldiers(sim) - before;
        if (hired < 6 || clicks > HireGoal)
        {
            return $"clicks: hiring six soldiers took {clicks} clicks (goal ≤ {HireGoal}) and hired {hired}";
        }

        GD.Print($"Smoke clicks: hire 6 soldiers = {clicks} clicks (goal ≤ {HireGoal}, was 31)");
        return null;
    }

    // Пп. 11, 13, 16, 17: «Собрать войско» → «Выступить» → «Штурм!» without a squad order, then «Отступить» with its price, then «В город».
    private static string? Storm(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (PacifyScenario.BuildTown(host) is { } town)
        {
            return "clicks: " + town;
        }

        if (root.Army is not { } army)
        {
            return "clicks: no window «Войско»";
        }

        army.Open(); // the key V: no click
        int clicks = 0;
        if (KitIds.Find<KitButton>(root, "ArmyMuster") is not { Disabled: false } muster)
        {
            return $"clicks: «Собрать войско» is missing or shut ('{army.MusterButton.Reason}')";
        }

        Press(muster, ref clicks);
        if (root.Minimap?.Window?.Card is not { Visible: true, Settlement: not 0 } card || KitIds.Find<KitButton>(root, "TargetGo") is not { Disabled: false } go)
        {
            return $"clicks: «Собрать войско» opened no target card with «Выступить» ('{root.Minimap?.Window?.Card.StatusText}')";
        }

        int target = card.Settlement;
        Press(go, ref clicks);
        Confirm(card.LastQuestion, ref clicks);
        if (Foreign(sim) is { } foreign)
        {
            return "clicks: the short way sent " + foreign;
        }

        if (!PacifyScenario.StepUntil(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp && p.Target == target, 15000))
        {
            return "clicks: the campaign did not pitch its camp";
        }

        root.UpdateBattleMode(0.016);
        if (root.BattleTheatre is not { Kind: BattleKind.Assault } theatre || KitIds.Find<KitButton>(root, "BattleStorm") is not { Disabled: false } storm)
        {
            return $"clicks: the field camp opened no battle mode with «Штурм!» ({root.InputState.Mode}, {root.BattleTheatre?.Kind})";
        }

        Press(storm, ref clicks);
        if (Foreign(sim) is { } sent)
        {
            return "clicks: «Штурм!» sent " + sent;
        }

        PacifyScenario.StepUntil(sim, () => theatre.Phase == BattlePhase.Assault, 200);
        if (theatre.Phase != BattlePhase.Assault || clicks > StormGoal || world.Combat.Squads.Any(s => s.Faction == FactionIds.Player && s.Order.Kind != Core.Combat.SquadOrderKind.None))
        {
            return $"clicks: «собрать, цель, штурм» took {clicks} clicks (goal ≤ {StormGoal}), the theatre is at {theatre.Phase}";
        }

        int storming = clicks;
        sim.Step(100);
        root.UpdateBattleMode(0.2);
        int retreat = 0;
        if (KitIds.Find<KitButton>(root, "BattleRetreat") is not { Visible: true, Disabled: false } horn || root.BattleHud is not { } hud)
        {
            return "clicks: no «Отступить» in the storm";
        }

        Press(horn, ref retreat);

        // Q15: the battle HUD asks on a card of its own over the field, not in the system dialog.
        if (hud.LastQuestion is { } question)
        {
            retreat++;
            question.Answer(true);
        }
        if (!PacifyScenario.StepUntil(sim, () => !CampaignRules.TryGet(world, out PartyRecord p) || p.Phase == CampaignPhase.Withdraw, 300) || retreat != 2)
        {
            return $"clicks: «Отступить» took {retreat} clicks and the army did not withdraw";
        }

        PacifyScenario.StepUntil(sim, () => BattleModeRules.Ended(world, theatre), 30000);
        root.UpdateBattleMode(0.016);
        int back = 0;
        if (root.BattleResult is not { Visible: true } || KitIds.Find<KitButton>(root, "BattleToCity") is not { } city)
        {
            return $"clicks: the storm ended without the card «Итог боя» (ended {BattleModeRules.Ended(world, theatre)})";
        }

        Press(city, ref back);
        if (root.InputState.Mode != InputMode.Hero || back != 1)
        {
            return $"clicks: «В город» left the mode {root.InputState.Mode}";
        }

        GD.Print($"Smoke clicks: muster, target, storm = {storming} (goal ≤ {StormGoal}, no squad order); retreat = {retreat} (goal 2); back to the city = {back} (goal 1)");
        return null;
    }

    // A press of a Kit button by its id, counted.
    private static void Press(BaseButton button, ref int clicks)
    {
        clicks++;
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    // A confirmation asked after a press («назад нельзя», the price), counted when there is one.
    private static void Confirm(ConfirmationDialog? question, ref int clicks)
    {
        if (question is not null && GodotObject.IsInstanceValid(question))
        {
            clicks++;
            question.EmitSignal(AcceptDialog.SignalName.Confirmed);
            question.Hide(); // as the button «OK» does: the exclusive dialog lets the next one open
        }
    }

    // The queued commands that are no campaign's (a squad or a fighter ordered): the short way must not need them.
    private static string? Foreign(CoreSimulation sim)
    {
        List<string> kinds = [.. sim.PendingCommands.Select(p => p.Command.Kind).Where(k => k is not (CampaignSetCommand.KindName or CampaignOrderCommand.KindName))];
        return kinds.Count == 0 ? null : string.Join(", ", kinds);
    }

    // A storage the smoke put has no stock until Core gives it one; give it one as the construction would.
    private static bool GiveStock(CoreSimulation sim, EntityId storage)
    {
        GameWorld world = sim.World!;
        int stacks = Core.Buildings.Construction.LevelOf(sim.Content, world.Buildings.Get(storage)).Storage;
        world.Inventories.Add(storage, new Core.Heroes.Inventory(new Core.Heroes.ItemSlot[stacks], []));
        return true;
    }
}
