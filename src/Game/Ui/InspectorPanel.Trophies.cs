using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Heroes;
using Core.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The hall of trophies of <see cref="InspectorPanel"/> (concept rework step 4, wave 4.18, A3-30): on the town hall of the player, the banners
/// taken (drawn on its wall) and, line by line, what they give — the camps' banners and the morale, the chiefs' banners and the levels, the engines
/// of the arsenal, the technologies of the masters. It reads Core (<see cref="WarTrophyRules"/>) and decides nothing.
/// </summary>
public partial class InspectorPanel
{
    private VBoxContainer _trophies = null!;
    private TrophyWall _trophyWall = null!;
    private Label _trophyText = null!;

    /// <summary>The lines of the hall of trophies shown now, or empty (smoke tests and the screenshots).</summary>
    public string TrophyText => _trophies.Visible ? _trophyText.Text : string.Empty;

    private VBoxContainer BuildTrophies()
    {
        _trophies = new VBoxContainer { Name = "Trophies", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        _trophies.AddChild(new KitHeader("TrophyHall", "ui.trophy.hall"));
        _trophyWall = new TrophyWall { Name = "TrophyWall", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _trophies.AddChild(_trophyWall);
        _trophyText = Wrapped(small: true);
        _trophyText.Name = "TrophyLines";
        _trophyText.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _trophies.AddChild(_trophyText);
        return _trophies;
    }

    private void ShowTrophies(Simulation sim, BuildingDef def, Building building, bool own)
    {
        _trophies.Visible = own && building.State == BuildingState.Active && Construction.IsCenter(def) && WarTrophyRules.Rules(sim) is not null && sim.World is not null;
        if (!_trophies.Visible)
        {
            return;
        }

        ChiefState chief = sim.World!.Chief;
        WarTrophiesDef rules = WarTrophyRules.Rules(sim)!;
        _trophyWall.Show(sim, chief);
        _trophyText.Text = Lines(sim, chief, rules, key => Tr(key));
    }

    /// <summary>The hall's lines in words (<paramref name="tr"/> translates a key); the empty hall says where trophies come from.</summary>
    public static string Lines(Simulation sim, ChiefState chief, WarTrophiesDef rules, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(chief);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tr);
        if (!chief.HasTrophies)
        {
            return tr("ui.trophy.empty");
        }

        var text = new StringBuilder();
        void Line(string key, params object[] args)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(string.Format(CultureInfo.InvariantCulture, tr(key), args));
        }

        if (chief.CampBanners.Count > 0)
        {
            Line("ui.trophy.camp_banners", chief.CampBanners.Count, WarTrophyRules.MoralePermille(sim) / 10, rules.CampBannerMoraleMaxPermille / 10);
        }

        if (chief.ChiefBanners > 0)
        {
            Line("ui.trophy.chief_banners", chief.ChiefBanners, WarTrophyRules.LevelBonus(sim));
        }

        foreach (IGrouping<DefId, DefId> engine in chief.FreeEngines.GroupBy(e => e))
        {
            Line("ui.trophy.engine", tr("unit." + sim.Content.Get(engine.Key).Id + ".name"), engine.Count());
        }

        foreach (string tech in chief.Techs)
        {
            Line("ui.trophy.tech", tr("ui.trophy.tech." + tech), tr("ui.trophy.tech." + tech + ".tip"));
        }

        return text.ToString();
    }
}

/// <summary>
/// The wall of the hall of trophies (step 4, wave 4.18): the camps' banners in the colours of their clans and the chiefs' greater banners with a
/// crown, side by side; an empty wall shows its bare hooks.
/// </summary>
public partial class TrophyWall : Control
{
    private readonly List<(Color Colour, bool Chief)> _banners = [];

    /// <summary>Sets the banners of <paramref name="chief"/> (the camps' clans looked up in <paramref name="sim"/>).</summary>
    public void Show(Simulation sim, ChiefState chief)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(chief);
        _banners.Clear();
        for (int i = 0; i < chief.ChiefBanners; i++)
        {
            _banners.Add((HudDraw.Hud.Warn, true));
        }

        foreach (int camp in chief.CampBanners)
        {
            byte faction = Core.Factions.StrategicSettlements.TryGet(sim.World!, camp, out Core.Factions.SettlementRecord s) ? s.Faction : (byte)0;
            _banners.Add((Tok.Squad(1 + (faction % 6)), false));
        }

        QueueRedraw();
    }

    public override Vector2 _GetMinimumSize() => new(Tok.CardWidth - Tok.SpaceXl, Tok.IconL + Tok.SpaceS);

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        HudDraw.Round(this, box, HudDraw.Hud.Well, Tok.Grid);
        float beam = Tok.SpaceS;
        DrawLine(new Vector2(Tok.SpaceS, beam), new Vector2(Size.X - Tok.SpaceS, beam), HudDraw.Hud.Edge, 2f);
        float step = Tok.SpaceXl;
        int room = Math.Max(1, (int)((Size.X - Tok.SpaceS) / step));
        if (_banners.Count == 0)
        {
            for (int i = 0; i < Math.Min(room, 5); i++)
            {
                DrawCircle(new Vector2(Tok.SpaceM + (i * step) + (step / 2), beam + 3), 2f, HudDraw.Hud.Muted);
            }

            return;
        }

        for (int i = 0; i < Math.Min(room, _banners.Count); i++)
        {
            (Color colour, bool chief) = _banners[i];
            float x = Tok.SpaceS + (i * step) + 4;
            float w = step - 8;
            float h = chief ? Size.Y - beam - 4 : (Size.Y - beam) * 0.75f;
            Vector2[] flag = [new(x, beam), new(x + w, beam), new(x + w, beam + h), new(x + (w / 2), beam + h - 5), new(x, beam + h)];
            DrawPolygon(flag, [colour, colour, colour.Darkened(0.4f), colour.Darkened(0.25f), colour.Darkened(0.4f)]);
            DrawPolyline([.. flag, flag[0]], HudDraw.Hud.BadgeRing, 1f, antialiased: true);
            if (chief)
            {
                RegimentMark.Draw(this, "crown", new Rect2(x + 3, beam + 4, w - 6, w - 6), HudDraw.Hud.BadgeRing);
            }
        }
    }
}
