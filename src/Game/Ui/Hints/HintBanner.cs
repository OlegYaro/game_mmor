using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Hints;

/// <summary>
/// The newcomer's hint of the first raid (В16): one Kit notice at the top of the battle mode that the player can click away and that
/// fades by itself. <see cref="ShowFor"/> is called when the battle mode enters a phase (threat, deployment, battle, result); the
/// choice is <see cref="HintPicker"/>'s, and a hint is remembered as shown the moment it appears, so it never comes twice.
/// </summary>
public partial class HintBanner : Control
{
    private readonly CenterContainer _row;
    private Notice? _notice;
    private Tween? _fade;

    /// <summary>Id of the notice on screen, or empty.</summary>
    public string ShownId { get; private set; } = string.Empty;

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public HintBanner()
    {
        Name = "HintBanner";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopWide);
        OffsetTop = Tok.SpaceL;
        _row = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _row.SetAnchorsPreset(LayoutPreset.TopWide);
        AddChild(_row);
    }

    /// <summary>Shows the hint of <paramref name="phase"/> if the player is due one. Returns true when a hint appeared.</summary>
    public bool ShowFor(HintPhase phase)
    {
        Clear();
        HintEntry? hint = HintPicker.Pick(HintStore.File, phase, HintStore.State);
        if (hint is null)
        {
            return false;
        }

        _notice = new Notice("Hint_" + hint.Id, NoticeLevel.Important, Tr(hint.Key), IconTextures.State("alert"))
        {
            MouseFilter = MouseFilterEnum.Stop,
            TooltipText = Tr(hint.Key),
        };
        _notice.GuiInput += OnNoticeInput;
        _row.AddChild(_notice);
        ShownId = hint.Id;
        HintStore.MarkShown(hint.Id);
        _fade = CreateTween();
        _fade.TweenInterval(HintStore.File.Seconds);
        _fade.TweenCallback(Callable.From(Clear));
        return true;
    }

    /// <summary>Takes the hint off the screen.</summary>
    public void Clear()
    {
        _fade?.Kill();
        _fade = null;
        _notice?.QueueFree();
        _notice = null;
        ShownId = string.Empty;
    }

    private void OnNoticeInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true })
        {
            Clear();
        }
    }
}
