using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// A key cap of the Kit (UI v2, FINAL-SPEC §5.4): the letter of a key in a small dark cap with a hairline and a bottom lip, drawn
/// in code from the HUD tokens (<c>colors.hud.key*</c>), so it is as crisp as the text beside it in both styles. At least
/// <c>size.keyCap</c> square (wider for a longer word), the letter in the key-cap type (12 / 600). <see cref="Lit"/> fills it with the
/// accent (the active hub). <see cref="Compact"/> is the dock's smaller cap (13 × 14).
/// </summary>
public partial class KeyCap : Control
{
    private string _key = string.Empty;
    private bool _lit;
    private bool _compact;

    /// <summary>A cap with <paramref name="key"/> and the id <paramref name="id"/>.</summary>
    public KeyCap(string id, string key, bool compact = false)
    {
        KitIds.Set(this, id);
        MouseFilter = MouseFilterEnum.Ignore;
        _compact = compact;
        Key = key;
        UiTheme.StyleChanged += OnStyleChanged;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public KeyCap()
        : this("KeyCap", string.Empty)
    {
    }

    /// <summary>The key shown («J», «Esc»).</summary>
    public string Key
    {
        get => _key;
        set
        {
            _key = value ?? string.Empty;
            UpdateMinimumSize();
            QueueRedraw();
        }
    }

    /// <summary>True: filled with the accent and the accent's ink (the key of the active hub).</summary>
    public bool Lit
    {
        get => _lit;
        set
        {
            if (_lit != value)
            {
                _lit = value;
                QueueRedraw();
            }
        }
    }

    /// <summary>True: the dock's cap, 13 × 14 (FINAL-SPEC §5.2).</summary>
    public bool Compact
    {
        get => _compact;
        set
        {
            _compact = value;
            UpdateMinimumSize();
            QueueRedraw();
        }
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= OnStyleChanged;

    public override Vector2 _GetMinimumSize()
    {
        int side = Tok.KeyCapSize;
        float height = _compact ? side - 2 : side;
        float width = _compact ? side - 3 : side;
        if (UiTheme.FontOf(Tok.KeyCap) is { } font && _key.Length > 0)
        {
            float text = font.GetStringSize(_key, HorizontalAlignment.Left, -1, FontSize).X + (2 * (_compact ? 2 : 3));
            width = Math.Max(width, MathF.Ceiling(text));
        }

        return new Vector2(width, height);
    }

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        if (_lit)
        {
            HudDraw.Gradient(this, box, HudDraw.Hud.AccentLight, HudDraw.Hud.Accent, radius: 2);
        }
        else
        {
            HudDraw.Round(this, box, HudDraw.Hud.KeyBg, radius: 2);
            HudDraw.Ring(this, box, HudDraw.Hud.KeyLine, radius: 2);

            // The bottom lip: one more hairline inside the bottom edge.
            DrawLine(new Vector2(box.Position.X + 2, box.End.Y - 1.5f), new Vector2(box.End.X - 2, box.End.Y - 1.5f), HudDraw.Hud.KeyLine, 1f);
        }

        if (_key.Length == 0 || UiTheme.FontOf(Tok.KeyCap) is not { } font)
        {
            return;
        }

        Color ink = _lit ? HudDraw.Hud.AccentInk : HudDraw.Hud.KeyText;
        HudDraw.CenteredText(this, font, FontSize, _key, box, ink);
    }

    private int FontSize => _compact ? Tok.KeyCap.Size - 1 : Tok.KeyCap.Size;

    private void OnStyleChanged()
    {
        UpdateMinimumSize();
        QueueRedraw();
    }
}
