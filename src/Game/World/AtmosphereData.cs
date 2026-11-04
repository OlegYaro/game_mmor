using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Game.World;

// The numbers of the world's look (ADR 0016): data/art/atmosphere.json, schema data/schema/atmosphere.schema.json (tools/schemagen.sh).
// Plain C# without Godot on purpose: SchemaGen compiles this file to write the schema and the tests read the data through it.
// These are presentation numbers, not balance: floats are fine here (Core never sees them).

/// <summary>The file <c>data/art/atmosphere.json</c>.</summary>
/// <param name="DefaultPreset">Id of the colour preset used until the player picks another.</param>
/// <param name="TransitionSeconds">Seconds a change of state tint (peace, alarm, siege, hunger) takes to blend in.</param>
/// <param name="VictorySeconds">Seconds the golden victory tint holds after a raid on the player is beaten off.</param>
/// <param name="Presets">Colour presets (at least three).</param>
/// <param name="States">Tints laid over the preset by the settlement's state.</param>
/// <param name="Clouds">Cloud shadows drifting over the ground.</param>
/// <param name="Shadows">Cast and contact shadows of buildings.</param>
/// <param name="Glow">Lit windows and hearths, the halos round fires.</param>
/// <param name="Particles">Sparks, dust, leaves and birds.</param>
/// <param name="Wind">Wind in tree crowns and grass.</param>
/// <param name="Water">The river ribbon: depth, glints and foam.</param>
/// <param name="Mist">Morning mist in the lowlands.</param>
/// <param name="Quality">What each effects quality setting turns on.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record AtmosphereFile(
    [property: RegularExpression(AtmosphereFile.IdPattern)] string DefaultPreset,
    [property: Range(0.1, 10.0)] float TransitionSeconds,
    [property: Range(0.5, 30.0)] float VictorySeconds,
    IReadOnlyList<GradePreset> Presets,
    StateTones States,
    CloudSettings Clouds,
    ShadowSettings Shadows,
    GlowSettings Glow,
    ParticleSettings Particles,
    WindSettings Wind,
    WaterSettings Water,
    MistSettings Mist,
    QualitySettings Quality,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Pattern of a preset id.</summary>
    public const string IdPattern = "^[a-z][a-z0-9_]*$";

    /// <summary>Pattern of a colour: <c>#RRGGBB</c>.</summary>
    public const string ColorPattern = "^#[0-9A-Fa-f]{6}$";

    /// <summary>Fewest colour presets the file must hold.</summary>
    public const int MinPresets = 3;

    /// <summary>Repo-relative path of the data file.</summary>
    public const string DataPath = "art/atmosphere.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "atmosphere.schema.json";

    /// <summary>Serializer options: the strict rules of the content files (camelCase, no unknown members, required parameters).</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    /// <summary>The preset with <paramref name="id"/>, or null.</summary>
    public GradePreset? PresetOf(string id) => Presets.FirstOrDefault(p => p.Id == id);

    /// <summary>Reads and checks the file; throws <see cref="JsonException"/> or <see cref="InvalidDataException"/> when it is invalid.</summary>
    public static AtmosphereFile Parse(string json)
    {
        AtmosphereFile file = JsonSerializer.Deserialize<AtmosphereFile>(json, Options)
            ?? throw new InvalidDataException("The atmosphere file is empty.");
        file.Validate();
        return file;
    }

    /// <summary>
    /// Every check of the schema (ranges, patterns: the attributes the schema is written from) and those it cannot express:
    /// enough presets, unique ids, an existing default, colours of the leaves, ordered ranges.
    /// </summary>
    public void Validate()
    {
        CheckAttributes(this, nameof(AtmosphereFile));
        if (Presets.Count < MinPresets)
        {
            throw new InvalidDataException($"The atmosphere file needs at least {MinPresets} colour presets, it has {Presets.Count}.");
        }

        if (Presets.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != Presets.Count)
        {
            throw new InvalidDataException("Two colour presets share an id.");
        }

        if (PresetOf(DefaultPreset) is null)
        {
            throw new InvalidDataException($"The default colour preset '{DefaultPreset}' is not in the list.");
        }

        IEnumerable<string> colours = Presets.SelectMany(p => new[] { p.ShadowTint, p.HighlightTint, p.VignetteColor })
            .Concat(States.All.SelectMany(s => new[] { s.Tint, s.VignetteColor }))
            .Concat([Clouds.Tint, Shadows.Color, Glow.HaloColor, Glow.PoolColor, Particles.DustColor, Particles.SparkHot, Particles.SparkCool, Particles.BirdColor])
            .Concat(Particles.LeafColors)
            .Concat([Water.Deep, Water.Shallow, Water.Foam, Water.Glint, Mist.Color]);
        foreach (string colour in colours)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(colour, ColorPattern))
            {
                throw new InvalidDataException($"'{colour}' is not a #RRGGBB colour.");
            }
        }

        if (Particles.LeafColors.Count == 0)
        {
            throw new InvalidDataException("The leaves need at least one colour.");
        }

        if (Particles.BirdIntervalMin > Particles.BirdIntervalMax || Particles.FlockMin > Particles.FlockMax)
        {
            throw new InvalidDataException("A bird range has its minimum above its maximum.");
        }

        if (!(Mist.StartHour < Mist.PeakHour && Mist.PeakHour < Mist.EndHour))
        {
            throw new InvalidDataException("The mist hours must go start < peak < end.");
        }
    }

    // The Range and RegularExpression attributes of `node` and of every record and list under it.
    private static void CheckAttributes(object node, string path)
    {
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(node, new ValidationContext(node), results, validateAllProperties: true))
        {
            throw new InvalidDataException($"{path}: {results[0].ErrorMessage}");
        }

        foreach (PropertyInfo property in node.GetType().GetProperties())
        {
            if (property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<JsonIgnoreAttribute>() is not null)
            {
                continue;
            }

            object? value = property.GetValue(node);
            if (value is System.Collections.IEnumerable items and not string)
            {
                foreach (object? item in items)
                {
                    if (item is not null and not string)
                    {
                        CheckAttributes(item, $"{path}.{property.Name}");
                    }
                }
            }
            else if (value is not null && value.GetType().Namespace == typeof(AtmosphereFile).Namespace)
            {
                CheckAttributes(value, $"{path}.{property.Name}");
            }
        }
    }
}

