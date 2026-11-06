using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Smoke;

/// <summary>A Kit window of class M with two tabs and a line in its body, for <see cref="KitSmoke"/> (F10 is no key of the game).</summary>
public partial class SmokeKitWindow : KitWindow
{
    protected override Key ToggleKey => Key.F10;

    protected override string TitleKey => "ui.settings.title";

    protected override WindowClass Class => WindowClass.M;

    protected override IReadOnlyList<string> TabKeys => ["ui.settings.language", "ui.settings.volume"];

    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        ArgumentNullException.ThrowIfNull(body);
        body.AddChild(UiTheme.Label("ui.kit.empty"));
    }

    protected override void Update(SimulationHost host)
    {
    }
}
