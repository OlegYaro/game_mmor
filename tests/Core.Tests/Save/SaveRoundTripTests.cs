using System.Text;
using System.Text.Json.Nodes;
using Core.Save;
using Core.Sim;
using Core.Tests.Replay;
using Core.Tests.Sim;

namespace Core.Tests.Save;

/// <summary>
/// The save format after its reset of 03.12.2026 (ADR 0040, step 2 wave 2.1; v101 since step 2 wave 2.3в, v102 since wave 2.3г, v103
/// since wave 2.4a, v104 since wave 2.4b, v105 since wave 2.5). There is one golden sample, of the current format (<c>Golden/save_v105.sav</c>): it loads, keeps its frozen tick and map, and saves to the same bytes again, so a change of the
/// format shows up here and the sample is made again on purpose (<c>UPDATE_GOLDEN=1</c>). A file of any format before the reset is
/// refused with <see cref="SaveErrorKind.OldFormat"/> at its header, without decoding the body, whatever slot it lies in (manual,
/// autosave, crash). The round trip "write → read → the same hashes and bytes, and the same game on" runs over the slices of a game
/// (<see cref="SaveTestData.Slices"/>) and several seeds of a busy core.
/// </summary>
public sealed class SaveRoundTripTests
{
    /// <summary>File name of the golden sample of the current format.</summary>
    public static string GoldenSample { get; } = $"save_v{SaveFormat.CurrentVersion}.sav";

    /// <summary>The names of the slices of a game, for the round trip theory.</summary>
    public static TheoryData<string> SliceNames => [.. SaveTestData.Slices.Keys];

