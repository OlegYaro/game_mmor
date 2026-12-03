using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Smoke;

/// <summary>
/// The interface styles (UI v2 wave 1, FINAL-SPEC §1): with a window open, a switch to every style refills the two themes in place
/// (the roots keep theirs, nothing is reassigned), the frames come from that style's atlas, the window's text takes the style's
/// ink and the HUD's text the style's bar colours, and every layer still takes its theme from its root; the choice made in the
/// settings is written to <c>user://settings.cfg</c> by its id and read back. Leaves the style and the setting as they were.
/// Returns null when everything passed, otherwise the reason.
/// </summary>
public static class UiStyleSmoke
{
    private const string SettingsPath = "user://settings.cfg";

    /// <summary>Runs the checks on the game scene <paramref name="root"/>.</summary>
    public static string? Check(GameRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);
        UiStyleId before = UiTheme.Style;
        Theme shared = UiTheme.Shared;
        Theme hud = UiTheme.Hud;
        int switches = 0;
        void Count() => switches++;
        var storage = root.UiRoot.GetNode<StorageWindow>("StorageWindow");
        storage.Open();
        UiTheme.StyleChanged += Count;
        try
        {
            foreach (UiStyleId style in UiPrefs.Styles)
            {
                UiTheme.Use(style);
                if (UiTheme.Shared != shared || UiTheme.Hud != hud || root.UiRoot.Theme != shared)
                {
                    return $"ui style {UiPrefs.Id(style)}: the themes were replaced instead of refilled";
                }

                if (UiTheme.Style != style || ThemeConfig.Style != style)
                {
                    return $"ui style {UiPrefs.Id(style)}: the tokens did not switch";
                }

                if (shared.GetStylebox("panel", "PanelContainer") is not StyleBoxTexture panel || panel.Texture != UiTheme.Atlas
                    || hud.GetStylebox("panel", UiTheme.HudPanel) is not StyleBoxTexture bar || bar.Texture != UiTheme.Atlas)
                {
                    return $"ui style {UiPrefs.Id(style)}: a frame is not cut from the style's atlas";
                }

                if (shared.GetColor("font_color", "Label") != Tok.TextMain || hud.GetColor("font_color", "Label") != Tok.HudText
                    || shared.GetFontSize("font_size", UiTheme.WindowTitle) != Tok.Title.Size)
                {
                    return $"ui style {UiPrefs.Id(style)}: the text of the windows or of the HUD did not take the style's tokens";
                }

                if (FirstPlainLabel(storage) is { } label && label.GetThemeColor("font_color") != Tok.TextMain)
                {
                    return $"ui style {UiPrefs.Id(style)}: {label.GetPath()} in the open window kept the old ink";
                }

                if (root.Hud.Theme != hud || FirstPlainLabel(root.Hud) is { } hudLabel && hudLabel.GetThemeColor("font_color") != Tok.HudText)
                {
                    return $"ui style {UiPrefs.Id(style)}: the HUD does not wear the HUD's theme";
                }

                if (UiTheme.Piece("cursor_arrow") is null)
                {
                    return $"ui style {UiPrefs.Id(style)}: the style's atlas has no cursor";
                }
            }

            if (switches < UiPrefs.Styles.Count - 1)
            {
                return $"ui style: {switches} change notices for {UiPrefs.Styles.Count} styles";
            }

            return Persistence();
        }
        finally
        {
            UiTheme.StyleChanged -= Count;
            storage.Close();
            UiTheme.Use(before);
        }
    }

    // The setting goes to user://settings.cfg as its id and comes back from it.
    private static string? Persistence()
    {
        UiStyleId stored = UserSettings.UiTheme;
        UiStyleId other = stored == UiStyleId.Crystal ? UiStyleId.Parchment : UiStyleId.Crystal;
        try
        {
            UserSettings.SetUiTheme(other);
            var config = new ConfigFile();
            if (config.Load(SettingsPath) != Error.Ok || config.GetValue("game", "ui_theme", string.Empty).AsString() != UiPrefs.Id(other))
            {
                return $"ui style: {SettingsPath} does not hold ui_theme = {UiPrefs.Id(other)}";
            }

            UserSettings.LoadAndApply();
            if (UserSettings.UiTheme != other)
            {
                return $"ui style: the setting read back is {UiPrefs.Id(UserSettings.UiTheme)}, not {UiPrefs.Id(other)}";
            }

            GD.Print($"Smoke ui style: {string.Join(", ", UiPrefs.Styles.Select(UiPrefs.Id))} switched live with a window open; the setting kept in {SettingsPath}");
            return null;
        }
        finally
        {
            UserSettings.SetUiTheme(stored);
        }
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
