namespace Core.Save;

/// <summary>
/// Constants of the save file container (ADR 0007, ADR 0040).
/// </summary>
/// <remarks>
/// <para>Layout: line 1 is the header, a compact UTF-8 JSON object (<see cref="SaveHeader"/>) followed by
/// <c>'\n'</c>. Compact JSON never contains a raw newline, so the first <c>'\n'</c> always ends the header. The rest
/// of the file is the body (<see cref="SaveBodyDto"/>) encoded as the header's <c>codec</c> says.</para>
/// <para>Until the first public build the format has no migrations (ADR 0040): a change of the body or the header changes
/// the format in place, or bumps <see cref="CurrentVersion"/> when the owner asks for it (v101), and the golden sample of the
/// current format is made again (<c>UPDATE_GOLDEN=1</c>); an older file is refused, never migrated. From the first
/// public build on, every change bumps <see cref="CurrentVersion"/> and comes with a migration from the previous version and
/// a sample file of it, as ADR 0007 says.</para>
/// </remarks>
public static class SaveFormat
{
    /// <summary>
    /// Format version written and read by this build. A file of any other version is refused: a newer one with
    /// <see cref="SaveErrorKind.UnsupportedVersion"/>, an older one with <see cref="SaveErrorKind.OldFormat"/>.
    /// </summary>
    /// <remarks>
    /// The format was reset on 03.12.2026 (concept rework step 2, wave 2.1, ADR 0040): the versions 1 to 25 and their chain
    /// of 24 migrations are gone, and the number jumped to 100 so that it never meets an old one. Files of the versions
    /// below 100 were written by the builds before the reset and do not open. v101 (step 2 wave 2.3в, 03.12.2026, one
    /// production knob): the trades' "want N" (<c>settlement.wants</c>), the workshops' order (<c>ordered</c>,
    /// <c>remaining</c>) and keep (<c>workshopKeep</c>) are gone; a v100 file is refused like any older one, without a migration.
    /// v102 (step 2 wave 2.3г, 03.12.2026, storage in units): the <c>storageFilter</c> components, <c>settlement.yard</c>, the
    /// <c>tidy</c> job and the <c>yard</c> reservation layer left the format; a v101 file is refused like any older one.
    /// v103 (step 2 wave 2.4a, 04.12.2026, CUT-14): the neighbours' orders (<c>factions.orders</c>), the allies' help
    /// (<c>factions.allyHelps</c>) and the commands <c>order_deliver</c> and <c>buy_engine_blueprint</c> left the format.
    /// v104 (step 2 wave 2.4б, 04.12.2026, CUT-13): the settlements' specialists (<c>factions.specialists</c>), the specialists of
    /// the markets and the caravans and the commands <c>hire_specialist</c> and <c>poach</c> left the format (the blacksmith and
    /// the healer learn in their building; the days learned are the resident's <c>trainCycles</c>); a v103 file is refused.
    /// v105 (step 2 wave 2.5, 04.12.2026, CUT-27): one arc «Летопись в трёх актах» for every party — the chief's goal
    /// (<c>chief.goal</c>) and the command <c>choose_goal</c> left the format, <c>chief.milestone</c> counts the arc's milestones; a
    /// v104 file is refused.
    /// </remarks>
    public const int CurrentVersion = 105;

    /// <summary>Date of the format reset (ADR 0040), for logs and the player's message about an old file.</summary>
    public const string ResetDate = "03.12.2026";

    /// <summary>Name of the header's version member.</summary>
    public const string VersionProperty = "formatVersion";

    /// <summary>True when a file of format <paramref name="version"/> was written before the format reset (ADR 0040).</summary>
    public static bool IsResetVersion(int version) => version < CurrentVersion;

    /// <summary>
    /// Version of the world generator the save's seed must be fed to (ADR 0006), written into every new header. It is
    /// <see cref="WorldGen.WorldGenerator.Version"/>: loading regenerates the map from the seed with that generator.
    /// </summary>
    public const int WorldGenVersion = WorldGen.WorldGenerator.Version;

    /// <summary>
    /// <c>worldGenVersion</c> of saves without a world (a simulation core only, as the tests make): they keep loading as such.
    /// Any other value that this build's generator cannot reproduce is rejected with
    /// <see cref="SaveErrorKind.UnsupportedWorldGenVersion"/>.
    /// </summary>
    public const int NoWorldGenVersion = 0;

    /// <summary>True when a save with header <c>worldGenVersion</c> = <paramref name="worldGenVersion"/> can be loaded.</summary>
    public static bool IsLoadableWorldGenVersion(int worldGenVersion) =>
        worldGenVersion == NoWorldGenVersion || WorldGen.WorldGenerator.IsSupportedVersion(worldGenVersion);

    /// <summary>Codec of normal saves: canonical compact JSON, Brotli-compressed.</summary>
    public const string CodecBrotliJson = "json-brotli";

    /// <summary>Codec of developer saves (<see cref="SaveWriteOptions.Indented"/>): indented JSON, uncompressed.</summary>
    public const string CodecJson = "json";

    /// <summary>Recommended file extension.</summary>
    public const string FileExtension = ".sav";

    /// <summary>Longest header line accepted; anything longer is not a save file.</summary>
    public const int MaxHeaderBytes = 4096;

    /// <summary>Brotli quality (0–11). 5 balances speed and size (docs/research/save-format.md).</summary>
    internal const int BrotliQuality = 5;

    /// <summary>Brotli window (log2 of bytes). Fixed so output does not depend on encoder defaults.</summary>
    internal const int BrotliWindow = 22;
}