    // Frozen together with save_v105.sav (read once from the file made on 03.12.2026, never from today's code). Made again only
    // with the file, on purpose (UPDATE_GOLDEN=1), when the format or the chief's game changes. Step 3a, wave 3а.5: the map hash of
    // generator v9 (the good land; v8: 19b0114fc36d854f).
    private const long FrozenTick = 397;
    private const string FrozenMapHash = "61e28cd4d9f8f5c3";

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheGoldenSampleOfTheCurrentFormatLoadsAndSavesTheSameBytesAgain()
    {
        byte[] bytes = Golden();

        SaveLoadResult result = SaveGame.Read(bytes, SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(SaveFormat.CurrentVersion, result.SourceFormatVersion);
        Assert.Equal(SaveFormat.CurrentVersion, result.Header!.FormatVersion);
        Assert.Equal(SaveTestData.ChiefSliceSeed, result.Header.Seed);
        Simulation sim = result.Simulation!;
        Assert.Equal(FrozenTick, sim.Tick);
        Assert.Equal(FrozenMapHash, Core.Content.ContentHash.Format(sim.World!.MapHash));
        Assert.True(sim.World.Chief.Fame >= 160);
        Assert.Equal(3, sim.World.Chief.Talents.Count);

        // The format is canonical: the loaded game writes the very bytes of the file (a change of the format fails here).
        Assert.Equal(bytes, SaveGame.ToBytes(sim));
        sim.Step(20);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData(1)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(99)]
    [InlineData(100)] // step 2 wave 2.3в: the "want N" and the workshop orders left the format without a migration
    [InlineData(101)] // step 2 wave 2.3г: the storage filters, the yards and the "tidy" job left the format without a migration
    [InlineData(102)] // step 2 wave 2.4a: the neighbours' orders, the allies' help and their two commands left the format
    [InlineData(103)] // step 2 wave 2.4b: the hired and poached specialists, their two commands and the markets' specialist stock left the format
    [InlineData(104)] // step 2 wave 2.5: the party's goal and its command left the format (one arc for every party)
    [InlineData(0)]
    [InlineData(-3)]
    public void AFileOfAFormatBeforeTheResetIsRefusedAsOldWithoutAParseError(int version)
    {
        byte[] old = WithVersion(Golden(), version);

        SaveLoadResult result = SaveGame.Read(old, SimTestData.Real);

        Assert.False(result.Succeeded);
        Assert.Null(result.Simulation);
        Assert.Null(result.Header);
        Assert.Equal(version, result.SourceFormatVersion);
        Assert.Equal(SaveErrorKind.OldFormat, result.Error!.Kind);
        Assert.False(result.Error.Unexpected);
        Assert.Contains("old build", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(SaveFormat.ResetDate, result.Error.Message, StringComparison.Ordinal);
        Assert.True(SaveFormat.IsResetVersion(version));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void AnOldFileWithAGarbledBodyIsStillRefusedAsOld()
    {
        byte[] old = WithVersion(Golden(), 25);
        int newline = Array.IndexOf(old, (byte)'\n');
        byte[] garbled = [.. old.AsSpan(0, newline + 1), .. "not a body at all"u8.ToArray()];

        SaveLoadResult result = SaveGame.Read(garbled, SimTestData.Real);

        Assert.Equal(SaveErrorKind.OldFormat, result.Error!.Kind);
        Assert.False(result.Error.Unexpected);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-01")]
    [Trait("Req", "FR-SAVE-02")]
    public void OldFilesInAManualSlotAnAutosaveAndTheCrashSlotAreListedAsOldAndRefusedOnLoad()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"core-tests-old-saves-{Environment.ProcessId}");
        try
        {
            Directory.CreateDirectory(dir);
            var slots = new SaveSlots(dir, SimTestData.Real.Saves, SimTestData.Real.Time);
            byte[] old = WithVersion(Golden(), 25);
            SaveSlotId[] ids = [new(SaveSlotKind.Manual, 1), new(SaveSlotKind.Auto, 1), SaveSlotId.CrashSlot];
            foreach (SaveSlotId id in ids)
            {
                File.WriteAllBytes(slots.PathOf(id), old);
            }

            IReadOnlyList<SaveSlotEntry> list = slots.List();

            Assert.Equal(ids.Length, list.Count);
            Assert.All(list, e => Assert.True(e is { IsReadable: false, OldFormat: true, Info: null }, e.ToString()));
            Assert.All(list, e => Assert.Contains(SaveFormat.ResetDate, e.Error, StringComparison.Ordinal));
            Assert.Null(SaveSlots.FindNewest(list));
            foreach (SaveSlotId id in ids)
            {
                SaveLoadResult loaded = slots.Load(id, SimTestData.Real);
                Assert.Equal(SaveErrorKind.OldFormat, loaded.Error!.Kind);
                Assert.Null(loaded.Simulation);
            }

            // A good save next to them is the one «Продолжить» loads; the old ones stay listed and can be deleted.
            Assert.True(slots.SaveManual(SaveGame.Read(Golden(), SimTestData.Real).Simulation!, new SaveSlotId(SaveSlotKind.Manual, 2)).Succeeded);
            Assert.Equal(new SaveSlotId(SaveSlotKind.Manual, 2), SaveSlots.FindNewest(slots.List())!.Id);
            Assert.True(slots.Delete(ids[0]).Succeeded);
            Assert.DoesNotContain(slots.List(), e => e.Id == ids[0]);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    [MemberData(nameof(SliceNames))]
    public void ASliceOfAGameSavesLoadsWithTheSameHashesAndGoesOnTickForTick(string slice)
    {
        Simulation sim = SaveTestData.Slices[slice]();
        RoundTrip(sim, ticks: 300);
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "NFR-04")]
    [InlineData(1UL)]
    [InlineData(0xBEEFUL)]
    [InlineData(0x5EEDUL)]
    [InlineData(ulong.MaxValue)]
    public void ABusyCoreOfAnySeedSavesLoadsWithTheSameHashesAndGoesOnTickForTick(ulong seed)
    {
        RoundTrip(SaveTestData.BuildBusy(seed), ticks: 100);
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "NFR-04")]
    [InlineData(0xF06UL)]
    [InlineData(0x1234_5678UL)]
    [InlineData(7UL)]
    public void ANewWorldOfAnySeedSavesLoadsWithTheSameHashesAndGoesOnTickForTick(ulong seed)
    {
        RoundTrip(SaveTestData.BuildWorld(seed), ticks: 200);
    }

    // Write → read: the same hashes, the same bytes (compact and indented); then both games go on alike and save alike.
    private static void RoundTrip(Simulation sim, int ticks)
    {
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        byte[] indented = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        Assert.Equal(bytes, SaveGame.ToBytes(SaveGame.Read(indented, sim.Content).Simulation!));

        for (int i = 1; i <= ticks; i++)
        {
            sim.Step();
            copy.Step();
            if (i % 50 == 0)
            {
                Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
            }
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(copy));
    }

    // The golden sample; with UPDATE_GOLDEN=1 (never in CI) it is written again from the chief's game first (ADR 0040: the sample of
    // the current format is made again whenever the format changes; FrozenTick and FrozenMapHash are then read from the new file).
    private static byte[] Golden()
    {
        string path = GoldenFiles.PathOf(GoldenSample);
        if (GoldenFiles.MayCreateSamples)
        {
            lock (_writeLock)
            {
                if (!_written)
                {
                    Directory.CreateDirectory(GoldenFiles.Directory);
                    File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildGoldenSample()));
                    _written = true;
                }
            }
        }

        return GoldenFiles.ReadBytes(GoldenSample);
    }

    private static readonly object _writeLock = new();
    private static bool _written;

    // The bytes of `save` with the header's format version set to `version`.
    private static byte[] WithVersion(byte[] save, int version)
    {
        int newline = Array.IndexOf(save, (byte)'\n');
        JsonObject header = JsonNode.Parse(save.AsSpan(0, newline))!.AsObject();
        header[SaveFormat.VersionProperty] = version;
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString()), .. save.AsSpan(newline)];
    }
}