/// <summary>A colour grade: the base look of the world.</summary>
/// <param name="Id">Preset id (<c>warm_film</c>, <c>northern_cold</c>, <c>heroic_bright</c>).</param>
/// <param name="Saturation">Saturation factor (1 keeps the art's colours).</param>
/// <param name="Contrast">Contrast factor around mid grey.</param>
/// <param name="Brightness">Brightness factor.</param>
/// <param name="ShadowTint">Colour the dark tones lean towards.</param>
/// <param name="ShadowStrength">How far the dark tones lean (0 none).</param>
/// <param name="HighlightTint">Colour the light tones lean towards.</param>
/// <param name="HighlightStrength">How far the light tones lean (0 none).</param>
/// <param name="Vignette">Darkening of the corners (0 none, 1 black corners).</param>
/// <param name="VignetteColor">Colour the corners fade to.</param>
public sealed record GradePreset(
    [property: RegularExpression(AtmosphereFile.IdPattern)] string Id,
    [property: Range(0.0, 2.0)] float Saturation,
    [property: Range(0.5, 1.5)] float Contrast,
    [property: Range(0.5, 1.5)] float Brightness,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string ShadowTint,
    [property: Range(0.0, 1.0)] float ShadowStrength,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string HighlightTint,
    [property: Range(0.0, 1.0)] float HighlightStrength,
    [property: Range(0.0, 1.0)] float Vignette,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string VignetteColor);

/// <summary>The tints of the settlement's states, laid over the preset.</summary>
/// <param name="Normal">Peace.</param>
/// <param name="Alarm">The bell rang or a raid is announced: colder, darker edges.</param>
/// <param name="Siege">Enemies on the map: colder still, the fires stand out.</param>
/// <param name="Victory">A raid beaten off: a short golden glow.</param>
/// <param name="Hunger">The storages ran out of food: grey.</param>
/// <param name="Militia">The militia stands at the posts (wave 2b): torchlight, warm edges, the fires up.</param>
/// <param name="Winter">Wave 3 (К15): the winter: the northern cold — paler, bluer, the fires stand out (omitted: the normal tone).</param>
public sealed record StateTones(StateTone Normal, StateTone Alarm, StateTone Siege, StateTone Victory, StateTone Hunger, StateTone Militia, StateTone? Winter = null)
{
    private StateTone[]? _all;

