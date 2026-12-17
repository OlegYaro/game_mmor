using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Card;

/// <summary>
/// A small panel that opens next to a button inside a card or a window (CONTROLS §3: «всплывашка-последствия рядом с кнопкой»): the
/// «⋯» menu of the building card, the question before a demolition, a trade change or a recruit, with the consequences as chips and
/// one red button for the dangerous answer. It is a child of the panel it serves (so it takes the interface scale), opens above or
/// below its anchor inside the canvas, and closes on a click outside, Esc, or when its owner hides.
/// </summary>
public partial class CardPopup : PanelContainer
{
    private VBoxContainer _box = null!;
    private Control? _anchor;

    /// <summary>The question asked last (smoke tests read it), or empty.</summary>
    public string Question { get; private set; } = string.Empty;

    /// <summary>The «yes» button of the question shown, or null.</summary>
    public KitButton? Yes { get; private set; }

    /// <summary>The «no» button of the question shown, or null.</summary>
    public KitButton? No { get; private set; }

    /// <summary>The content of a menu (the owner fills it once).</summary>
    public VBoxContainer Box => _box;

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        ThemeTypeVariation = UiTheme.AlertPanel;
        _box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(_box);
    }

    /// <summary>Shows the popup by <paramref name="anchor"/> with its present content.</summary>
    public void Open(Control anchor)
    {
        _anchor = anchor;
        Visible = true;
        ResetSize();
        Callable.From(Place).CallDeferred();
    }

    /// <summary>
    /// Asks <paramref name="question"/> by <paramref name="anchor"/>: the consequences <paramref name="chips"/> under it, then
    /// «<paramref name="yesText"/>» (red when <paramref name="danger"/>) and «Отмена»; <paramref name="onYes"/> runs on yes.
    /// </summary>
    public void Ask(Control anchor, string question, IReadOnlyList<string> chips, string yesText, bool danger, Action onYes)
    {
        ArgumentNullException.ThrowIfNull(onYes);
        Clear();
        Question = question;
        Label text = UiTheme.Label(question, UiTheme.Strong);
        text.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(Tok.TooltipWidth, 0);
        _box.AddChild(text);
        if (chips.Count > 0)
        {
            var flow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
            foreach (string chip in chips)
            {
                var line = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.InsetPanel };
                Label label = UiTheme.Label(chip, danger ? UiTheme.BadText : UiTheme.Muted);
                label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
                line.AddChild(label);
                flow.AddChild(line);
            }

            _box.AddChild(flow);
        }

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        No = new KitButton("PopupNo", ButtonKind.Secondary, "ui.confirm.cancel");
        No.Pressed += Close;
        Yes = new KitButton("PopupYes", danger ? ButtonKind.Danger : ButtonKind.Primary, yesText);
        Yes.Pressed += () =>
        {
            Close();
            onYes();
        };
        row.AddChild(No);
        row.AddChild(Yes);
        _box.AddChild(row);
        Open(anchor);
    }

    /// <summary>Hides the popup.</summary>
    public void Close()
    {
        Visible = false;
        _anchor = null;
    }

    /// <summary>Empties the popup (a question's content goes; a menu filled by its owner is not cleared by <see cref="Close"/>).</summary>
    public void Clear()
    {
        foreach (Node child in _box.GetChildren())
        {
            _box.RemoveChild(child);
            child.QueueFree();
        }

        Yes = null;
        No = null;
        Question = string.Empty;
    }

    // The owner hid (its window closed, a load or a new game closed it): the question goes with it, so its «yes» never runs later on
    // the entities of another moment or another game, and a hidden popup does not take the next Esc.
    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged && Visible && !IsVisibleInTree())
        {
            Close();
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsVisibleInTree())
        {
            return;
        }

        if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventMouseButton { Pressed: true } click && !GetGlobalRect().HasPoint(click.Position)
            && (_anchor is null || !_anchor.GetGlobalRect().HasPoint(click.Position)))
        {
            // A click outside closes it and goes on to whatever is under the pointer.
            Close();
        }
    }

    // Above the anchor, its right edge on the anchor's, kept inside the parent's canvas; below it when there is no room above.
    private void Place()
    {
        if (_anchor is null || GetParent() is not Control parent || !Visible)
        {
            return;
        }

        ResetSize();
        Transform2D toGlobal = parent.GetGlobalTransform();
        Transform2D toParent = toGlobal.AffineInverse();
        Rect2 anchor = _anchor.GetGlobalRect();
        Vector2 topLeft = toParent * anchor.Position;
        Vector2 bottomRight = toParent * anchor.End;
        float x = bottomRight.X - Size.X;
        float y = topLeft.Y - Size.Y - Tok.SpaceXs;

        // No room above (under the top bar): below the anchor.
        if ((toGlobal * new Vector2(x, y)).Y < Tok.TopBarHeight * toGlobal.Scale.Y)
        {
            y = bottomRight.Y + Tok.SpaceXs;
        }

        // Not past the canvas's left edge.
        float left = (toParent * Vector2.Zero).X;
        Position = new Vector2(Math.Max(left + Tok.SpaceS, x), y);
    }
}
