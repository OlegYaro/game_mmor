using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Content;
using Core.Logging;
using Core.Sim;

namespace Core.Save;

/// <summary>
/// Writes and reads save files (ADR 0007, FR-SAVE-02, FR-SAVE-04). Writing is canonical: the same state always
/// gives the same bytes. Reading never throws for bad files; it returns a <see cref="SaveLoadResult"/> with an error.
/// </summary>
/// <remarks>Slots and autosave rotation (FR-SAVE-01) are built on top of this in M1.</remarks>
public static class SaveGame
{
    /// <summary>
    /// Upper bound for a decoded body; anything larger is treated as corrupt (decompression bomb guard). A save of today is
    /// tens of KiB, a 2048² game a few MiB: 64 MiB leaves a wide margin and keeps the JSON tree of the largest accepted body
    /// within a few hundred MiB (it was 512 MiB until 30.10.2026, robustness audit 4.1).
    /// </summary>
    public const int MaxBodyBytes = 64 * 1024 * 1024;

    /// <summary>Upper bound for a save file (or stream) as stored; a larger one is refused before it is read.</summary>
    public const int MaxFileBytes = 64 * 1024 * 1024;

    private const string CodecProperty = "codec";

    private static readonly JsonDocumentOptions _documentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    /// <summary>Encodes the current state of <paramref name="simulation"/> as a save file.</summary>
    /// <exception cref="InvalidOperationException">Called during a step.</exception>
    public static byte[] ToBytes(Simulation simulation, SaveWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        options ??= SaveWriteOptions.Default;
        SimulationState state = simulation.CaptureState();

        string codec = options.Indented ? SaveFormat.CodecJson : SaveFormat.CodecBrotliJson;
        byte[] header = JsonSerializer.SerializeToUtf8Bytes(SaveMapper.ToHeader(state, codec), SaveJsonContext.Default.SaveHeader);
        SaveJsonContext context = options.Indented ? SaveJsonContext.CreateIndented() : SaveJsonContext.Default;
        SaveBodyDto bodyDto = SaveMapper.ToBody(state, simulation.Content) with { Battles = simulation.World?.Combat.Battles.Write(simulation.Content) };
        if (simulation.World is { } world)
        {
            // Iteration 2 (Б10, Б20, Г7): the v25 tail blocks of the faction table, each only once it exists.
            bodyDto = bodyDto with
            {
                Factions = bodyDto.Factions with { Intel = world.Factions.Intel.Write(simulation.Content), TributeHolds = world.Factions.TributeHolds.Write(), CampGrowth = world.Factions.CampGrowth.Write(simulation), Horde = world.Factions.Horde.Write() },
                Engines = world.Engines.Write(simulation.Content), // wave 4a (Б14, Б15)
                Charter = world.Charter.Write(), // wave 4b (Г2)
                Tavern = world.Tavern.Write(), // wave 4b (Г4)
                EraFeast = world.EraFeast.Write(simulation.Content), // wave 4b (Г9)
                Scouting = world.Scouting.Write(simulation.Content), // wave 4b (Г3)
            };
        }

        byte[] body = JsonSerializer.SerializeToUtf8Bytes(bodyDto, context.SaveBodyDto);

        using var output = new MemoryStream();
        output.Write(header);
        output.WriteByte((byte)'\n');
        if (options.Indented)
        {
            output.Write(body);
        }
        else
        {
            output.Write(Compress(body));
        }

        return output.ToArray();
    }

    /// <summary>Writes a save of <paramref name="simulation"/> to <paramref name="output"/>.</summary>
    public static void Write(Simulation simulation, Stream output, SaveWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Write(ToBytes(simulation, options));
    }

    /// <summary>Writes a save of <paramref name="simulation"/> to <paramref name="path"/> atomically (<see cref="AtomicFile"/>).</summary>
    /// <exception cref="IOException">The file could not be written; an existing file at the path is unchanged.</exception>
    public static void WriteFile(Simulation simulation, string path, SaveWriteOptions? options = null) =>
        AtomicFile.WriteAllBytes(path, ToBytes(simulation, options));