    /// <summary>The tones in the order of <c>AtmosphereState</c>.</summary>
    [JsonIgnore]
    public IReadOnlyList<StateTone> All => _all ??= [Normal, Alarm, Siege, Victory, Hunger, Militia, Winter ?? Normal];
}

/// <summary>One state tint.</summary>
/// <param name="Tint">Colour the picture is multiplied by (white keeps it).</param>
/// <param name="Saturation">Saturation factor on top of the preset.</param>
/// <param name="Brightness">Brightness factor on top of the preset.</param>
/// <param name="Vignette">Extra corner darkening.</param>
/// <param name="VignetteColor">Colour of the extra corner darkening.</param>
/// <param name="Pulse">How much the extra darkening breathes (0 still).</param>
/// <param name="PulseSeconds">Seconds of one breath.</param>
/// <param name="GlowScale">Factor on the window and hearth glow (fires stand out in a cold scene).</param>
public sealed record StateTone(
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Tint,
    [property: Range(0.0, 2.0)] float Saturation,
    [property: Range(0.5, 1.5)] float Brightness,
    [property: Range(0.0, 1.0)] float Vignette,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string VignetteColor,
    [property: Range(0.0, 1.0)] float Pulse,
    [property: Range(0.5, 10.0)] float PulseSeconds,
    [property: Range(0.0, 4.0)] float GlowScale);

/// <summary>Cloud shadows: noise in world space drifting with the wind, darkening the ground.</summary>
/// <param name="Strength">Darkening under a full cloud (0 off).</param>
/// <param name="Scale">World pixels per noise cell (larger clouds for larger values).</param>
/// <param name="Coverage">Share of the sky under clouds (0 clear, 1 overcast).</param>
/// <param name="Softness">Width of the cloud edge in noise units.</param>
/// <param name="SpeedX">Drift in world pixels per second along x.</param>
/// <param name="SpeedY">Drift in world pixels per second along y.</param>
/// <param name="Tint">Colour of the shade (a cool blue keeps it from looking dirty).</param>
/// <param name="Pixel">Size in world pixels of one shade pixel (keeps the shade pixel art).</param>
public sealed record CloudSettings(
    [property: Range(0.0, 0.6)] float Strength,
    [property: Range(64.0, 4096.0)] float Scale,
    [property: Range(0.0, 1.0)] float Coverage,
    [property: Range(0.01, 1.0)] float Softness,
    [property: Range(-200.0, 200.0)] float SpeedX,
    [property: Range(-200.0, 200.0)] float SpeedY,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Tint,
    [property: Range(1.0, 8.0)] float Pixel);

/// <summary>Building shadows on the ground.</summary>
/// <param name="Color">Shadow colour.</param>
/// <param name="Alpha">Opacity of the cast shadow.</param>
/// <param name="Length">Cast length as a share of the building's height.</param>
/// <param name="DirectionX">Screen direction of the cast shadow, x part (the art is lit from the right: negative).</param>
/// <param name="DirectionY">Screen direction of the cast shadow, y part.</param>
/// <param name="ContactAlpha">Opacity of the dark rim where the building meets the ground.</param>
/// <param name="ContactGrow">Pixels the rim reaches past the footprint.</param>
public sealed record ShadowSettings(
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Color,
    [property: Range(0.0, 1.0)] float Alpha,
    [property: Range(0.0, 2.0)] float Length,
    [property: Range(-2.0, 2.0)] float DirectionX,
    [property: Range(-2.0, 2.0)] float DirectionY,
    [property: Range(0.0, 1.0)] float ContactAlpha,
    [property: Range(0.0, 8.0)] float ContactGrow);

