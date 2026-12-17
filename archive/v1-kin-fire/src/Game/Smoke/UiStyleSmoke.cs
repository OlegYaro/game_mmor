using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Smoke;

/// <summary>
/// One interface style (ADR 0041): with a window open, the windows' and the HUD's themes are «Хрусталь» — their frames cut from its
/// atlas, the window's text in its ink, the HUD's text in its bar colours, every layer under its root — and the paper is
/// «Пергамент»: its theme's frames come from the other atlas and carry its dark ink, and a sheet of the Kit wears that theme (a
/// letter's is checked by <see cref="CinemaSmoke"/>). The settings file keeps no style. Returns null when everything passed,
/// otherwise the reason.
/// </summary>
public static class UiStyleSmoke
{
    private const string SettingsPath = "user://settings.cfg";

    /// <summary>Runs the checks on the game scene <paramref name="root"/>.</summary>
    public static string? Check(GameRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Theme shared = UiTheme.Shared;
        Theme hud = UiTheme.Hud;
        var storage = root.UiRoot.GetNode<StorageWindow>("StorageWindow");
        storage.Open();
        try
        {
            if (root.UiRoot.Theme != shared)
            {
                return "ui style: the interface root does not wear the windows' theme";
            }

            if (shared.GetStylebox("panel", "PanelContainer") is not StyleBoxTexture panel || panel.Texture != UiTheme.Atlas
                || hud.GetStylebox("panel", UiTheme.HudPanel) is not StyleBoxTexture bar || bar.Texture != UiTheme.Atlas)
            {
                return "ui style: a frame of the windows or of the HUD is not cut from the atlas of «Хрусталь»";
            }

            if (shared.GetColor("font_color", "Label") != Tok.TextMain || hud.GetColor("font_color", "Label") != Tok.HudText
                || shared.GetFontSize("font_size", UiTheme.WindowTitle) != Tok.Title.Size)
            {
                return "ui style: the text of the windows or of the HUD did not take the tokens of «Хрусталь»";
            }

            if (FirstPlainLabel(storage) is { } label && label.GetThemeColor("font_color") != Tok.TextMain)
            {
                return $"ui style: {label.GetPath()} in the open window is not in the ink of «Хрусталь»";
            }

            if (root.Hud.Theme != hud || FirstPlainLabel(root.Hud) is { } hudLabel && hudLabel.GetThemeColor("font_color") != Tok.HudText)
            {
                return "ui style: the HUD does not wear the HUD's theme";
            }

            if (UiTheme.Piece("cursor_arrow") is null)
            {
                return "ui style: the atlas has no cursor";
            }

            return Paper(root) ?? Settings();
        }
        finally
        {
            storage.Close();
        }
    }

    // The paper's theme is «Пергамент»: frames of its own atlas, its dark ink; a sheet of the Kit wears it and nothing else does.
    private static string? Paper(GameRoot root)
    {
        Theme paper = UiTheme.Paper;
        Color ink = Tok.Of(ThemeConfig.Paper.Colors.Text.Main);
        if (paper.GetStylebox("panel", UiTheme.LetterPanel) is not StyleBoxTexture letter || letter.Texture is null || letter.Texture == UiTheme.Atlas
            || paper.GetColor("font_color", "Label") != ink || paper.GetColor("font_color", UiTheme.LetterText) != Tok.PaperInk)
        {
            return "ui style: the paper's theme is not «Пергамент» (its frames or its ink)";
        }

        var sheet = new KitPanel("PaperProbe", PanelKind.Parchment);
        var inset = new KitPanel("InsetProbe", PanelKind.Inset);
        var line = new Label { Text = "—" };
        sheet.AddChild(line);
        root.UiRoot.AddChild(sheet);
        root.UiRoot.AddChild(inset);
        try
        {
            if (sheet.Theme != paper || inset.Theme is not null || line.GetThemeColor("font_color") != ink)
            {
                return $"ui style: a sheet of the Kit does not wear the paper (sheet {sheet.Theme == paper}, inset {inset.Theme is null}, ink {line.GetThemeColor("font_color")})";
            }

            sheet.Kind = PanelKind.Window;
            if (sheet.Theme is not null)
            {
                return "ui style: a sheet turned into a window kept the paper's theme";
            }
        }
        finally
        {
            root.UiRoot.RemoveChild(sheet);
            root.UiRoot.RemoveChild(inset);
            sheet.QueueFree();
            inset.QueueFree();
        }

        return null;
    }

    // The settings no longer hold a style: a save writes none.
    private static string? Settings()
    {
        UserSettings.Save();
        var config = new ConfigFile();
        if (config.Load(SettingsPath) != Error.Ok || config.HasSectionKey("game", "ui_theme"))
        {
            return $"ui style: {SettingsPath} cannot be read or still holds ui_theme";
        }

        GD.Print("Smoke ui style: the windows and the HUD in «Хрусталь», the paper in «Пергамент», no style in the settings");
        return null;
    }

    // The first visible label of a subtree that wears no variation of its own (it shows the theme's main text colour).
    private static Label? FirstPlainLabel(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is Label { Visible: true } label && label.ThemeTypeVariation.IsEmpty)
            {
                return label;
            }

            if (child is CanvasItem { Visible: false })
            {
                continue;
            }

            if (FirstPlainLabel(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
