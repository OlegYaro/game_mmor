using Game.Sim;
using Godot;

namespace Game.Ui.Hints;

/// <summary>
/// What the player has already been shown (the hints of the first raid, В16) in <c>user://hints.cfg</c>: per player, not per game
/// save, so a new game does not teach the same thing twice. Its own file, because <c>UserSettings.Save</c> rewrites
/// <c>settings.cfg</c> whole. Failures never throw: a fresh state is used and the problem is logged as a warning.
/// </summary>
public static class HintStore
{
    private const string FilePath = "user://hints.cfg";
    private const string Section = "hints";
    private const string EnabledKey = "enabled";
    private const string ShownKey = "shown";

    private static HintsFile? _file;
    private static HintState? _state;

    /// <summary>The hints (<c>data/ui/hints.json</c>), read once; a missing or broken file is a bug and throws with the reason.</summary>
    public static HintsFile File => _file ??= LoadFile();

    /// <summary>What was shown so far.</summary>
    public static HintState State => _state ??= LoadState();

    /// <summary>Turns the hints on or off and saves.</summary>
    public static void SetEnabled(bool on)
    {
        _state = State with { Enabled = on };
        Save();
    }

    /// <summary>Remembers that hint <paramref name="id"/> was shown and saves.</summary>
    public static void MarkShown(string id)
    {
        _state = State.With(id);
        Save();
    }

    /// <summary>Forgets everything (for the smoke tests and the screenshots).</summary>
    public static void Reset()
    {
        _state = HintState.Fresh;
        Save();
    }

    private static HintsFile LoadFile()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{HintsFile.Folder}/{HintsFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        if (text.Length == 0)
        {
            throw new InvalidDataException($"The hints {path} cannot be read.");
        }

        return HintsFile.Parse(text);
    }

    private static HintState LoadState()
    {
        var config = new ConfigFile();
        Error error = config.Load(FilePath);
        if (error != Error.Ok)
        {
            if (error != Error.FileNotFound)
            {
                GD.PushWarning($"Cannot read {FilePath}: {error}. Using defaults.");
            }

            return HintState.Fresh;
        }

        bool enabled = config.GetValue(Section, EnabledKey, true).AsBool();
        var shown = new HashSet<string>(config.GetValue(Section, ShownKey, new Godot.Collections.Array<string>()).AsGodotArray<string>(), StringComparer.Ordinal);
        return new HintState(enabled, shown);
    }

    private static void Save()
    {
        var config = new ConfigFile();
        config.SetValue(Section, EnabledKey, State.Enabled);
        config.SetValue(Section, ShownKey, new Godot.Collections.Array<string>(State.Shown));
        Error error = config.Save(FilePath);
        if (error != Error.Ok)
        {
            GD.PushWarning($"Cannot write {FilePath}: {error}.");
        }
    }
}