    /// <summary>Reads a save from <paramref name="input"/> (to its end) and restores the simulation.</summary>
    /// <param name="input">Stream positioned at the start of the save.</param>
    /// <param name="content">Content to run the restored simulation with.</param>
    /// <param name="log">Log for the restored simulation; a default one when null.</param>
    public static SaveLoadResult Read(Stream input, ContentCatalog content, SimLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        byte[] data;
        try
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = input.Read(chunk)) > 0)
            {
                if (buffer.Length + read > MaxFileBytes)
                {
                    return Fail(SaveErrorKind.CorruptBody, $"Save is larger than {MaxFileBytes} bytes.");
                }

                buffer.Write(chunk, 0, read);
            }

            data = buffer.ToArray();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ObjectDisposedException)
        {
            return Fail(SaveErrorKind.Io, $"Cannot read save: {ex.Message}");
        }

        return Read(data, content, log, SaveMigrations.All);
    }

    /// <summary>Reads the save file at <paramref name="path"/> and restores the simulation.</summary>
    public static SaveLoadResult ReadFile(string path, ContentCatalog content, SimLog? log = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        byte[] data;
        string name = Path.GetFileName(path); // never the full path in a message: it holds the user's name (G2)
        try
        {
            long length = new FileInfo(path).Length;
            if (length > MaxFileBytes)
            {
                return Fail(SaveErrorKind.CorruptBody, $"Save '{name}' is {length} bytes, more than the {MaxFileBytes} a save may have.");
            }

            data = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            return Fail(SaveErrorKind.Io, $"Cannot read save '{name}': {ex.GetType().Name}");
        }

        return Read(data, content, log, SaveMigrations.All);
    }

    /// <summary>Reads a save held in memory and restores the simulation.</summary>
    public static SaveLoadResult Read(ReadOnlySpan<byte> data, ContentCatalog content, SimLog? log = null) =>
        Read(data, content, log, SaveMigrations.All);

    // Test hook: an explicit migration chain and target version. The one barrier of reading (robustness audit 4.1): any
    // exception the checks below do not expect is a refused file, never a crash of the game (marked Unexpected for the fuzz).
    internal static SaveLoadResult Read(ReadOnlySpan<byte> data, ContentCatalog content, SimLog? log,
        IReadOnlyList<ISaveMigration> migrations, int currentVersion = SaveFormat.CurrentVersion)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(migrations);
        if (data.Length > MaxFileBytes)
        {
            return Fail(SaveErrorKind.CorruptBody, $"Save is larger than {MaxFileBytes} bytes.");
        }

#pragma warning disable CA1031 // The barrier of reading: a damaged file must never crash the game; the failure is returned.
        try
        {
            return ReadChecked(data, content, log, migrations, currentVersion);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new SaveLoadResult(null, null, 0, new SaveError(SaveErrorKind.CorruptBody,
                $"Save cannot be read ({ex.GetType().Name} in {ex.TargetSite?.DeclaringType?.Name}.{ex.TargetSite?.Name}): {ex.Message}", Unexpected: true));
        }