/// <summary>Lit windows and hearths (the emit atlas from ArtGen) and the soft halos round fires.</summary>
/// <param name="WindowLevel">Strength of the window and hearth glow by day.</param>
/// <param name="HaloColor">Colour of the halo round a fire.</param>
/// <param name="HaloRadius">Halo radius in world pixels (the ellipse is half as tall).</param>
/// <param name="HaloAlpha">Halo strength in its centre.</param>
/// <param name="PoolColor">Colour of the light pool on the ground under a fire.</param>
/// <param name="PoolRadius">Light pool radius in world pixels.</param>
/// <param name="PoolAlpha">Light pool strength in its centre.</param>
/// <param name="Steps">Brightness steps of the halo (keeps it pixel art).</param>
/// <param name="Flicker">How much a fire's light flickers (share of its strength).</param>
/// <param name="FlickerHz">Flicker speed.</param>
public sealed record GlowSettings(
    [property: Range(0.0, 2.0)] float WindowLevel,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string HaloColor,
    [property: Range(4.0, 128.0)] float HaloRadius,
    [property: Range(0.0, 1.0)] float HaloAlpha,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string PoolColor,
    [property: Range(4.0, 128.0)] float PoolRadius,
    [property: Range(0.0, 1.0)] float PoolAlpha,
    [property: Range(2, 8)] int Steps,
    [property: Range(0.0, 1.0)] float Flicker,
    [property: Range(0.1, 20.0)] float FlickerHz);

/// <summary>Small moving things drawn as 1–3 pixel dots from fixed pools.</summary>
/// <param name="MaxParticles">Pool size at high quality (the other qualities scale it down).</param>
/// <param name="DustColor">Colour of the dust under walking feet.</param>
/// <param name="DustEvery">World pixels walked between two dust puffs.</param>
/// <param name="DustLife">Seconds a puff lives.</param>
/// <param name="SparkHot">Colour of a fresh spark.</param>
/// <param name="SparkCool">Colour of a dying spark.</param>
/// <param name="SparksPerSecond">Sparks a burning hearth or campfire throws per second.</param>
/// <param name="SparkLife">Seconds a spark lives.</param>
/// <param name="LeafColors">Colours of falling leaves.</param>
/// <param name="LeavesPerSecond">Leaves falling per second over a screen of forest.</param>
/// <param name="LeafLife">Seconds a leaf falls.</param>
/// <param name="BirdIntervalMin">Fewest seconds between two flocks.</param>
/// <param name="BirdIntervalMax">Most seconds between two flocks.</param>
/// <param name="FlockMin">Fewest birds in a flock.</param>
/// <param name="FlockMax">Most birds in a flock.</param>
/// <param name="BirdSpeed">Flight speed in world pixels per second.</param>
/// <param name="BirdHeight">Pixels between a bird and its shadow on the ground.</param>
/// <param name="BirdColor">Colour of a bird.</param>
/// <param name="BirdShadowAlpha">Opacity of a bird's shadow.</param>
/// <param name="SnowColor">Colour of a snowflake (wave 3: winter).</param>
/// <param name="SnowPerSecond">Snowflakes per second over a screen in winter (0: no snow).</param>
/// <param name="SnowLife">Seconds a flake falls.</param>
/// <param name="SnowDrift">Sideways drift of the snow in world pixels per second (the wind).</param>
public sealed record ParticleSettings(
    [property: Range(0, 4000)] int MaxParticles,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string DustColor,
    [property: Range(2.0, 200.0)] float DustEvery,
    [property: Range(0.1, 5.0)] float DustLife,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string SparkHot,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string SparkCool,
    [property: Range(0.0, 50.0)] float SparksPerSecond,
    [property: Range(0.1, 5.0)] float SparkLife,
    IReadOnlyList<string> LeafColors,
    [property: Range(0.0, 50.0)] float LeavesPerSecond,
    [property: Range(0.5, 20.0)] float LeafLife,
    [property: Range(1.0, 600.0)] float BirdIntervalMin,
    [property: Range(1.0, 600.0)] float BirdIntervalMax,
    [property: Range(1, 20)] int FlockMin,
    [property: Range(1, 20)] int FlockMax,
    [property: Range(10.0, 400.0)] float BirdSpeed,
    [property: Range(0.0, 200.0)] float BirdHeight,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string BirdColor,
    [property: Range(0.0, 1.0)] float BirdShadowAlpha,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string SnowColor = "#F2F6FA",
    [property: Range(0.0, 400.0)] float SnowPerSecond = 0f,
    [property: Range(0.5, 30.0)] float SnowLife = 6f,
    [property: Range(-60.0, 60.0)] float SnowDrift = -8f);

