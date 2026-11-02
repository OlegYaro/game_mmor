using Godot;

namespace Game.World;

/// <summary>
/// The unknown land as parchment with a burnt rim (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.13): a second pass right
/// over the fog (<see cref="PaperZ"/>) with <c>fog_paper.gdshader</c>, reading the fog pass's own mask, so the fog and its cloud
/// shadows stay as they are. Shown only in the parchment look of the interface (<see cref="Ui.UiTheme.Direction"/>); in the
/// classic look the unknown stays black.
/// </summary>
public partial class FogPaper : Node2D
{
    /// <summary>Z of the paper: over the fog (100), under the colour grade (105), so the grade tones it with the world.</summary>
    public const int PaperZ = 101;

    private const string ShaderPath = "res://World/fog_paper.gdshader";

    private ShaderMaterial? _material;
    private FogOverlay? _fog;
    private Texture2D? _mask;
    private Rect2 _rect;

    /// <summary>True when the paper is drawn.</summary>
    public bool IsShown => Visible && _mask is not null;

    /// <summary>Follows <paramref name="fog"/>'s mask and covered rectangle.</summary>
    public void Attach(FogOverlay fog)
    {
        _fog = fog;
        ZIndex = PaperZ;
        ZAsRelative = false;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        _material.SetShaderParameter("geometry", new Vector3(Core.Geometry.IsoProjection.TileWidth, Core.Geometry.IsoProjection.TileHeight, Core.Geometry.IsoProjection.HeightStep));
        _material.SetShaderParameter("noise_tex", Atmosphere.Noise);
        Material = _material;
    }

    public override void _Process(double delta)
    {
        bool on = _fog is { Visible: true } && Ui.UiTheme.Direction == Cinema.UiDirection.Parchment;
        Visible = on;
        if (!on || _fog!.MaskTexture is not { } mask || _material is null)
        {
            return;
        }

        if (!ReferenceEquals(mask, _mask) || _rect != _fog.CoveredRect)
        {
            _mask = mask;
            _rect = _fog.CoveredRect;
            _material.SetShaderParameter("fog_mask", mask);
            _material.SetShaderParameter("map_size", mask.GetWidth());
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_mask is not null)
        {
            DrawRect(_rect, Colors.White);
        }
    }
}
