using System.Text;
using Core.Save;
using Core.Tests.Sim;

namespace Core.Tests.Save;

/// <summary>
/// <see cref="SaveSlots.TryReadInfo(ReadOnlySpan{byte}, int, out SaveInfo?, out string?)"/> reads the slot list's header and tick
/// from files the player may have damaged or edited; it "never throws for bad data" (test audit 30.10.2026: its error branches and a
/// garbage sweep had no test). A file of a build before the format reset of 03.12.2026 (ADR 0040) is named as such, its body unread.
/// </summary>
public sealed class SaveInfoReaderTests
{
    private const int TicksPerDay = 600;

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData("{\"codec\":\"json\",\"seed\":1}\n{}", "formatVersion")]
    [InlineData("{\"formatVersion\":102,\"seed\":1}\n{}", "codec")]
    [InlineData("{\"formatVersion\":102,\"codec\":\"json\"}\n{}", "seed")]
    [InlineData("{\"formatVersion\":102,\"codec\":\"json\",\"seed\":-5}\n{\"tick\":1}", "seed")]
    [InlineData("{\"formatVersion\":99999,\"codec\":\"json\",\"seed\":1}\n{\"tick\":1}", "newer")]
    [InlineData("{\"formatVersion\":102,\"codec\":\"zip\",\"seed\":1}\n{\"tick\":1}", "codec")]
    [InlineData("{\"formatVersion\":102,\"codec\":\"json\",\"seed\":1}\n{\"tick\":-1}", "tick")]
    [InlineData("{\"formatVersion\":102,\"codec\":\"json\",\"seed\":1}\n{\"tick\":\"7\"}", "tick")]
    [InlineData("{\"formatVersion\":102,\"codec\":\"json\",\"seed\":1}\n[1,2]", "tick")]
    [InlineData("{\"formatVersion\":102,\"codec\":\"json\",\"seed\":1}\n{not json", "")]
    [InlineData("[1]\n{}", "Header")]
    [InlineData("no newline at all", "header")]
    public void DamagedHeadersAndBodiesGiveAnErrorNotAnException(string text, string mention)
    {
        bool ok = SaveSlots.TryReadInfo(Encoding.UTF8.GetBytes(text), TicksPerDay, out SaveInfo? info, out string? error, out bool oldFormat);

        Assert.False(ok, text);
        Assert.Null(info);
        Assert.False(oldFormat);
        Assert.False(string.IsNullOrEmpty(error));
        Assert.Contains(mention, error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData("{\"formatVersion\":25,\"codec\":\"json-brotli\",\"seed\":1}\nnot brotli at all")]
    [InlineData("{\"formatVersion\":1,\"codec\":\"json\",\"seed\":1}\n{\"tick\":5}")]
    [InlineData("{\"formatVersion\":99,\"codec\":\"zip\",\"seed\":7}\n")]
    [InlineData("{\"formatVersion\":0,\"codec\":\"json\",\"seed\":1}\n[1,2]")]
    public void AFileOfABuildBeforeTheFormatResetIsNamedOldWithoutReadingItsBody(string text)
    {
        bool ok = SaveSlots.TryReadInfo(Encoding.UTF8.GetBytes(text), TicksPerDay, out SaveInfo? info, out string? error, out bool oldFormat);

        Assert.False(ok, text);
        Assert.Null(info);
        Assert.True(oldFormat, error);
        Assert.Contains("old build", error, StringComparison.Ordinal);
        Assert.Contains(SaveFormat.ResetDate, error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void AGoodSaveReportsItsDayAndIgnoresOddGameMembers()
    {
        string header = "{\"formatVersion\":102,\"codec\":\"json\",\"seed\":42}\n";

        Assert.True(SaveSlots.TryReadInfo(Encoding.UTF8.GetBytes(header + "{\"tick\":1250,\"game\":{\"mapSize\":\"big\",\"difficulty\":7}}"), TicksPerDay, out SaveInfo? odd, out _));
        Assert.Equal((42UL, 1250L, 2L, 0), (odd!.Seed, odd.Tick, odd.Day, odd.MapSize));
        Assert.Equal(Core.Sim.Difficulty.Normal, odd.Difficulty);

        Assert.True(SaveSlots.TryReadInfo(Encoding.UTF8.GetBytes(header + "{\"tick\":0,\"game\":{\"mapSize\":64,\"difficulty\":\"hard\"}}"), TicksPerDay, out SaveInfo? good, out _));
        Assert.Equal((0L, 64, Core.Sim.Difficulty.Hard), (good!.Tick, good.MapSize, good.Difficulty));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void EveryPrefixAndEveryFlippedByteOfARealSaveIsHandled()
    {
        byte[] good = SaveGame.ToBytes(SaveTestData.BuildTravelSlice());
        Assert.True(SaveSlots.TryReadInfo(good, TicksPerDay, out SaveInfo? info, out _));
        Assert.Equal(SaveTestData.TravelSliceSeed, info!.Seed);

        for (int length = 0; length < good.Length; length += 5)
        {
            Assert.False(SaveSlots.TryReadInfo(good.AsSpan(0, length), TicksPerDay, out _, out string? error) && error is not null);
        }

        for (int at = 0; at < good.Length; at += 2)
        {
            byte[] damaged = (byte[])good.Clone();
            damaged[at] ^= 0xFF;
            bool ok = SaveSlots.TryReadInfo(damaged, TicksPerDay, out SaveInfo? read, out string? error);
            Assert.True(ok ? read is not null && error is null : read is null && error is not null, $"byte {at}");
        }
    }
}