/// <summary>Wind in the tree crowns, bushes and grass: whole-pixel sideways shifts of their upper parts, gusts running over the land.</summary>
/// <param name="Amplitude">Largest shift of a crown top in pixels.</param>
/// <param name="GustSpeed">Speed of the gust wave in world pixels per second.</param>
/// <param name="GustLength">Length of one gust wave in world pixels.</param>
/// <param name="Calm">Share of the time between gusts with no shift at all.</param>
public sealed record WindSettings(
    [property: Range(0.0, 4.0)] float Amplitude,
    [property: Range(1.0, 1000.0)] float GustSpeed,
    [property: Range(16.0, 4096.0)] float GustLength,
    [property: Range(0.0, 0.95)] float Calm);

/// <summary>The river ribbon.</summary>
/// <param name="Deep">Water in the middle of the ribbon.</param>
/// <param name="Shallow">Water by the banks.</param>
/// <param name="Foam">Foam on the edge of the water.</param>
/// <param name="Glint">Sun glints on the water.</param>
/// <param name="GlintDensity">Share of the water surface glinting at a time.</param>
/// <param name="GlintSpeed">Speed of the glints in world pixels per second.</param>
/// <param name="FoamDensity">Share of the edge under foam.</param>
public sealed record WaterSettings(
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Deep,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Shallow,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Foam,
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Glint,
    [property: Range(0.0, 0.5)] float GlintDensity,
    [property: Range(0.0, 100.0)] float GlintSpeed,
    [property: Range(0.0, 1.0)] float FoamDensity);

/// <summary>Morning mist lying in the lowlands (a look only: it hides nothing). Hours are the game clock's: hour 0 is dawn.</summary>
/// <param name="Color">Mist colour.</param>
/// <param name="Alpha">Mist opacity at its thickest.</param>
/// <param name="StartHour">Hour the mist starts to rise.</param>
/// <param name="PeakHour">Hour it is thickest.</param>
/// <param name="EndHour">Hour it has burned off.</param>
/// <param name="MaxHeight">Highest height step (0..3) the mist reaches; it is thickest on height 0 and thins step by step up to it.</param>
/// <param name="Scale">World pixels per noise cell of the mist banks.</param>
/// <param name="Speed">Drift of the banks in world pixels per second.</param>
public sealed record MistSettings(
    [property: RegularExpression(AtmosphereFile.ColorPattern)] string Color,
    [property: Range(0.0, 1.0)] float Alpha,
    [property: Range(0.0, 24.0)] float StartHour,
    [property: Range(0.0, 24.0)] float PeakHour,
    [property: Range(0.0, 24.0)] float EndHour,
    [property: Range(0, 3)] int MaxHeight,
    [property: Range(16.0, 4096.0)] float Scale,
    [property: Range(0.0, 200.0)] float Speed);

/// <summary>The three settings of «Эффекты» in the settings page.</summary>
/// <param name="Low">Low: cheapest.</param>
/// <param name="Medium">Medium.</param>
/// <param name="High">High: everything.</param>
public sealed record QualitySettings(QualityLevel Low, QualityLevel Medium, QualityLevel High)
{
    private QualityLevel[]? _all;

    /// <summary>The levels in the order of <c>EffectsQuality</c> (low, medium, high).</summary>
    [JsonIgnore]
    public IReadOnlyList<QualityLevel> All => _all ??= [Low, Medium, High];
}

/// <summary>What one effects quality turns on.</summary>
/// <param name="ColorGrade">The colour grade, vignette and state tints.</param>
/// <param name="Clouds">Cloud shadows.</param>
/// <param name="Shadows">Building shadows.</param>
/// <param name="Glow">Lit windows, hearths and fire halos.</param>
/// <param name="Particles">Share of <see cref="ParticleSettings.MaxParticles"/> in use (0 none).</param>
/// <param name="Wind">Wind in crowns and grass.</param>
/// <param name="Water">The river shader.</param>
/// <param name="Mist">Morning mist.</param>
public sealed record QualityLevel(
    bool ColorGrade,
    bool Clouds,
    bool Shadows,
    bool Glow,
    [property: Range(0.0, 1.0)] float Particles,
    bool Wind,
    bool Water,
    bool Mist);
