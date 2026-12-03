using System.Globalization;
using Core.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Sim;

/// <summary>Run configuration from the command line and project settings.</summary>
public static class GameSettings
{
    /// <summary>World seed used when neither <c>--seed=N</c> nor the project setting is given.</summary>
    public const ulong DefaultSeed = 12345;

    /// <summary>Project setting that holds the default seed.</summary>
    public const string SeedSetting = "game/world_seed";

    /// <summary>Command-line flag that skips the menu and starts a new game at once.</summary>
    public const string AutoStartArg = "--autostart";

    /// <summary>Dev flag (with <c>--autostart</c>): builds a fortified town and starts a test siege, the game stays playable.</summary>
    public const string DevSiegeArg = "--dev-siege";

    private const string SeedArgPrefix = "--seed=";
    private const string SizeArgPrefix = "--size=";
    private const string DifficultyArgPrefix = "--difficulty=";
    private const string UiShotsArgPrefix = "--ui-shots=";
    private const string UiShotsSceneArgPrefix = "--ui-shots-scene=";
    private const string UiThemeArgPrefix = "--ui-theme=";

    /// <summary>Real filesystem folder for saves (<c>user://saves</c>).</summary>
    public static string SaveDirectory => ProjectSettings.GlobalizePath("user://saves");

    /// <summary>
    /// True for a run no person watches as a game: the smoke test (<c>--smoke</c>) or the review screenshots
    /// (<c>--ui-shots=DIR</c>). The cinema stays silent there unless a check turns it on (ADR 0019).
    /// </summary>
    public static bool IsAutomatedRun => OS.GetCmdlineUserArgs().Contains("--smoke") || UiShotsDir is not null;

    /// <summary>True when launched with <c>-- --autostart</c>.</summary>
    public static bool AutoStart => OS.GetCmdlineUserArgs().Contains(AutoStartArg);

    /// <summary>True when launched with <c>-- --autostart --dev-siege</c>.</summary>
    public static bool DevSiege => OS.GetCmdlineUserArgs().Contains(DevSiegeArg);

    /// <summary>Folder for the UI review screenshots from <c>-- --ui-shots=DIR</c> (with <c>--autostart</c>), or null.</summary>
    public static string? UiShotsDir => ArgValue(UiShotsArgPrefix) is { Length: > 0 } dir ? dir : null;

    /// <summary>
    /// Which set of review screenshots <c>-- --ui-shots-scene=NAME</c> asks for: <c>ui</c> (the default, every panel),
    /// <c>forts</c> (walls, gates, towers, stairs, a garrison on a tower, drilling guards; ADR 0010), <c>rotation</c> or
    /// <c>atmo</c> (a town of a hundred residents in every look of the atmosphere, with frame times; ADR 0016), <c>life</c>, <c>cinema</c>,
    /// <c>war</c> or <c>winter</c> (the first winter, era limits, luxury, the caravan's market, cold houses; ADR 0024).
    /// </summary>
    public static string UiShotsScene => ArgValue(UiShotsSceneArgPrefix) is { Length: > 0 } scene ? scene : "ui";

    /// <summary>
    /// The interface style asked for by <c>-- --ui-theme=crystal|parchment</c> (UI v2 wave 1: the review shots render both), or null
    /// without the flag or with an unknown id. It wins over the player's setting for this run and is never saved.
    /// </summary>
    public static UiStyleId? UiThemeOverride => ArgValue(UiThemeArgPrefix) is { Length: > 0 } id
        && UiPrefs.Styles.Any(s => UiPrefs.Id(s) == id.Trim().ToLowerInvariant())
            ? UiPrefs.StyleOr(id, UiStyleId.Crystal)
            : null;

    /// <summary>Seed from <c>-- --seed=N</c> (a number or any text), else the <c>game/world_seed</c> project setting, else <see cref="DefaultSeed"/>.</summary>
    public static ulong ResolveSeed()
    {
        string? cli = ArgValue(SeedArgPrefix);
        if (cli is not null && SeedText.TryParse(cli, out ulong fromCli))
        {
            return fromCli;
        }

        if (ProjectSettings.HasSetting(SeedSetting)
            && ulong.TryParse(ProjectSettings.GetSetting(SeedSetting).AsString(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong configured))
        {
            return configured;
        }

        return DefaultSeed;
    }

    /// <summary>New game parameters from <c>--seed</c>, <c>--size</c> (default <see cref="NewGameOptions.DefaultMapSize"/>, 2048) and <c>--difficulty</c> (default normal).</summary>
    public static NewGameOptions ResolveNewGameOptions()
    {
        int size = NewGameOptions.DefaultMapSize;
        string? sizeText = ArgValue(SizeArgPrefix);
        if (sizeText is not null && int.TryParse(sizeText, NumberStyles.None, CultureInfo.InvariantCulture, out int parsedSize))
        {
            size = parsedSize;
        }

        Difficulty difficulty = Difficulty.Normal;
        string? difficultyText = ArgValue(DifficultyArgPrefix);
        if (difficultyText is not null && DifficultyNames.TryParse(difficultyText, out Difficulty parsed))
        {
            difficulty = parsed;
        }

        return new NewGameOptions(ResolveSeed(), size, difficulty);
    }

    private static string? ArgValue(string prefix)
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith(prefix, StringComparison.Ordinal))
            {
                return arg[prefix.Length..];
            }
        }

        return null;
    }
}
