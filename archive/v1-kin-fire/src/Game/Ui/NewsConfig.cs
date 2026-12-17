using Game.Sim;

namespace Game.Ui;

/// <summary>
/// The levels of the news feed (<c>data/ui/news.json</c>, <see cref="NewsFile"/>), read once. The file ships with the game and the
/// tests check it, so a missing or broken file is a bug: it throws with the reason instead of falling back to levels nobody chose.
/// </summary>
public static class NewsConfig
{
    private static NewsFile? _shared;

    /// <summary>The file.</summary>
    public static NewsFile Shared => _shared ??= Load();

    private static NewsFile Load()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{NewsFile.Folder}/{NewsFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        if (text.Length == 0)
        {
            throw new InvalidDataException($"The news levels {path} cannot be read.");
        }

        return NewsFile.Parse(text);
    }
}
