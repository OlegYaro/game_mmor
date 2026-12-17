using Core.Battle;
using Core.Sim;
using Game.Battle;
using Game.Sim;
using Game.Ui.Kit;

namespace Game.Ui.Battle;

/// <summary>
/// «К обороне» for the raid block (iteration 2, Б22 part 1, 03_combat_design §17.2, the command <c>battle_prepare</c>): shown only while
/// the city's defence is in its threat (the messenger's letter came, the raid has not reached its deployment); a press sends
/// <see cref="PrepareBattleCommand"/>, so the villagers take shelter now and the battle mode opens with the deployment. The raid block
/// places it next to its militia button and gives it the host through <see cref="HostSource"/>.
/// </summary>
/// <remarks>
/// Step 4, wave 4.3 (CUT-20, Р15): against a small raid the button is «К бою» from the threat to the end of the fight: a press expands the small raid into
/// the battle mode (a switch of the game, no command: <see cref="ExpandRequested"/>), and in the threat it also sends «К обороне».
/// </remarks>
public partial class RaidBattleButton : KitButton
{
    /// <summary>The id of the button (smoke tests find it by it).</summary>
    public const string Id = "BattlePrepare";

    /// <summary>A hidden «К обороне» button.</summary>
    public RaidBattleButton()
        : base(Id, ButtonKind.Secondary, "ui.battle.prepare")
    {
        TooltipText = "ui.battle.prepare_tooltip";
        Visible = false;
        Pressed += Press;
    }

    /// <summary>Where the button finds the host it shows and sends through (null: none yet).</summary>
    public Func<SimulationHost?>? HostSource { get; set; }

    /// <summary>Step 4, wave 4.3: the id of the small theatre the player expanded already (none: <see cref="BattleSetup.None"/>).</summary>
    public Func<int>? ExpandedSource { get; set; }

    /// <summary>Step 4, wave 4.3: «К бою» pressed on a small raid — the id of its theatre (the game opens the battle mode with it).</summary>
    public event Action<int>? ExpandRequested;

    public override void _Process(double delta) => Refresh();

    /// <summary>Shows or hides the button by the defence's phase (every frame; smoke tests call it directly): <see cref="RaidButtonRules.ViewOf"/>.</summary>
    public void Refresh()
    {
        if (HostSource?.Invoke() is not { IsRunning: true } host || host.Simulation.World is null)
        {
            Visible = false;
            return;
        }

        RaidButtonView view = RaidButtonRules.ViewOf(host.Simulation, ExpandedSource?.Invoke() ?? BattleSetup.None);
        Visible = view.Visible;
        if (Text != view.TextKey)
        {
            Text = view.TextKey;
            TooltipText = view.TooltipKey;
        }
    }

    /// <summary>Sends «К обороне», or expands a small raid with «К бою» (smoke tests press it): <see cref="RaidButtonRules.Press"/>.</summary>
    public void Press()
    {
        if (HostSource?.Invoke() is not { IsRunning: true } host || host.Simulation.World is null)
        {
            return;
        }

        RaidButtonPress press = RaidButtonRules.Press(host.Simulation, ExpandedSource?.Invoke() ?? BattleSetup.None);
        if (press.Expand != BattleSetup.None)
        {
            ExpandRequested?.Invoke(press.Expand);
        }

        if (press.Prepare)
        {
            host.Send(new PrepareBattleCommand());
        }
    }
}
