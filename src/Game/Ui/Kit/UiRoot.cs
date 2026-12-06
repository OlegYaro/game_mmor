using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// The one root of the interface on a <see cref="CanvasLayer"/> (iteration 2, В1, 04_ui_design.md §A1 and §A5, ADR 0032). A
/// canvas layer stops theme inheritance and its top controls anchor to the whole viewport, so every layer of the interface holds
/// exactly one root and every panel lives under it: the root gives the shared <see cref="UiTheme"/>, the linear filter with
/// mipmaps of the frame atlas, and the interface scale — it multiplies its own scale by the step (<see cref="UiScale"/>) and
/// divides its size by it, so the anchors of its children keep working on a smaller canvas (1280×720 at 125 % lays out on
/// 1536×864). A root that is not <see cref="Scaled"/> keeps 100 %: for drawings tied to the world's screen positions (the army's
/// order markers). The smoke check <c>UiRootSmoke</c> walks every layer: each visible control has its theme from a root (or from
/// <see cref="UiTheme.Hud"/> or the paper's <see cref="UiTheme.Paper"/> under it).
/// </summary>
public partial class UiRoot : Control
{
    /// <summary>Node name of the scaled root of a layer.</summary>
    public const string NodeName = "Root";

    /// <summary>Node name of the unscaled root for drawings on the world's screen positions.</summary>
    public const string ScreenNodeName = "ScreenRoot";

    /// <summary>True (the default) when the root follows the interface scale; false keeps it at 100 %.</summary>
    [Export]
    public bool Scaled { get; set; } = true;

    /// <summary>The step this root shows, in percent.</summary>
    public int Percent => Scaled ? UiScale.Percent : 100;

    /// <summary>The root above <paramref name="node"/> on its layer, or null.</summary>
    public static UiRoot? Of(Node node)
    {
        for (Node? n = node; n is not null and not CanvasLayer; n = n.GetParent())
        {
            if (n is UiRoot root)
            {
                return root;
            }
        }

        return null;
    }

    /// <summary>Adds a root to <paramref name="layer"/> (or returns the one already there under <paramref name="name"/>).</summary>
    public static UiRoot Attach(CanvasLayer layer, bool scaled = true, string name = NodeName)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (layer.GetNodeOrNull<UiRoot>(name) is { } existing)
        {
            return existing;
        }

        var root = new UiRoot { Name = name, Scaled = scaled };
        layer.AddChild(root);
        return root;
    }

    // On entering the tree, not on _Ready: the children are readied before their parent, and a window that sizes itself in its
    // _Ready must already find the root's theme and canvas.
    public override void _EnterTree()
    {
        Theme = UiTheme.Shared;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        SetAnchorsPreset(LayoutPreset.TopLeft);
        UiScale.Refresh();
        Fit();
        GetViewport().SizeChanged += OnViewportSized;
        UiScale.Changed += Fit;
    }

    public override void _ExitTree()
    {
        UiScale.Changed -= Fit;
        if (GetViewport() is { } viewport)
        {
            viewport.SizeChanged -= OnViewportSized;
        }
    }

    /// <summary>Lays the root over the whole layer at the current step.</summary>
    public void Fit()
    {
        if (!IsInsideTree())
        {
            return;
        }

        Vector2 canvas = GetViewportRect().Size;
        float factor = UiScaleMath.Factor(Percent);
        (float width, float height) = UiScaleMath.RootSize(canvas.X, canvas.Y, Percent);
        Position = Vector2.Zero;
        Scale = new Vector2(factor, factor);
        Size = new Vector2(width, height);
    }

    // A resized window can change «Auto»; the root follows the canvas either way.
    private void OnViewportSized()
    {
        UiScale.Refresh();
        Fit();
    }
}
