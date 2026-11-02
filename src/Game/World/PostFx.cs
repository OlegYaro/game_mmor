using Godot;

namespace Game.World;

/// <summary>
/// The colour grade pass of the world (ADR 0016): a rectangle over the camera's view at <see cref="Atmosphere.PostFxZ"/>, after
/// the fog and before the build overlays and floating text, whose shader (<c>postfx.gdshader</c>) reads the screen drawn so far
/// and grades it. It lives in the world canvas, not in a <see cref="CanvasLayer"/>, so the HUD layer above is never touched
/// and the order does not hang on canvas layer numbers. The <see cref="Atmosphere"/> sets its parameters.
/// </summary>
public sealed partial class PostFx : Node2D
{
    private const string ShaderPath = "res://World/postfx.gdshader";

    // The rectangle reaches this far past the view on every side, so a camera that moved after this node's _Process is covered.
    private const float Margin = 0.25f;

    private Vector2 _size;

    /// <summary>The grade material (parameters in <c>postfx.gdshader</c>).</summary>
    public ShaderMaterial GradeMaterial { get; } = new() { Shader = GD.Load<Shader>(ShaderPath) };

    /// <summary>The camera whose view the pass covers.</summary>
    public WorldCamera? Camera { get; set; }

    public override void _Ready()
    {
        Material = GradeMaterial;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _Process(double delta)
    {
        if (Camera is null || !Visible)
        {
            return;
        }

        Rect2 view = Camera.VisibleWorldRect.Grow(Math.Max(Camera.VisibleWorldRect.Size.X, Camera.VisibleWorldRect.Size.Y) * Margin);
        Position = view.Position;
        if (view.Size != _size)
        {
            _size = view.Size;
            QueueRedraw();
        }

        Vector2 screen = GetViewportRect().Size;
        GradeMaterial.SetShaderParameter("aspect", screen.Y > 0 ? screen.X / screen.Y : 1f);
    }

    public override void _Draw()
    {
        if (_size != Vector2.Zero)
        {
            DrawRect(new Rect2(Vector2.Zero, _size), Colors.White);
        }
    }
}
