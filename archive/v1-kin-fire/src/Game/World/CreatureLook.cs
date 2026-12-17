using Godot;

namespace Game.World;

/// <summary>
/// The look of a creature sprite (ADR 0018): the shared material of its look variant (<see cref="LifeMath.Variant"/>, the
/// <c>creature.gdshader</c> recolouring the hair, skin and trousers ArtGen tagged) and the red flash of a hit. Variant 0 is the
/// drawn art and has no material, so most sprites keep batching together; the other variants share one material each.
/// </summary>
public static class CreatureLook
{
    /// <summary>Resource path of the recolour shader.</summary>
    public const string ShaderPath = "res://World/creature.gdshader";

    /// <summary>Seconds the red flash of a hit lasts.</summary>
    public const double FlashSeconds = 0.14;

    /// <summary>Seconds a hit knocks the sprite back and lets it return.</summary>
    public const double KnockSeconds = 0.14;

    /// <summary>Pixels a hit knocks the sprite back.</summary>
    public const float KnockPixels = 2f;

    /// <summary>The colour of a sprite at the height of a hit flash.</summary>
    public static readonly Color HitTint = new(1f, 0.45f, 0.45f);

    // Variant 1: black hair, tanned skin, blue-grey trousers; variant 2: ginger hair, ruddy skin, brown trousers.
    private static readonly (Vector3 Hair, float Grey, Vector3 Skin, Vector3 Pants)[] _tints =
    [
        (new Vector3(0.42f, 0.4f, 0.42f), 0.35f, new Vector3(0.86f, 0.74f, 0.62f), new Vector3(0.72f, 0.82f, 1.08f)),
        (new Vector3(1.6f, 0.95f, 0.55f), 0.55f, new Vector3(1.02f, 0.92f, 0.86f), new Vector3(1.12f, 0.96f, 0.7f)),
    ];

    private static ShaderMaterial?[]? _materials;

    /// <summary>The shared material of look variant <paramref name="variant"/>; null for variant 0 (the art as drawn) or without the shader.</summary>
    public static ShaderMaterial? MaterialOf(int variant)
    {
        if (variant <= 0 || variant > _tints.Length)
        {
            return null;
        }

        if (_materials is null)
        {
            _materials = new ShaderMaterial?[_tints.Length];
            Shader? shader = ResourceLoader.Exists(ShaderPath) ? GD.Load<Shader>(ShaderPath) : null;
            if (shader is null)
            {
                GD.PushError($"CreatureLook: the shader '{ShaderPath}' cannot be loaded; every creature keeps its drawn look.");
                return null;
            }

            for (int i = 0; i < _tints.Length; i++)
            {
                var material = new ShaderMaterial { Shader = shader };
                material.SetShaderParameter("hair_tint", _tints[i].Hair);
                material.SetShaderParameter("hair_grey", _tints[i].Grey);
                material.SetShaderParameter("skin_tint", _tints[i].Skin);
                material.SetShaderParameter("pants_tint", _tints[i].Pants);
                _materials[i] = material;
            }
        }

        return _materials[variant - 1];
    }

    /// <summary>Frees the shared materials (the game root leaves the tree); the next <see cref="MaterialOf"/> makes them again.</summary>
    public static void Release()
    {
        foreach (ShaderMaterial? material in _materials ?? [])
        {
            material?.Dispose();
        }

        _materials = null;
    }

    /// <summary>The modulate of a sprite <paramref name="sinceHit"/> seconds after a hit (white once the flash is over), times <paramref name="tint"/>.</summary>
    public static Color HitModulate(double sinceHit, Color tint) => Colors.White.Lerp(HitTint, LifeMath.Flash(sinceHit, FlashSeconds)) * tint;

    /// <summary>The knock-back offset of a hit from <paramref name="away"/> (a unit direction on screen), <paramref name="sinceHit"/> seconds after it.</summary>
    public static Vector2 Knock(double sinceHit, Vector2 away) => away * LifeMath.Knock(sinceHit, KnockSeconds, KnockPixels);

    /// <summary>The screen direction (unit) of a facing.</summary>
    public static Vector2 DirectionOf(Facing facing) => facing switch
    {
        Facing.SE => new Vector2(2, 1).Normalized(),
        Facing.SW => new Vector2(-2, 1).Normalized(),
        Facing.NE => new Vector2(2, -1).Normalized(),
        _ => new Vector2(-2, -1).Normalized(),
    };
}
