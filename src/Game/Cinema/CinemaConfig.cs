using Game.Sim;
using Godot;

namespace Game.Cinema;

/// <summary>
/// The cinema and interface data of the running game (<c>data/ui/cinema.json</c>, ADR 0019), read once. A missing or invalid
/// file is not fatal: it is logged, the interface keeps the classic look and the director stays silent.
/// </summary>
public static class CinemaConfig
{
    private static CinemaFile? _shared;
    private static string _error = string.Empty;
    private static bool _loaded;

    /// <summary>The data, or null when it could not be read (see <see cref="Error"/>).</summary>
    public static CinemaFile? Shared
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                _shared = Load(out _error);
                if (_shared is null)
                {
                    GD.PushWarning("Cinema: " + _error + " The interface keeps the classic look and there are no scenes.");
                }
            }

            return _shared;
        }
    }

    /// <summary>Why the data could not be read; empty when it was.</summary>
    public static string Error
    {
        get
        {
            _ = Shared;
            return _error;
        }
    }

    // The file from the data folder (the root data/ in a dev run, res://data in an export).
    private static CinemaFile? Load(out string error)
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{CinemaFile.Folder}/{CinemaFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        if (text.Length == 0)
        {
            error = $"cannot read {path}.";
            return null;
        }

        try
        {
            error = string.Empty;
            return CinemaFile.Parse(text);
        }
        catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException)
        {
            error = e.Message;
            return null;
        }
    }
}
