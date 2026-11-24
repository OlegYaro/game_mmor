using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using Core.Content;

namespace SchemaGen;

/// <summary>Builds the JSON schemas of all content categories from the C# types, deterministically.</summary>
public static class SchemaGenerator
{
    private static readonly JsonSerializerOptions Output = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Returns schema file name to file text (LF endings, trailing newline).</summary>
    public static IReadOnlyDictionary<string, string> Generate()
    {
        SortedDictionary<string, string> result = new(StringComparer.Ordinal);
        JsonSchemaExporterOptions options = new() { TransformSchemaNode = Transform };
        foreach (ContentCategory category in ContentCategories.All)
        {
            result[category.SchemaFileName] = Write(JsonSchemaExporter.GetJsonSchemaAsNode(category.TypeInfo, options), category.TypeInfo.Type.Name);
        }

        // The look of the world (data/art/atmosphere.json, ADR 0016): not Core content, the type lives in the Game layer.
        result[Game.World.AtmosphereFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.World.AtmosphereFile.Options.GetTypeInfo(typeof(Game.World.AtmosphereFile)), options),
            nameof(Game.World.AtmosphereFile));

        // The sound data (data/audio/*.json, ADR 0017): Game-layer types as well.
        foreach ((Type type, string file) in AudioSchemas)
        {
            result[file] = Write(JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(type), options), type.Name);
        }

        // The cinema and interface data (data/ui/cinema.json, ADR 0019): read with the same strict options as the sound data.
        result[Game.Cinema.CinemaFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Cinema.CinemaFile)), options),
            nameof(Game.Cinema.CinemaFile));

        // The goals panel and the storage alerts (data/ui/goals.json, wave 1a): the same strict options.
        result[Game.Goals.GoalsFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Goals.GoalsFile)), options),
            nameof(Game.Goals.GoalsFile));

        // The camera's zoom (data/ui/camera.json, ADR 0031): the same strict options.
        result[Game.World.CameraFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.World.CameraFile)), options),
            nameof(Game.World.CameraFile));

        // The map from game ids to icons (data/ui/icons.json, iteration 2, wave 2): the same strict options.
        result[Game.Ui.IconsFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Ui.IconsFile)), options),
            nameof(Game.Ui.IconsFile));

        // The build menu's layout (data/ui/build_menu.json, iteration 2, В4): the same strict options.
        result[Game.Ui.BuildMenuFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Ui.BuildMenuFile)), options),
            nameof(Game.Ui.BuildMenuFile));

        // The levels of the news feed (data/ui/news.json, iteration 2, В8): the same strict options.
        result[Game.Ui.NewsFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Ui.NewsFile)), options),
            nameof(Game.Ui.NewsFile));

        // The hints of the first raid (data/ui/hints.json, iteration 2, В16): the same strict options.
        result[Game.Ui.Hints.HintsFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Ui.Hints.HintsFile)), options),
            nameof(Game.Ui.Hints.HintsFile));

        // The battle mode's view (data/ui/battle.json, iteration 2, Б22): the same strict options.
        result[Game.Battle.BattleViewFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Battle.BattleViewFile)), options),
            nameof(Game.Battle.BattleViewFile));

        // The key table by input context (data/ui/keys.json, iteration 2, Б22): the same strict options.
        result[Game.Gameplay.KeysFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Gameplay.KeysFile)), options),
            nameof(Game.Gameplay.KeysFile));

        // The design tokens of the interface (data/ui/theme.json, ADR 0032): the same strict options.
        result[Game.Ui.Kit.ThemeFile.SchemaFileName] = Write(
            JsonSchemaExporter.GetJsonSchemaAsNode(Game.Sound.AudioJson.Options.GetTypeInfo(typeof(Game.Ui.Kit.ThemeFile)), options),
            nameof(Game.Ui.Kit.ThemeFile));

        return result;
    }

    // The audio data files and their schema file names.
    private static readonly (Type Type, string File)[] AudioSchemas =
    [
        (typeof(Game.Sound.SoundsFile), Game.Sound.SoundsFile.SchemaFileName),
        (typeof(Game.Sound.MusicFile), Game.Sound.MusicFile.SchemaFileName),
        (typeof(Game.Sound.AmbienceFile), Game.Sound.AmbienceFile.SchemaFileName),
        (typeof(Game.Sound.WorkCuesFile), Game.Sound.WorkCuesFile.SchemaFileName),
        (typeof(Game.Sound.CreditsFile), Game.Sound.CreditsFile.SchemaFileName),
    ];

    // The schema text: the draft and the title first, LF endings, a trailing newline.
    private static string Write(JsonNode schema, string title)
    {
        JsonObject root = (JsonObject)schema;
        JsonObject ordered = new()
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["title"] = title,
        };
        foreach (KeyValuePair<string, JsonNode?> pair in root.ToList())
        {
            root.Remove(pair.Key);
            ordered[pair.Key] = pair.Value;
        }

        return ordered.ToJsonString(Output) + "\n";
    }

    // Translates DataAnnotations on record properties into schema keywords.
    private static JsonNode Transform(JsonSchemaExporterContext context, JsonNode schema)
    {
        if (schema is JsonObject obj && context.PropertyInfo?.AttributeProvider is { } provider)
        {
            foreach (object attribute in provider.GetCustomAttributes(inherit: true))
            {
                switch (attribute)
                {
                    case RangeAttribute range when range.OperandType == typeof(double):
                        // The look numbers of the atmosphere file (ADR 0016) are fractions.
                        obj["minimum"] = Convert.ToDouble(range.Minimum, System.Globalization.CultureInfo.InvariantCulture);
                        obj["maximum"] = Convert.ToDouble(range.Maximum, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case Core.Content.ItemRangeAttribute range when obj["items"] is JsonObject items:
                        // A range of every number of a list (the veteran's gold by era).
                        items["minimum"] = range.Minimum;
                        items["maximum"] = range.Maximum;
                        break;
                    case RangeAttribute range:
                        obj["minimum"] = Convert.ToInt32(range.Minimum, System.Globalization.CultureInfo.InvariantCulture);
                        obj["maximum"] = Convert.ToInt32(range.Maximum, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case Game.Sound.ItemPatternAttribute item when obj["items"] is JsonObject items:
                        // A pattern for every string of a list (the audio files, ADR 0017).
                        items["pattern"] = item.Pattern;
                        break;
                    case RegularExpressionAttribute regex:
                        obj["pattern"] = regex.Pattern;
                        break;
                    case System.ComponentModel.DescriptionAttribute description:
                        obj["description"] = description.Description;
                        break;
                }
            }
        }

        return schema;
    }

    /// <summary>Finds the repository root by walking up to Game.sln.</summary>
    public static string FindRepoRoot(string start)
    {
        DirectoryInfo? dir = new(start);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Game.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Game.sln not found above " + start);
    }
}
