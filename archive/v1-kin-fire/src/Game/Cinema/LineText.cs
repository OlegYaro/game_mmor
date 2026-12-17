using System.Globalization;
using Godot;

namespace Game.Cinema;

/// <summary>Turns the keys and arguments of <see cref="MomentText"/> and the chronicle into shown text in the current language.</summary>
public static class LineText
{
    /// <summary>Key of the chronicle date: «{0} {1}-го года, день {2}» (season, year from 1, day from 1).</summary>
    public const string DateKey = "chronicle.date";

    private static readonly string[] _seasonKeys = ["ui.hud.season.spring", "ui.hud.season.summer", "ui.hud.season.autumn", "ui.hud.season.winter"];

    /// <summary>The translated, filled-in line; an empty string for null.</summary>
    public static string Of(TextLine? line)
    {
        if (line is null)
        {
            return string.Empty;
        }

        string format = TranslationServer.Translate(line.Key).ToString();
        object[] args = [.. line.Args.Select(Arg)];
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
        catch (FormatException)
        {
            GD.PushWarning($"Cinema: the text of '{line.Key}' does not take {args.Length} argument(s).");
            return format;
        }
    }

    /// <summary>The chronicle date of an entry: «Лето 1-го года, день 12».</summary>
    public static string Date(long year, int season, int dayOfSeason)
    {
        string name = season >= 0 && season < _seasonKeys.Length ? TranslationServer.Translate(_seasonKeys[season]).ToString() : "?";
        return string.Format(CultureInfo.InvariantCulture, TranslationServer.Translate(DateKey).ToString(), name, year + 1, dayOfSeason + 1);
    }

    // One entry of a key list: a key, or «count*key» shown as «count × name» (wave 2: the announced force of a raid).
    private static string Entry(string entry)
    {
        int star = entry.IndexOf('*', StringComparison.Ordinal);
        return star > 0 ? $"{entry[..star]} × {TranslationServer.Translate(entry[(star + 1)..])}" : TranslationServer.Translate(entry).ToString();
    }

    private static string Arg(TextArg arg) => arg.Kind switch
    {
        TextArgKind.Key => TranslationServer.Translate(arg.Value).ToString(),
        TextArgKind.KeyList => string.Join(", ", arg.Value.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(Entry)),
        TextArgKind.Clause => Clause(arg.Value),
        TextArgKind.ClauseList => string.Join(", ", arg.Value.Split(TextArg.ClauseSeparator, StringSplitOptions.RemoveEmptyEntries).Select(Clause)),
        _ => arg.Value,
    };

    // A clause: «key|arg1|arg2» — the text of the key with the translations of the rest as its arguments (concept rework step 1).
    private static string Clause(string value)
    {
        string[] parts = value.Split('|', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return string.Empty;
        }

        string format = TranslationServer.Translate(parts[0]).ToString();
        object[] args = [.. parts.Skip(1).Select(p => (object)TranslationServer.Translate(p).ToString())];
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
        catch (FormatException)
        {
            GD.PushWarning($"Cinema: the clause '{parts[0]}' does not take {args.Length} argument(s).");
            return format;
        }
    }
}
