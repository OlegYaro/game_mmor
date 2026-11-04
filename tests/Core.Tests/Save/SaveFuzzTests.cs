using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Save;

/// <summary>
/// Security audit of reading saves (quality-plan, "audit of reading files"): a damaged or hostile body must come back as
/// a <see cref="SaveLoadResult"/> with an error, never as an exception that crashes the game. Deterministic mutation fuzz
/// (own xorshift, fixed seeds): one point of a valid save's JSON tree is replaced by an edge value per case.
/// <para>Since 30.10.2026 the reader has one barrier that turns any exception into a refusal (robustness audit 4.1); such a
/// refusal is marked <see cref="SaveError.Unexpected"/> and every test here fails on it as it failed on the exception
/// before, so the fuzz is as strict as it was.</para>
/// </summary>
public sealed class SaveFuzzTests
{
    private const int Cases = 250;

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData(1UL, false)]
    [InlineData(2UL, true)]
    public void SinglePointMutationsOfAValidSaveNeverThrow(ulong seed, bool busy)
    {
        Simulation sim = busy ? SaveTestData.BuildBusy() : SaveTestData.BuildV21Sample();
        byte[] good = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(good, (byte)'\n');
        byte[] headerPart = good.AsSpan(0, newline + 1).ToArray();
        string bodyText = Encoding.UTF8.GetString(good, newline + 1, good.Length - newline - 1);
        Assert.True(SaveGame.Read(good, SimTestData.Real).Succeeded);

        ulong state = seed * 0x9E3779B97F4A7C15UL;
        ulong Next()
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            return state;
        }

        object?[] edgeValues = [0, -1, 1, int.MaxValue, int.MinValue, 1_000_000_000, 65536, "", "x", null, true, 1.5, "array", "object"];
        int failed = 0;
        for (int i = 0; i < Cases; i++)
        {
            JsonObject tree = JsonNode.Parse(bodyText)!.AsObject();
            var slots = new List<(JsonNode Parent, string? Key, int Index)>();
            Collect(tree, slots);
            Assert.NotEmpty(slots);
            (JsonNode parent, string? key, int index) = slots[(int)(Next() % (ulong)slots.Count)];
            object? edge = edgeValues[(int)(Next() % (ulong)edgeValues.Length)];
            JsonNode? replacement = edge switch
            {
                null => null,
                "array" => new JsonArray(),
                "object" => new JsonObject(),
                _ => JsonValue.Create(edge),
            };
            bool remove = Next() % 8 == 0;
            if (parent is JsonObject obj)
            {
                if (remove)
                {
                    obj.Remove(key!);
                }
                else
                {
                    obj[key!] = replacement;
                }
            }
            else
            {
                JsonArray array = parent.AsArray();
                if (remove)
                {
                    array.RemoveAt(index);
                }
                else
                {
                    array[index] = replacement;
                }
            }

            byte[] damaged = [.. headerPart, .. Encoding.UTF8.GetBytes(tree.ToJsonString())];
            try
            {
                SaveLoadResult result = SaveGame.Read(damaged, SimTestData.Real);
                Assert.True(result.Succeeded || result.Error is not null);
                Assert.False(result.Error?.Unexpected ?? false,
                    $"case {i} ({(remove ? "remove" : "set " + (edge ?? "null"))} at {Path(parent, key, index)}): {result.Error?.Message}");
            }
            catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
            {
                failed++;
                Assert.Fail($"case {i} ({(remove ? "remove" : "set " + (edge ?? "null"))} at {Path(parent, key, index)}): {ex.GetType().Name}: {ex.Message}");
            }
        }

        Assert.Equal(0, failed);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void EveryTruncationOfTheHeaderAndBodyIsAnErrorNotAnException()
    {
        byte[] good = SaveGame.ToBytes(SaveTestData.BuildV21Sample());
        // Cut after every byte of the first part, then in steps through the compressed body.
        for (int length = 0; length < good.Length; length += length < 300 ? 1 : 7)
        {
            SaveLoadResult result = SaveGame.Read(good.AsSpan(0, length), SimTestData.Real);
            Assert.False(result.Succeeded, $"length {length}");
            Assert.NotNull(result.Error);
            Assert.False(result.Error.Unexpected, $"length {length}: {result.Error.Message}");
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void FlippedBytesOfACompressedSaveNeverThrow()
    {
        byte[] good = SaveGame.ToBytes(SaveTestData.BuildV21Sample());
        int newline = Array.IndexOf(good, (byte)'\n');
        for (int at = 0; at < good.Length; at += 3)
        {
            byte[] damaged = (byte[])good.Clone();
            damaged[at] ^= 0x5A;
            SaveLoadResult result = SaveGame.Read(damaged, SimTestData.Real);
            Assert.True(result.Succeeded || result.Error is not null, $"byte {at} (body starts at {newline + 1})");
            Assert.False(result.Error?.Unexpected ?? false, $"byte {at}: {result.Error?.Message}");
        }
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData(2, 11UL)]
    [InlineData(5, 12UL)]
    [InlineData(9, 13UL)]
    [InlineData(10, 14UL)]
    [InlineData(14, 15UL)]
    [InlineData(17, 16UL)]
    [InlineData(19, 17UL)]
    [InlineData(21, 18UL)]
    [InlineData(23, 19UL)]
    public void MutationsOfEveryFrozenSampleGoThroughTheMigrationsWithoutAnUnexpectedFailure(int version, ulong seed)
    {
        // The frozen samples of past formats run the whole migration chain (JsonNode casts), where the audit expected the
        // uncaught exceptions: three points of each sample's tree are set to edge values per case.
        byte[] sample = Replay.GoldenFiles.ReadBytes($"save_v{version}.sav");
        (JsonObject header, string body) = Unpack(sample);
        Assert.True(SaveGame.Read(Pack(header, body), SimTestData.Real).Succeeded, $"save_v{version}.sav must load unchanged");

        ulong state = seed * 0x9E3779B97F4A7C15UL;
        object?[] edges = [0, -1, int.MaxValue, int.MinValue, long.MaxValue, "", null, "array", "object"];
        for (int i = 0; i < 150; i++)
        {
            JsonObject tree = JsonNode.Parse(body)!.AsObject();
            for (int point = 0; point < 3; point++)
            {
                var slots = new List<(JsonNode Parent, string? Key, int Index)>();
                Collect(tree, slots);
                (JsonNode parent, string? key, int index) = slots[(int)(Next(ref state) % (ulong)slots.Count)];
                object? edge = edges[(int)(Next(ref state) % (ulong)edges.Length)];
                JsonNode? replacement = edge switch
                {
                    null => null,
                    "array" => new JsonArray(),
                    "object" => new JsonObject(),
                    _ => JsonValue.Create(edge),
                };
                if (parent is JsonObject obj)
                {
                    obj[key!] = replacement;
                }
                else
                {
                    parent.AsArray()[index] = replacement;
                }
            }

            SaveLoadResult result = SaveGame.Read(Pack(header, tree.ToJsonString()), SimTestData.Real);
            Assert.True(result.Succeeded || result.Error is not null);
            Assert.False(result.Error?.Unexpected ?? false, $"v{version} case {i}: {result.Error?.Message}");
        }
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData(int.MaxValue, 0)]
    [InlineData(0, -1)]
    [InlineData(-1_000_000, 5)]
    [InlineData(64 * 256, 0)] // one tile past the 64² map (fixed point, 256 per tile)
    public void APositionOffTheMapIsAnInvalidState(int x, int y)
    {
        Simulation sim = SaveTestData.BuildV21Sample();
        (JsonObject header, string body) = Unpack(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        JsonObject tree = JsonNode.Parse(body)!.AsObject();
        JsonObject position = tree["components"]!["position"]!.AsArray()[0]!.AsObject();
        position["x"] = x;
        position["y"] = y;

        SaveLoadResult result = SaveGame.Read(Pack(header, tree.ToJsonString()), SimTestData.Real);
        Assert.False(result.Succeeded);
        Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
        Assert.Contains("off the", result.Error.Message, StringComparison.Ordinal);
        Assert.False(result.Error.Unexpected);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void ADecompressionBombAndAnOversizedFileAreRefusedWithAReason()
    {
        // A body that decodes to more than MaxBodyBytes: blanks (valid JSON whitespace) compress to almost nothing.
        byte[] zeros = new byte[SaveGame.MaxBodyBytes + 1024];
        Array.Fill(zeros, (byte)' ');
        byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(zeros.Length)];
        Assert.True(BrotliEncoder.TryCompress(zeros, packed, out int written, quality: 1, window: 22));
        byte[] header = Encoding.UTF8.GetBytes($"{{\"formatVersion\":{SaveFormat.CurrentVersion},\"codec\":\"{SaveFormat.CodecBrotliJson}\",\"seed\":1}}\n");
        byte[] bomb = [.. header, .. packed.AsSpan(0, written)];
        Assert.True(bomb.Length < 1024 * 1024);

        SaveLoadResult result = SaveGame.Read(bomb, SimTestData.Real);
        Assert.Equal(SaveErrorKind.CorruptBody, result.Error!.Kind);
        Assert.False(result.Error.Unexpected);
        Assert.False(SaveSlots.TryReadInfo(bomb, 9000, out _, out string? error));
        Assert.Contains("too large", error, StringComparison.Ordinal);

        // A stream longer than a save may be is refused while it is read.
        using var endless = new FakeStream(SaveGame.MaxFileBytes + 1L, fail: false);
        SaveLoadResult tooLong = SaveGame.Read(endless, SimTestData.Real);
        Assert.Equal(SaveErrorKind.CorruptBody, tooLong.Error!.Kind);

        // A stream that breaks while it is read is an I/O error.
        using var broken = new FakeStream(10_000, fail: true);
        Assert.Equal(SaveErrorKind.Io, SaveGame.Read(broken, SimTestData.Real).Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-01")]
    public void TheSlotListReadsEveryFrozenSampleAndEveryDamagedOneWithoutThrowing()
    {
        for (int version = 1; version <= SaveFormat.CurrentVersion; version++)
        {
            byte[] sample = Replay.GoldenFiles.ReadBytes($"save_v{version}.sav");
            Assert.True(SaveSlots.TryReadInfo(sample, 9000, out SaveInfo? info, out string? error), $"v{version}: {error}");
            Assert.Equal(version, info!.FormatVersion);
            for (int at = 0; at < sample.Length; at += 5)
            {
                byte[] damaged = (byte[])sample.Clone();
                damaged[at] ^= 0x21;
                bool ok = SaveSlots.TryReadInfo(damaged, 9000, out SaveInfo? read, out string? why);
                Assert.True(ok ? read is not null : why is not null, $"v{version} byte {at}");
            }
        }
    }

    private static ulong Next(ref ulong state)
    {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        return state;
    }

    // The header (codec switched to plain JSON) and the decoded body of a save.
    private static (JsonObject Header, string Body) Unpack(byte[] save)
    {
        int newline = Array.IndexOf(save, (byte)'\n');
        JsonObject header = JsonNode.Parse(save.AsSpan(0, newline))!.AsObject();
        byte[] body = save.AsSpan(newline + 1).ToArray();
        if ((string?)header["codec"] == SaveFormat.CodecBrotliJson)
        {
            using var input = new MemoryStream(body);
            using var brotli = new BrotliStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            brotli.CopyTo(output);
            body = output.ToArray();
        }

        header["codec"] = SaveFormat.CodecJson;
        return (header, Encoding.UTF8.GetString(body));
    }

    private static byte[] Pack(JsonObject header, string body) => [.. Encoding.UTF8.GetBytes(header.ToJsonString()), (byte)'\n', .. Encoding.UTF8.GetBytes(body)];

    // A read-only stream of `length` zero bytes that never ends early, or throws an IOException halfway when `fail`.
    private sealed class FakeStream(long length, bool fail) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (fail && _position >= length / 2)
            {
                throw new IOException("The device is gone.");
            }

            int n = (int)Math.Min(count, length - _position);
            Array.Clear(buffer, offset, n);
            _position += n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static void Collect(JsonNode node, List<(JsonNode Parent, string? Key, int Index)> slots)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (KeyValuePair<string, JsonNode?> pair in obj.ToList())
                {
                    slots.Add((obj, pair.Key, -1));
                    if (pair.Value is not null)
                    {
                        Collect(pair.Value, slots);
                    }
                }

                break;
            case JsonArray array:
                for (int i = 0; i < array.Count; i++)
                {
                    slots.Add((array, null, i));
                    if (array[i] is { } child)
                    {
                        Collect(child, slots);
                    }
                }

                break;
        }
    }

    private static string Path(JsonNode parent, string? key, int index) => $"{parent.GetPath()}{(key is null ? $"[{index}]" : "." + key)}";
}
