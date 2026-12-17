using System.Globalization;

namespace Game.Cinema;

/// <summary>One picture of the family album («Альбом рода», VIS-34): the tick it was taken, its number within that tick, its file.</summary>
/// <param name="Tick">The simulation tick of the picture.</param>
/// <param name="Index">The number of the picture within its tick (the photo mode can take several while the game is paused).</param>
/// <param name="Path">The full path of the PNG.</param>
public sealed record AlbumShot(long Tick, int Index, string Path);

/// <summary>
/// The rules of the family album (VIS-34): a game keeps its pictures in a folder next to the saves, beside the chronicle
/// (<see cref="FolderName"/>, keyed like <see cref="Chronicle.FileName"/> by the seed and the map size), one PNG of
/// <see cref="Width"/>×<see cref="Height"/> per picture, named by its tick (<see cref="FileName"/>), so the album is read back from
/// the folder alone and a loaded past hides the pictures taken after it (<see cref="List"/>). The frame of the screen is cut to the
/// largest centred 16:9 rectangle (<see cref="Crop"/>) before it is scaled. Not simulation state: no save, no hash. Godot-free (tested).
/// </summary>
public static class AlbumRules
{
    /// <summary>Width of a picture in pixels.</summary>
    public const int Width = 960;

    /// <summary>Height of a picture in pixels.</summary>
    public const int Height = 540;

    /// <summary>Most pictures the album lists (the newest); older files stay on the disk.</summary>
    public const int Limit = 60;

    private const string Prefix = "shot_";
    private const string Extension = ".png";

    /// <summary>The album folder of a game: <c>album_&lt;seed&gt;_&lt;size&gt;</c>.</summary>
    public static string FolderName(ulong seed, int mapSize) => string.Create(CultureInfo.InvariantCulture, $"album_{seed}_{mapSize}");

    /// <summary>The file of picture <paramref name="index"/> taken at <paramref name="tick"/>: <c>shot_0000001234_00.png</c>.</summary>
    public static string FileName(long tick, int index) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}{Math.Max(0, tick):D10}_{Math.Max(0, index):D2}{Extension}");

    /// <summary>Reads the tick and the number back from a file name made by <see cref="FileName"/>; false for any other file.</summary>
    public static bool TryParse(string fileName, out long tick, out int index)
    {
        tick = 0;
        index = 0;
        if (string.IsNullOrEmpty(fileName) || !fileName.StartsWith(Prefix, StringComparison.Ordinal)
            || !fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string core = fileName[Prefix.Length..^Extension.Length];
        int bar = core.IndexOf('_', StringComparison.Ordinal);
        return bar > 0
            && long.TryParse(core[..bar], NumberStyles.None, CultureInfo.InvariantCulture, out tick)
            && int.TryParse(core[(bar + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }

    /// <summary>The largest centred 16:9 rectangle of a <paramref name="width"/>×<paramref name="height"/> frame.</summary>
    public static (int X, int Y, int W, int H) Crop(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return (0, 0, 0, 0);
        }

        if ((long)width * 9 >= (long)height * 16)
        {
            int w = (int)((long)height * 16 / 9);
            return ((width - w) / 2, 0, w, height);
        }

        int h = (int)((long)width * 9 / 16);
        return (0, (height - h) / 2, width, h);
    }

    /// <summary>
    /// The album of a folder's files: the pictures made by <see cref="FileName"/> up to tick <paramref name="upTo"/> (a loaded past
    /// does not show what was taken after it), oldest first, at most the newest <see cref="Limit"/>.
    /// </summary>
    public static List<AlbumShot> List(IEnumerable<string> paths, long upTo)
    {
        ArgumentNullException.ThrowIfNull(paths);
        List<AlbumShot> shots = [];
        foreach (string path in paths)
        {
            if (TryParse(System.IO.Path.GetFileName(path), out long tick, out int index) && tick <= upTo)
            {
                shots.Add(new AlbumShot(tick, index, path));
            }
        }

        shots.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Index.CompareTo(b.Index));
        if (shots.Count > Limit)
        {
            shots.RemoveRange(0, shots.Count - Limit);
        }

        return shots;
    }

    /// <summary>The number the next picture taken at <paramref name="tick"/> gets: one past the highest already taken then.</summary>
    public static int NextIndex(IEnumerable<AlbumShot> shots, long tick)
    {
        ArgumentNullException.ThrowIfNull(shots);
        int next = 0;
        foreach (AlbumShot shot in shots)
        {
            if (shot.Tick == tick)
            {
                next = Math.Max(next, shot.Index + 1);
            }
        }

        return next;
    }
}