#pragma warning restore CA1031
    }

    private static SaveLoadResult ReadChecked(ReadOnlySpan<byte> data, ContentCatalog content, SimLog? log,
        IReadOnlyList<ISaveMigration> migrations, int currentVersion)
    {

        // 1. Header line.
        int newline = data[..Math.Min(data.Length, SaveFormat.MaxHeaderBytes + 1)].IndexOf((byte)'\n');
        if (newline < 0)
        {
            return Fail(SaveErrorKind.InvalidHeader, "No header line found: not a save file, or the file is truncated.");
        }

        JsonObject? header;
        try
        {
            header = JsonNode.Parse(data[..newline], documentOptions: _documentOptions) as JsonObject;
        }
        catch (JsonException ex)
        {
            return Fail(SaveErrorKind.InvalidHeader, $"Header is not valid JSON: {ex.Message}");
        }

        if (header is null || !TryGetInt(header, SaveMigrator.VersionProperty, out int version))
        {
            return Fail(SaveErrorKind.InvalidHeader, "Header has no integer 'formatVersion'.");
        }

        if (version > currentVersion)
        {
            return Fail(SaveErrorKind.UnsupportedVersion,
                $"Save format v{version} is newer than this build supports (v{currentVersion}). Update the game to load it.", version);
        }

        if (header[CodecProperty] is not JsonValue codecValue || !codecValue.TryGetValue(out string? codec))
        {
            return Fail(SaveErrorKind.InvalidHeader, "Header has no string 'codec'.", version);
        }

        // 2. Body bytes to a JSON tree.
        ReadOnlySpan<byte> encoded = data[(newline + 1)..];
        byte[] bodyJson;
        switch (codec)
        {
            case SaveFormat.CodecBrotliJson:
                try
                {
                    bodyJson = Decompress(encoded);
                }
                catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException)
                {
                    // BrotliStream reports bad data as InvalidOperationException ("Decoder ran into invalid data").
                    return Fail(SaveErrorKind.CorruptBody, $"Body cannot be decompressed: {ex.Message}", version);
                }

                break;
            case SaveFormat.CodecJson:
                bodyJson = encoded.ToArray();
                break;
            default:
                return Fail(SaveErrorKind.UnknownCodec, $"Unknown body codec '{codec}'.", version);
        }

        JsonObject? body;
        try
        {
            body = JsonNode.Parse(bodyJson, documentOptions: _documentOptions) as JsonObject;
        }
        catch (JsonException ex)
        {
            return Fail(SaveErrorKind.CorruptBody, $"Body is not valid JSON: {ex.Message}", version);
        }

        if (body is null)
        {
            return Fail(SaveErrorKind.CorruptBody, "Body is not a JSON object.", version);
        }

        // 3. Migrations on the tree, then bind to the current-version DTOs.
        SaveHeader headerDto;
        SaveBodyDto bodyDto;
        try
        {
            SaveMigrator.Run(header, body, version, currentVersion, migrations);
            headerDto = header.Deserialize(SaveJsonContext.Default.SaveHeader)
                ?? throw new JsonException("Header is null.");
            bodyDto = body.Deserialize(SaveJsonContext.Default.SaveBodyDto)
                ?? throw new JsonException("Body is null.");
        }
        catch (MissingMigrationException ex)
        {
            return Fail(SaveErrorKind.MissingMigration, ex.Message, version);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or NullReferenceException
            or InvalidCastException or FormatException or OverflowException or ArgumentException or IndexOutOfRangeException
            or KeyNotFoundException)
        {
            // NotSupportedException: missing command 'kind'; the rest: the migrations walk the JsonNode tree with casts and
            // indices, so a tree of the wrong shape (a null, a string for a number, a short array) fails there by design.
            return Fail(SaveErrorKind.CorruptBody, $"Save does not match format v{currentVersion}: {ex.Message}", version);
        }

        // 4. The world is rebuilt from the seed, so the generator version must be one this build can run.
        bool hasWorld = bodyDto.Game is { MapSize: not 0 };
        if (!SaveFormat.IsLoadableWorldGenVersion(headerDto.WorldGenVersion)
            || (hasWorld && !WorldGen.WorldGenerator.IsSupportedVersion(headerDto.WorldGenVersion)))
        {
            return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.UnsupportedWorldGenVersion,
                $"Save was made with world generator v{headerDto.WorldGenVersion}; this build has v{SaveFormat.WorldGenVersion} and cannot rebuild that world."));
        }

        // 5. Restore; a game's map is regenerated and must hash to the saved map hash.
        try
        {
            SimulationState state = SaveMapper.ToState(headerDto, bodyDto, content);
            Simulation simulation = Simulation.Restore(content, state, log);
            if (Core.Battle.BattleTheatreState.Read(simulation, bodyDto.Battles) is { } battles)
            {
                return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.InvalidState, $"Save describes an invalid state: {battles}"));
            }

            if ((Core.Raids.IntelState.Read(simulation, bodyDto.Factions.Intel) ?? Core.Raids.TributeHoldState.Read(simulation, bodyDto.Factions.TributeHolds) ?? Core.Factions.CampGrowthState.Read(simulation, bodyDto.Factions.CampGrowth)
                ?? Core.Factions.HordeState.Read(simulation, bodyDto.Factions.Horde)) is { } factions)
            {
                return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.InvalidState, $"Save describes an invalid state: {factions}"));
            }

            if (Core.Siege.Engines.SiegeEngineState.Read(simulation, bodyDto.Engines) is { } engines)
            {
                return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.InvalidState, $"Save describes an invalid state: {engines}"));
            }

            // Wave 4b (Г3): the scouts out of the scout lodges, a v25 tail block read after the residents and the faction table.
            if (Core.Raids.ScoutingState.Read(simulation, bodyDto.Scouting) is { } scouting)
            {
                return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.InvalidState, $"Save describes an invalid state: {scouting}"));
            }

            // Wave 4b (Г2, Г4, Г9): the town hall's charter, the tavern and the feast of an era, each a v25 tail block.
            if ((Core.Buildings.CharterState.Read(simulation, bodyDto.Charter) ?? Core.Economy.TavernState.Read(simulation, bodyDto.Tavern)
                ?? Core.Heroes.EraFeastState.Read(simulation, bodyDto.EraFeast)) is { } ladder)
            {
                return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.InvalidState, $"Save describes an invalid state: {ladder}"));
            }

            return new SaveLoadResult(simulation, headerDto, version, null);
        }
        catch (WorldGenMismatchException ex)
        {
            return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.WorldGenMismatch, ex.Message));
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.InvalidState, $"Save describes an invalid state: {ex.Message}"));
        }
    }

    private static bool TryGetInt(JsonObject obj, string name, out int value)
    {
        value = 0;
        return obj[name] is JsonValue node && node.GetValueKind() == JsonValueKind.Number && node.TryGetValue(out value);
    }

    private static byte[] Compress(byte[] data)
    {
        var destination = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        if (!BrotliEncoder.TryCompress(data, destination, out int written, SaveFormat.BrotliQuality, SaveFormat.BrotliWindow))
        {
            throw new InvalidOperationException("Brotli compression failed.");
        }

        return destination.AsSpan(0, written).ToArray();
    }

    private static byte[] Decompress(ReadOnlySpan<byte> data)
    {
        using var input = new MemoryStream(data.ToArray(), writable: false);
        return Decompress(input);
    }

    /// <summary>Decodes a Brotli body from <paramref name="input"/>, refusing more than <see cref="MaxBodyBytes"/>.</summary>
    /// <exception cref="InvalidDataException">The body is larger than allowed.</exception>
    internal static byte[] Decompress(Stream input)
    {
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = brotli.Read(buffer)) > 0)
        {
            if (output.Length + read > MaxBodyBytes)
            {
                throw new InvalidDataException($"Decoded body exceeds {MaxBodyBytes} bytes.");
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    private static SaveLoadResult Fail(SaveErrorKind kind, string message, int version = 0) =>
        new(null, null, version, new SaveError(kind, message));
}
