using Core.Sim;
using Game.Gameplay;
using Game.Menu;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Smoke;

/// <summary>
/// The interface roots (iteration 2, В1, ADR 0032): in the game scene with every information window, the build menu, the pause
/// menu and the settings page open, and in the main menu on its layer, every visible control takes its theme from a
/// <see cref="UiRoot"/> of its own canvas layer (no control sets another theme on the way but the HUD's, <see cref="UiTheme.Hud"/>, and the paper's, <see cref="UiTheme.Paper"/>), every layer that shows interface holds
/// only roots, each root covers its whole layer at its scale (size × scale = the canvas), and the windows lie inside their root.
/// Layers without interface are named here with the reason. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class UiRootSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_ui_root";

    // Layers that show no themed interface: the cinema's black bars (two colour rectangles).
    private static readonly string[] _bare = ["Letterbox"];

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        var menuLayer = new CanvasLayer { Name = "SmokeScreens" };
        try
        {
            if (!host.Initialize(dir))
            {
                return "ui root: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "ui root: new game did not start " + startError;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            string? game = KitSmoke.Check(root.UiRoot, host) ?? CheckGame(root);
            if (game is not null)
            {
                return game;
            }

            // The main menu as Main shows it: on its layer, under that layer's root.
            owner.AddChild(menuLayer);
            var menu = GD.Load<PackedScene>("res://Menu/MainMenu.tscn").Instantiate<MainMenu>();
            UiRoot.Attach(menuLayer).AddChild(menu);
            menu.Bind(host);
            string? screens = CheckLayer(menuLayer);
            if (screens is not null)
            {
                return screens;
            }

            GD.Print($"Smoke ui root: every visible control themed by its layer's root, scale {UiScale.Percent} %");
            return null;
        }
        finally
        {
            menuLayer.QueueFree();
            root?.QueueFree();
            host.QueueFree();
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    // Opens what the player opens and walks every layer of the game scene.
    private static string? CheckGame(GameRoot root)
    {
        UiRoot ui = root.UiRoot;
        if (ui.Theme != UiTheme.Shared || !ui.Scaled)
        {
            return "ui root: the game's layer has no scaled root with the shared theme";
        }

        if (ui.GetNodeOrNull<Hud>("Hud") is null || ui.GetNodeOrNull<PauseMenu>("PauseMenu") is null || ui.GetNodeOrNull<BuildMenu>("BuildMenu") is null)
        {
            return "ui root: the HUD, the pause menu or the build menu is not under Ui/Root";
        }

        var windows = new ToggleWindow[]
        {
            ui.GetNode<ResidentsWindow>("ResidentsWindow"),
            ui.GetNode<StorageWindow>("StorageWindow"),
            ui.GetNode<HeroWindow>("HeroWindow"),
        };
        foreach (ToggleWindow window in windows)
        {
            window.Open();
            if (!window.IsOpen)
            {
                return $"ui root: {window.Name} did not open";
            }

            // The box the window takes from its root (ToggleWindow.FitToScreen: centred below the HUD rows, or a hub anchored right of the
            // dock under the top bar, UI v2 wave 5).
            Rect2 box = new(new Vector2(window.AnchorLeft * ui.Size.X, window.AnchorTop * ui.Size.Y) + new Vector2(window.OffsetLeft, window.OffsetTop),
                window.CustomMinimumSize);
            if (box.Position.X < 0 || box.Position.Y < 0 || box.End.X > ui.Size.X + 0.5f || box.End.Y > ui.Size.Y + 0.5f)
            {
                return $"ui root: {window.Name} at {box} is outside its root {ui.Size}";
            }

            string? layers = CheckLayers(root);
            if (layers is not null)
            {
                return $"{layers} (with {window.Name} open)";
            }

            window.Close();
        }

        root.GetNode<BuildMenu>("Ui/Root/BuildMenu").ToggleVisible();
        var pause = root.GetNode<PauseMenu>("Ui/Root/PauseMenu");
        pause.Open();
        string? withMenus = CheckLayers(root);
        pause.Close();
        root.GetNode<BuildMenu>("Ui/Root/BuildMenu").ToggleVisible();
        return withMenus;
    }

    // Every canvas layer under the game scene (the UI, the letters, the cinema screen, the build tip, the bars).
    private static string? CheckLayers(Node scene)
    {
        foreach (CanvasLayer layer in Layers(scene))
        {
            string? problem = CheckLayer(layer);
            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    private static string? CheckLayer(CanvasLayer layer)
    {
        if (_bare.Contains(layer.Name.ToString()))
        {
            return null;
        }

        Vector2 canvas = layer.GetViewport().GetVisibleRect().Size;
        foreach (Node child in layer.GetChildren())
        {
            if (child is not Control control)
            {
                continue;
            }

            if (control is not UiRoot uiRoot)
            {
                return $"ui root: {control.GetPath()} sits on its layer without a UiRoot";
            }

            Vector2 covered = uiRoot.Size * uiRoot.Scale;
            if (Math.Abs(covered.X - canvas.X) > 1 || Math.Abs(covered.Y - canvas.Y) > 1 || uiRoot.Theme != UiTheme.Shared)
            {
                return $"ui root: {uiRoot.GetPath()} covers {covered}, not the canvas {canvas}, or lacks the shared theme";
            }
        }

        return Walk(layer);
    }

    // Every visible control has a root of its own layer above it, and nothing between sets another theme.
    private static string? Walk(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is CanvasLayer or Window)
            {
                continue;
            }

            if (child is Control { Visible: true } control)
            {
                if (UiRoot.Of(control) is null)
                {
                    return $"ui root: {control.GetPath()} is shown without a UiRoot above it";
                }

                if (control is not UiRoot && control.Theme is { } own && own != UiTheme.Shared && own != UiTheme.Hud && own != UiTheme.Paper)
                {
                    return $"ui root: {control.GetPath()} sets a theme of its own";
                }
            }

            if (child is CanvasItem { Visible: false })
            {
                continue;
            }

            string? deeper = Walk(child);
            if (deeper is not null)
            {
                return deeper;
            }
        }

        return null;
    }

    private static IEnumerable<CanvasLayer> Layers(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is CanvasLayer layer)
            {
                yield return layer;
            }

            foreach (CanvasLayer inner in Layers(child))
            {
                yield return inner;
            }
        }
    }
}
