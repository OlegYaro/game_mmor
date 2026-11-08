using Core.Battle;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;

namespace Game.Ui.Battle;

/// <summary>
/// «К обороне» for the raid block (iteration 2, Б22 part 1, 03_combat_design §17.2, the command <c>battle_prepare</c>): shown only while
/// the city's defence is in its threat (the messenger's letter came, the raid has not reached its deployment); a press sends
/// <see cref="PrepareBattleCommand"/>, so the villagers take shelter now and the battle mode opens with the deployment. The raid block
/// places it next to its militia button and gives it the host through <see cref="HostSource"/>.
/// </summary>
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

    /// <summary>True when the button should show in <paramref name="sim"/>: the city's defence is in its threat.</summary>
    public static bool Offered(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && BattleRules.CityTheatre(world) is { Phase: BattlePhase.Threat };
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Shows or hides the button by the defence's phase (every frame; smoke tests call it directly).</summary>
    public void Refresh() => Visible = HostSource?.Invoke() is { IsRunning: true } host && Offered(host.Simulation);

    /// <summary>Sends «К обороне» (smoke tests press it).</summary>
    public void Press()
    {
        if (HostSource?.Invoke() is { IsRunning: true } host && Offered(host.Simulation))
        {
            host.Send(new PrepareBattleCommand());
        }
    }
}
