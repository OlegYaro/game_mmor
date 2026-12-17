using Core.Geometry;
using Godot;

namespace Game.World;

/// <summary>
/// Morning mist over the explored lowlands (ADR 0016): one full-map pass at <see cref="Atmosphere.MistZ"/>, just under the
/// fog, whose shader (<c>mist.gdshader</c>) reads the fog mask of <see cref="FogOverlay"/> to find the low tiles. Hidden while
/// its strength is 0 (most of the day, and at the qualities without mist), so it costs nothing then.
/// </summary>
public sealed partial class MistOverlay : Node2D
{
    private const string ShaderPath = "res://World/mist.gdshader";

    private FogOverlay? _fog;
    private Texture2D? _mask;

    /// <summary>The mist material (parameters in <c>mist.gdshader</c>).</summary>
    public ShaderMaterial MistMaterial { get; } = new() { Shader = GD.Load<Shader>(ShaderPath) };

    /// <summary>Starts following the mask of <paramref name="fog"/> for a map of <paramref name="mapSize"/> tiles.</summary>
    public void Bind(FogOverlay fog, int mapSize)
    {
        _fog = fog;
        _mask = null;
        Material = MistMaterial;
        MistMaterial.SetShaderParameter("map_size", mapSize);
        MistMaterial.SetShaderParameter("geometry", new Vector3(IsoProjection.TileWidth, IsoProjection.TileHeight, IsoProjection.HeightStep));
        QueueRedraw();
    }

    /// <summary>Stops drawing.</summary>
    public void Unbind()
    {
        _fog = null;
        _mask = null;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        // The fog creates its mask texture on the first upload after binding.
        if (_fog?.MaskTexture is { } mask && !ReferenceEquals(mask, _mask))
        {
            _mask = mask;
            MistMaterial.SetShaderParameter("fog_mask", mask);
        }
    }

    public override void _Draw()
    {
        if (_fog is not null)
        {
            DrawRect(_fog.CoveredRect, Colors.White);
        }
    }
}
