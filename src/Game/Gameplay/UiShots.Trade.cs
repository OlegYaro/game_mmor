using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 wave 5-B screenshots (<c>UI_SHOTS_SCENE=trade</c>, B7 and B12): the Trade window on the Kit (the goods list, the deal block
/// on the chosen row, thirty wood bought and "To the norm", the Specialists tab) and the Factions window as cards (the relation, what is
/// known of the strength, what the stance gives, and the Great Horde of an orc chief with its readiness bar). Not a test: the pictures are
/// looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunTradeAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            Setup();
            Give("gold", 400);
            _host.Send(new DevCaravanCommand());
            sim.Step(2);
            for (int i = 0; i < 300 && _root.Director is { } director && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(1);
            _root.Director?.Letter.Close(); // the merchant's letter is shown by the wave 2 shots
            _root.Director?.Herald.Clear();
            TradePane trade = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow").Trade;
            trade.Open();
            trade.Pick("wood");
            await Frames(4);
            await Shot("w5b_01_trade_goods");

            // Thirty wood: the window, the row, the button.
            trade.ChooseQuantity(30);
            await Frames(4);
            await Shot("w5b_02_trade_thirty_wood");
            trade.BuyButton("wood")?.EmitSignal(Godot.BaseButton.SignalName.Pressed);
            sim.Step();
            trade.Refresh();
            await Frames(4);
            await Shot("w5b_03_trade_after_buying");

            // "To the norm" on a good the stock limit holds: the button says how many and what they cost.
            trade.Pick("wood");
            await Frames(4);
            await Shot("w5b_04_trade_to_the_norm");

            _root.GetNode<StorageWindow>("Ui/Root/StorageWindow").ShowTab(StorageWindow.MastersTab);
            await Frames(4);
            await Shot("w5b_05_trade_specialists");
            _root.GetNode<StorageWindow>("Ui/Root/StorageWindow").ShowTab(StorageWindow.StockTab);
            trade.Close();

            await FactionsCardsAsync(sim);
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS trade: " + e);
        }
    }

    // The factions window as cards: the orcs with a counted camp and a declared Horde, then the humans.
    private async Task FactionsCardsAsync(CoreSimulation sim)
    {
        GameWorld world = sim.World!;
        FactionsPane factions = _root.Factions!;
        FactionIds.TryOfRace(sim.Content, "orc", out byte orc);
        FactionIds.TryOfRace(sim.Content, "human", out byte human);
        factions.Open();
        factions.Select(human);
        await Frames(6);
        await Shot("w5b_06_factions_humans");

        SettlementRecord stronghold = world.Factions.Settlements.Where(s => s.Faction == orc).OrderBy(s => s.Id).FirstOrDefault();
        if (stronghold.Id == 0)
        {
            GD.PushError("UI_SHOTS trade: no orc camp on the map");
            return;
        }

        // What a scout counted at the camp, then the Horde of its chief, declared a day ago, marching in three days.
        IReadOnlyList<IntelRecordDto> known = world.Factions.Intel.Write(sim.Content) ?? [];
        string? intelProblem = IntelState.Read(sim, [.. known.Where(r => r.Observer != FactionIds.Player || r.Settlement != stronghold.Id)
            .Append(new IntelRecordDto(FactionIds.Player, stronghold.Id, sim.Tick, 6, 10, 2, 0, 0, 0, false, [], 0, sim.Tick))
            .OrderBy(r => r.Observer).ThenBy(r => r.Settlement)]);
        GD.Print($"UI_SHOTS trade: intel {intelProblem ?? "counted"}");
        long day = sim.Calendar.TicksPerDay;
        string? problem = HordeState.Read(sim, new HordeDto("declared", stronghold.Faction, stronghold.Id, sim.Tick, sim.Tick + (3 * day), 0, 0, FactionTable.Never,
            FactionTable.Never, 0, 0));
        GD.Print($"UI_SHOTS trade: horde {problem ?? "declared"}");
        sim.Step((int)(day / 2));
        factions.Select(orc);
        await Frames(6);
        await Shot("w5b_07_factions_orcs_horde");
        GD.Print($"UI_SHOTS trade: horde line '{factions.HordeText}', strength '{factions.RowText(orc - 1)}'");
        factions.Close();
    }
}
