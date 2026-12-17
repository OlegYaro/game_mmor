using System.Globalization;
using Core.Combat;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The drawing of one squad's banner (UI v2 wave 3, FINAL-SPEC §5.3, mockup 01): 48 high on the HUD's surface with its edge, a flag
/// 22 × 32 in the squad's colour with the number on it, «Отряд 1» (14 / 600) and the fighters' count over the squad's health as a
/// bar of 4, the key in a cap on the right. Selected whole: the accent's tint and ring; in part: a dot in the top right corner.
/// Never takes the pointer (its button does).
/// </summary>
public partial class SquadBanner : Control
{
    private readonly int _number;
    private readonly int _size;
    private readonly SquadPresence _presence;
    private readonly float _health;
    private readonly int _start;
    private readonly int _stars;
    private readonly string _icon;
    private readonly bool _bannerLost;
    private readonly KeyCap _cap;

    /// <summary>
    /// The banner of squad <paramref name="number"/> with <paramref name="size"/> fighters at <paramref name="health"/> (0..1); step 4 wave 4.6:
    /// «Полк N» with its <paramref name="stars"/> and the fighters over the <paramref name="start"/> it had (0: the count alone); wave 4.18
    /// (A3-28): the mark of its title (<paramref name="icon"/>, see <see cref="RegimentMark"/>) on the flag, and a lost banner shown as a bare,
    /// torn pole.
    /// </summary>
    public SquadBanner(int number, int size, SquadPresence presence, float health, int start = 0, int stars = 0, string icon = "", bool bannerLost = false)
    {
        _number = number;
        _size = size;
        _presence = presence;
        _health = Math.Clamp(health, 0, 1);
        _start = start;
        _stars = Math.Clamp(stars, 0, 3);
        _icon = icon ?? string.Empty;
        _bannerLost = bannerLost;
        MouseFilter = MouseFilterEnum.Ignore;
        _cap = new KeyCap("Key", number.ToString(CultureInfo.InvariantCulture));
        AddChild(_cap);
        Resized += Lay;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public SquadBanner()
        : this(1, 0, SquadPresence.None, 0)
    {
    }

    private static float FlagWidth => Tok.SpaceXl - 2;

    private static float ColumnWidth => Tok.CardWidth - Tok.SpaceXl;

    public override Vector2 _GetMinimumSize() =>
        new(Tok.SpaceS + FlagWidth + Tok.SpaceS + ColumnWidth + Tok.SpaceS + Tok.KeyCapSize + Tok.SpaceS, Tok.IconL);

    private void Lay()
    {
        Vector2 cap = _cap.GetCombinedMinimumSize();
        _cap.Size = cap;
        _cap.Position = new Vector2(Size.X - Tok.SpaceS - cap.X, Size.Y - Tok.SpaceS - cap.Y);
    }

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        float radius = Tok.Grid;
        bool whole = _presence == SquadPresence.Full;
        HudDraw.Gradient(this, box, HudDraw.Hud.Bg, HudDraw.Hud.BgEnd, radius);
        if (whole)
        {
            HudDraw.Round(this, box, HudDraw.Hud.AccentTint, radius);
        }

        HudDraw.Ring(this, box, whole ? HudDraw.Hud.Accent : HudDraw.Hud.Edge, radius);

        // The flag: the squad's colour, a swallowtail at the bottom, the number on it.
        Color colour = Tok.Squad(_number);
        float fx = Tok.SpaceS;
        float fy = (Size.Y - Tok.IconM) / 2;
        float fw = FlagWidth;
        float fh = Tok.IconM;
        Font? strong = UiTheme.FontOf(Tok.Strong);
        Font? caption = UiTheme.FontOf(Tok.Caption);
        if (_bannerLost)
        {
            // Step 4 wave 4.18 (A3-28): the banner was lost — a bare pole with a torn rag, greyed.
            Color rag = colour.Lerp(HudDraw.Hud.Muted, 0.7f);
            DrawLine(new Vector2(fx + 2, fy), new Vector2(fx + 2, fy + fh), HudDraw.Hud.Muted, 2f, antialiased: true);
            Vector2[] torn = [new(fx + 3, fy), new(fx + fw - 4, fy + 2), new(fx + fw - 8, fy + 6), new(fx + fw - 3, fy + 10), new(fx + 3, fy + 12)];
            DrawPolygon(torn, [rag, rag, rag.Darkened(0.3f), rag.Darkened(0.3f), rag.Darkened(0.4f)]);
        }
        else
        {
            Vector2[] flag =
            [
                new(fx, fy), new(fx + fw, fy), new(fx + fw, fy + fh), new(fx + (fw / 2), fy + fh - Tok.SpaceS), new(fx, fy + fh),
            ];
            Color[] shade = [colour, colour, colour.Darkened(0.45f), colour.Darkened(0.3f), colour.Darkened(0.45f)];
            DrawPolygon(flag, shade);
            DrawPolyline([.. flag, flag[0]], HudDraw.Hud.BadgeRing, 1f, antialiased: true);
            if (_icon.Length > 0)
            {
                // The title's mark over the upper half, the number under it.
                RegimentMark.Draw(this, _icon, new Rect2(fx + 3, fy + 2, fw - 6, (fh / 2) - 2), HudDraw.Hud.BadgeRing);
                if (strong is not null)
                {
                    HudDraw.CenteredText(this, strong, Tok.Caption.Size - 2, _number.ToString(CultureInfo.InvariantCulture),
                        new Rect2(fx, fy + (fh / 2) - 1, fw, (fh / 2) - Tok.SpaceS), HudDraw.Hud.BadgeRing);
                }
            }
            else if (strong is not null)
            {
                HudDraw.CenteredText(this, strong, Tok.Caption.Size, _number.ToString(CultureInfo.InvariantCulture),
                    new Rect2(fx, fy + 2, fw, fh - Tok.SpaceS - 2), HudDraw.Hud.BadgeRing);
            }
        }

        // The name and the count over the health bar.
        float x = fx + fw + Tok.SpaceS;
        float right = x + ColumnWidth;
        float top = Size.Y / 2 - (Tok.SpaceXs + 2);
        string name = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_name"), _number);
        HudDraw.Text(this, strong, Tok.Caption.Size, name, x, top, HudDraw.Hud.Text);
        if (_stars > 0)
        {
            // Step 4 wave 4.6 (A3-28): the regiment's stars, gold, after its name.
            string stars = StarsText(_stars);
            HudDraw.Text(this, strong, Tok.Caption.Size, stars, x + HudDraw.Width(strong, Tok.Caption.Size, name + " "), top, HudDraw.Hud.Warn);
        }

        string count = _start > 0
            ? string.Format(CultureInfo.InvariantCulture, Tr("ui.squad.regiment_count"), _size, _start)
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_badge_count"), _size);
        HudDraw.Text(this, caption, Tok.Caption.Size, count, right - HudDraw.Width(caption, Tok.Caption.Size, count), top, HudDraw.Hud.Muted);
        var well = new Rect2(x, (Size.Y / 2) + Tok.SpaceS, ColumnWidth, Tok.SpaceXs);
        HudDraw.Round(this, well, HudDraw.Hud.Well, 2);
        Color bar = _health < 0.35f ? HudDraw.Hud.Bad : _health < 0.7f ? HudDraw.Hud.Warn : HudDraw.Hud.Good;
        HudDraw.Round(this, well with { Size = new Vector2(ColumnWidth * _health, Tok.SpaceXs) }, bar, 2);
        if (_presence == SquadPresence.Partial)
        {
            DrawCircle(new Vector2(Size.X - Tok.SpaceS, Tok.SpaceS), 3f, HudDraw.Hud.AccentLight);
        }
    }

    /// <summary>The stars of a regiment as text («★★»), empty for none.</summary>
    public static string StarsText(int stars) => new('★', Math.Clamp(stars, 0, 3));
}
