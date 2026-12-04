using Core.Content;

namespace Game.World;

/// <summary>
/// Q14 (A1-36): the "juice" of a construction, plain C# without Godot (the tests link it). A finished construction or upgrade
/// gives the building a short squash-and-stretch from the ground («хлопок»), a ring of dust and the words of what it gave the
/// town over the roof («+2 места»); every new stage of a construction (stakes, planks, scaffolding) a small bounce. Only the
/// look: the numbers below are not balance.
/// </summary>
public static class BuildJuice
{
    /// <summary>Seconds the squash-and-stretch of a finished building lasts.</summary>
    public const double PopSeconds = 0.5;

    /// <summary>Seconds the dust ring and the words over the roof last.</summary>
    public const double LabelSeconds = 1.8;

    /// <summary>Height change at the top of the bounce of a finished building (a fraction of its height).</summary>
    public const double FinishAmplitude = 0.14;

    /// <summary>Height change at the top of the bounce of a new construction stage.</summary>
    public const double StageAmplitude = 0.06;

    /// <summary>Puffs of the dust ring around the footprint.</summary>
    public const int DustPuffs = 10;

    /// <summary>Translation key of the words for gained resident places (<c>{0}</c> is the number).</summary>
    public const string PlacesKey = "ui.fx.build.places";

    /// <summary>Translation key of the words for gained storage room, in units (<c>{0}</c> is the number).</summary>
    public const string StorageKey = "ui.fx.build.storage";

    /// <summary>Translation key of the words of a finished building that gives no number.</summary>
    public const string DoneKey = "ui.fx.build.done";

    /// <summary>
    /// The scale (width, height) of the sprite <paramref name="age"/> seconds into a bounce of <paramref name="amplitude"/>: it
    /// stretches up, squashes, settles back to 1 by <see cref="PopSeconds"/>; the width moves against the height (the volume stays).
    /// </summary>
    public static (double X, double Y) Scale(double age, double amplitude)
    {
        if (age < 0 || age >= PopSeconds)
        {
            return (1, 1);
        }

        double t = age / PopSeconds;
        double y = 1 + (amplitude * Math.Sin(3 * Math.PI * t) * (1 - t));
        return (1 - ((y - 1) * 0.5), y);
    }

    /// <summary>
    /// What a finished <paramref name="level"/> of <paramref name="def"/> gave the town, as a translation key and its number: the
    /// resident places it added, else the storage room in units, else <see cref="DoneKey"/> with 0.
    /// </summary>
    public static (string Key, int Count) GainOf(BuildingDef def, int level)
    {
        ArgumentNullException.ThrowIfNull(def);
        int index = Math.Clamp(level, 1, def.Levels.Count) - 1;
        BuildingLevelDef now = def.Levels[index];
        BuildingLevelDef? before = index > 0 ? def.Levels[index - 1] : null;
        int places = now.Capacity - (before?.Capacity ?? 0);
        if (places > 0)
        {
            return (PlacesKey, places);
        }

        int storage = now.Storage - (before?.Storage ?? 0);
        return storage > 0 ? (StorageKey, storage) : (DoneKey, 0);
    }

    /// <summary>
    /// Offset (in footprint half-widths, x right and y down on the 2:1 ground) of dust puff <paramref name="index"/> of
    /// <see cref="DustPuffs"/>, <paramref name="t"/> (0..1) into its flight: it starts at the footprint's rim and drifts out.
    /// </summary>
    public static (double X, double Y) PuffAt(int index, double t)
    {
        double angle = (2 * Math.PI * index / DustPuffs) + (index % 2 == 0 ? 0 : 0.3);
        double reach = 0.9 + (0.6 * Math.Sqrt(Math.Clamp(t, 0, 1)));
        return (Math.Cos(angle) * reach, Math.Sin(angle) * reach * 0.5);
    }
}
