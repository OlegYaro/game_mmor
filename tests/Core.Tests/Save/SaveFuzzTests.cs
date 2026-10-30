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
        }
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
