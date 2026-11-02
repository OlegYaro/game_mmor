using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.Cinema;
using Game.Sound;
using Json.Schema;

namespace Core.Tests.Cinema;

/// <summary>
/// The cinema and interface data (ADR 0019): data/ui/cinema.json against its schema and the parser's own checks, the data out
/// of the content, the font files it names on disk with Cyrillic, and every font credited with its OFL text.
/// </summary>
public sealed class CinemaDataTests
{
    private static string Path_ => Path.Combine(TestPaths.Data, CinemaFile.Folder, CinemaFile.FileName);

    private static string Text => File.ReadAllText(Path_);

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(Text)!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Fact]
    public void TheDataMatchesItsSchemaAndParses()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", CinemaFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(Text);
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);

        CinemaFile file = CinemaFile.Parse(Text);
        // The owner's open decisions start at the recommendations of docs/audit/_atm_4_cinema.md §4.
        Assert.Equal(CinemaLevel.Full, file.Defaults.Level);
        Assert.True(file.Defaults.RaidAutoPause);
        Assert.Equal(UiDirection.Parchment, file.Defaults.Direction);
        Assert.Equal(CinemaFile.SceneLevel, file.LevelOf(MomentKind.RaidArrived));
        Assert.Equal(CinemaFile.SceneLevel, file.LevelOf(MomentKind.EraReached));
        Assert.Equal(CinemaFile.LetterLevel, file.LevelOf(MomentKind.RaidWarning));
        Assert.True(file.Shake.Of(MomentKind.GateBroken) > file.Shake.Of(MomentKind.LadderPlaced));
        Assert.Equal(0f, file.Shake.Of(MomentKind.Found));
    }

    [Fact]
    public void TheParserRefusesAMissingMomentADoubleFontAndAScenePastTheLimit()
    {
        string missing = Changed(root => root["moments"]!.AsArray().RemoveAt(0));
        string doubleFont = Changed(root => root["fonts"]!.AsArray().Add(JsonNode.Parse("""{ "role": "body", "file": "art/fonts/Kurale-Regular.ttf", "pixel": false }""")));
        string tooLong = Changed(root => root["timing"]!["shotHoldSeconds"] = 4.5);
        string badFont = Changed(root => root["fonts"]![0]!["file"] = "../fonts/x.ttf");

        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(missing));
        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(doubleFont));
        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(tooLong));
        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(badFont));
    }

    [Fact]
    public void TheContentSourceLeavesTheCinemaDataOut()
    {
        // Presentation: not content, not in the content hash, so tuning a scene never breaks a replay.
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path.StartsWith(CinemaFile.Folder + "/", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryTextFontIsOnDiskWithTheWholeRussianAlphabet()
    {
        CinemaFile file = CinemaFile.Parse(Text);
        int[] russian = [.. Enumerable.Range(0x410, 0x40), 0x401, 0x451, 0x2014, 0xAB, 0xBB];
        foreach (FontSetting font in file.Fonts)
        {
            string path = Path.Combine(TestPaths.Root, "src", "Game", font.File);
            Assert.True(File.Exists(path), font.File);
            HashSet<int> map = CodePoints(File.ReadAllBytes(path));
            Assert.All("0123456789:".Select(c => (int)c), c => Assert.Contains(c, map));
            if (!font.Pixel)
            {
                Assert.All(russian, c => Assert.True(map.Contains(c), $"{font.File} has no U+{c:X4}"));
            }
        }
    }

    [Fact]
    public void EveryFontIsCreditedWithItsOpenFontLicense()
    {
        CinemaFile file = CinemaFile.Parse(Text);
        CreditsFile credits = CreditsFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, AudioJson.Folder, CreditsFile.FileName)));
        foreach (FontSetting font in file.Fonts)
        {
            CreditEntry entry = Assert.Single(credits.Entries, e => e.Files.Contains(font.File));
            Assert.Equal(("font", "OFL-1.1"), (entry.Kind, entry.License));
            Assert.Contains("SIL Open Font License", File.ReadAllText(Path.Combine(TestPaths.Root, entry.LicenseFile!)), StringComparison.Ordinal);
        }
    }

    // The code points a TrueType font maps (cmap formats 4 and 12), enough to prove it covers an alphabet.
    private static HashSet<int> CodePoints(byte[] font)
    {
        var points = new HashSet<int>();
        int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        int cmap = -1;
        for (int i = 0; i < tables; i++)
        {
            int record = 12 + (16 * i);
            if (font[record] == 'c' && font[record + 1] == 'm' && font[record + 2] == 'a' && font[record + 3] == 'p')
            {
                cmap = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            }
        }

        Assert.True(cmap >= 0, "no cmap table");
        int subtables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(cmap + 2));
        for (int i = 0; i < subtables; i++)
        {
            int at = cmap + (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(cmap + 4 + (8 * i) + 4));
            int format = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at));
            if (format == 4)
            {
                int segments = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at + 6)) / 2;
                for (int s = 0; s < segments; s++)
                {
                    int end = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at + 14 + (2 * s)));
                    int start = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at + 16 + (2 * segments) + (2 * s)));
                    for (int c = start; c <= end && c != 0xFFFF; c++)
                    {
                        points.Add(c);
                    }
                }
            }
            else if (format == 12)
            {
                long groups = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at + 12));
                for (int g = 0; g < groups; g++)
                {
                    int start = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at + 16 + (12 * g)));
                    int end = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at + 20 + (12 * g)));
                    for (int c = start; c <= end; c++)
                    {
                        points.Add(c);
                    }
                }
            }
        }

        return points;
    }
}
