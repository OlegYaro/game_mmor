using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Core.Tests.Content;
using Game.Sound;
using Game.Ui;
using Game.Ui.Kit;
using Json.Schema;

namespace Core.Tests.Ui;

/// <summary>
/// The design tokens (iteration 2, В1, ADR 0032): data/ui/theme.json against its schema and the parser's own checks, out of the
/// content; the scales the owner's plan fixed (type 18/20/24/30/40/56, the 4-pixel grid, windows S 480 / M 760 / L 1100, scale
/// 100/125/150/200 % and «Auto» 125 % up to 800 pixels); the squad colours of the atlas; the font files on disk with the whole
/// Russian alphabet, credited with their OFL text, and the table figures of the body font; the scale arithmetic and the
/// windowing of long lists.
/// </summary>
public sealed class UiThemeDataTests
{
    private static string DataPath => Path.Combine(TestPaths.Data, ThemeFile.Folder, ThemeFile.FileName);

    private static ThemeFile Data { get; } = ThemeFile.Parse(File.ReadAllText(DataPath));

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void TheDataMatchesItsSchemaAndStaysOutOfTheContent()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", ThemeFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path == ThemeFile.Folder + "/" + ThemeFile.FileName);
    }

    [Fact]
    public void TheParserRefusesAnOffGridSizeAFallingScaleAForeignAutoStepAndABadColour()
    {
        Assert.Throws<InvalidDataException>(() => ThemeFile.Parse(Changed(r => r["space"]!["m"] = 13)));
        Assert.Throws<InvalidDataException>(() => ThemeFile.Parse(Changed(r => r["window"]!["m"] = 1102)));
        Assert.Throws<InvalidDataException>(() => ThemeFile.Parse(Changed(r => r["scale"]!["percents"] = new JsonArray(100, 150, 125))));
        Assert.Throws<InvalidDataException>(() => ThemeFile.Parse(Changed(r => r["scale"]!["autoPercent"] = 175)));
        Assert.Throws<InvalidDataException>(() => ThemeFile.Parse(Changed(r => r["colors"]!["text"]!["main"] = "#f0e2c")));
        Assert.Throws<InvalidDataException>(() => ThemeFile.Parse(Changed(r => r["colors"]!["squad"]!.AsArray().RemoveAt(0))));
        Assert.Throws<InvalidDataException>(() => ThemeFile.Parse(Changed(r => r["type"]!["title"]!["size"] = 22)));
        Assert.ThrowsAny<JsonException>(() => ThemeFile.Parse(Changed(r => r["colors"]!["classic"] = "#2f6aa8")));
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void TheScalesAreThoseOfThePlan()
    {
        // 06_plan.md §1.3 В1 and 04_ui_design.md §A3–A5.
        ThemeTypes t = Data.Type;
        Assert.Equal([18, 20, 20, 24, 30, 40, 56, 20], new[] { t.Caption, t.Body, t.Strong, t.Subtitle, t.Title, t.Display, t.Cinema, t.Letter }.Select(x => x.Size));
        Assert.True(t.Strong.Tabular);
        Assert.Equal(FontFace.Letter, t.Letter.Face);
        Assert.All(new[] { t.Subtitle, t.Title, t.Display, t.Cinema }, x => Assert.Equal(FontFace.ScBold, x.Face));
        Assert.Equal(4, Data.Space.Grid);
        Assert.Equal([4, 8, 12, 16, 24, 32], new[] { Data.Space.Xs, Data.Space.S, Data.Space.M, Data.Space.L, Data.Space.Xl, Data.Space.Xxl });
        Assert.All(Data.GridValues(), v => Assert.True(v.Value % Data.Space.Grid == 0, v.Name));
        Assert.Equal((480, 760, 1100, 720), (Data.Window.S, Data.Window.M, Data.Window.L, Data.Window.MaxHeight));
        Assert.Equal([100, 125, 150, 200], Data.Scale.Percents);
        Assert.Equal((125, 800, 15), (Data.Scale.AutoPercent, Data.Scale.AutoMaxHeight, Data.Scale.MinTextPixels));
        Assert.Equal((60, true), (Data.List.VirtualizeFrom, Data.List.Overscan > 0));
    }

    [Fact]
    public void TheSquadColoursAreTheBannersOfTheAtlas()
    {
        Assert.Equal(UiAtlasLayout.SquadColors, Data.Colors.Squad.Select(hex => Convert.ToInt32(hex[1..7], 16)));
    }

    [Fact]
    public void TheLegacySpacingConstantsMirrorTheTokens()
    {
        // UiTheme.SpaceS/M/L stay compile-time constants for the older panels until they move to the Kit; they must not drift.
        string source = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "Game", "Ui", "UiTheme.cs"));
        int Mirror(string name) => int.Parse(Regex.Match(source, $@"public const int {name} = (\d+);").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal((Data.Space.S, Data.Space.M, Data.Space.L), (Mirror("SpaceS"), Mirror("SpaceM"), Mirror("SpaceL")));
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void EveryFontIsOnDiskWithTheWholeRussianAlphabetAndCreditedWithItsOpenFontLicense()
    {
        int[] russian = [.. Enumerable.Range(0x410, 0x40), 0x401, 0x451, 0x2014, 0xAB, 0xBB];
        // The Kit's signs (the minus of a change, «×N», the arrow of a recipe) are set in the sans faces; the others fall back to it.
        int[] signs = [0x2212, 0xD7, 0x2192, 0xB7, 0x2026];
        CreditsFile credits = CreditsFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, AudioJson.Folder, CreditsFile.FileName)));
        foreach (FontFace face in Enum.GetValues<FontFace>())
        {
            string file = Data.FontFile(face);
            string path = Path.Combine(TestPaths.Root, "src", "Game", file);
            Assert.True(File.Exists(path), file);
            HashSet<int> map = CodePoints(File.ReadAllBytes(path));
            Assert.All("0123456789:+/".Select(c => (int)c), c => Assert.Contains(c, map));
            Assert.All(russian, c => Assert.True(map.Contains(c), $"{file} has no U+{c:X4}"));
            if (face is FontFace.Sans or FontFace.SansBold)
            {
                Assert.All(signs, c => Assert.True(map.Contains(c), $"{file} has no U+{c:X4}"));
            }

            CreditEntry entry = Assert.Single(credits.Entries, e => e.Files.Contains(file));
            Assert.Equal(("font", "OFL-1.1"), (entry.Kind, entry.License));
            Assert.Contains("SIL Open Font License", File.ReadAllText(Path.Combine(TestPaths.Root, entry.LicenseFile!)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheNumberFontHasTableAndLiningFigures()
    {
        // type.strong asks for OpenType tnum and lnum (04_ui_design.md §A3: «наличие фич проверить тестом при внедрении»).
        string file = Data.FontFile(Data.Type.Strong.Face);
        HashSet<string> features = Features(File.ReadAllBytes(Path.Combine(TestPaths.Root, "src", "Game", file)));
        Assert.Contains("tnum", features);
        Assert.Contains("lnum", features);
    }

    [Theory]
    [InlineData(1280, 720, 125)]
    [InlineData(1280, 800, 125)]
    [InlineData(1366, 768, 125)]
    [InlineData(1920, 1080, 100)]
    [InlineData(2560, 1440, 100)]
    [InlineData(0, 0, 100)]
    public void AutoTakes125PercentOnALowWindowOnly(int width, int height, int expected)
    {
        _ = width;
        Assert.Equal(expected, UiScaleMath.Percent(UiScaleMath.Auto, height, Data.Scale));
    }

    [Fact]
    public void AChosenStepWinsAndAStepTheDataLostFallsBackToAuto()
    {
        Assert.Equal(200, UiScaleMath.Percent(200, 720, Data.Scale));
        Assert.Equal(100, UiScaleMath.Percent(100, 720, Data.Scale));
        Assert.Equal(125, UiScaleMath.Percent(175, 720, Data.Scale));
        Assert.Equal(100, UiScaleMath.Percent(175, 1440, Data.Scale));
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void At1280By720AutoLaysOutOn1536By864AndNoTextIsUnder15Pixels()
    {
        // 04_ui_design.md §C1: 1280×720 at «Auto» 125 % is 0.83 in all; caption 18 → 15 px, body 20 → 16.7 px.
        int percent = UiScaleMath.Percent(UiScaleMath.Auto, 720, Data.Scale);
        float stretch = UiScaleMath.Stretch(1280, 720, 1920, 1080);
        (float w, float h) = UiScaleMath.RootSize(1920, 1080, percent);
        Assert.Equal((1536f, 864f), (w, h));
        Assert.Equal(15f, UiScaleMath.ScreenPixels(Data.Type.Caption.Size, stretch, percent), 0.01f);
        foreach ((int width, int height) in new[] { (1280, 720), (1366, 768), (1920, 1080), (2560, 1440) })
        {
            int p = UiScaleMath.Percent(UiScaleMath.Auto, height, Data.Scale);
            float s = UiScaleMath.Stretch(width, height, 1920, 1080);
            Assert.True(UiScaleMath.ScreenPixels(Data.Type.Caption.Size, s, p) >= Data.Scale.MinTextPixels - 0.01f, $"{width}×{height}");
        }

        // 2560×1440 at 100 %: caption 24 px, the middle icon 37 px.
        float big = UiScaleMath.Stretch(2560, 1440, 1920, 1080);
        Assert.Equal(24f, UiScaleMath.ScreenPixels(Data.Type.Caption.Size, big, 100), 0.01f);
        Assert.Equal(37f, UiScaleMath.ScreenPixels(Data.Size.IconM, big, 100), 0.5f);
    }

    [Fact]
    public void EveryWindowClassFitsTheSmallestCanvas()
    {
        // The smallest canvas is 1536×864 (1280×720 at 125 %); the L window and its edges fit in it.
        (float w, float h) = UiScaleMath.RootSize(1920, 1080, Data.Scale.AutoPercent);
        Assert.True(Data.Window.L + (2 * Data.Window.Edge) <= w);
        Assert.True(Data.Window.MaxHeight <= h);
    }

    [Fact]
    public void AShortListBuildsEveryRowALongOneOnlyTheViewAndTheOverscan()
    {
        ThemeList list = Data.List;
        Assert.Equal((0, 59), ListWindowMath.Window(59, 36, 0, 360, list));
        Assert.Equal((0, 0), ListWindowMath.Window(0, 36, 0, 360, list));
        (int first, int count) = ListWindowMath.Window(200, 36, 0, 360, list);
        Assert.Equal(0, first);
        Assert.Equal(10 + list.Overscan, count);
        (first, count) = ListWindowMath.Window(200, 36, 36 * 100, 360, list);
        Assert.Equal(100 - list.Overscan, first);
        Assert.Equal(10 + (2 * list.Overscan), count);
        (first, count) = ListWindowMath.Window(200, 36, 36 * 195, 360, list);
        Assert.Equal(200, first + count);
        Assert.True(count < 200);
    }

    [Fact]
    public void AColourTokenReadsWithAndWithoutAlpha()
    {
        Assert.Equal(new Rgba(0x2a, 0x1d, 0x14, 0xf7), Rgba.Parse(Data.Colors.Surface.Panel));
        Assert.Equal(new Rgba(0xf0, 0xe2, 0xc0, 255), Rgba.Parse(Data.Colors.Text.Main));
        Assert.Equal(new Rgba(128, 128, 128, 255), new Rgba(255, 255, 255, 128).Over(new Rgba(0, 0, 0, 255)));
        Assert.Throws<FormatException>(() => Rgba.Parse("2a1d14"));
    }

    // The code points a TrueType font maps (cmap formats 4 and 12), enough to prove it covers an alphabet.
    private static HashSet<int> CodePoints(byte[] font)
    {
        var points = new HashSet<int>();
        int cmap = Table(font, "cmap");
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

    // The feature tags of the font's GSUB table (its FeatureList).
    private static HashSet<string> Features(byte[] font)
    {
        int gsub = Table(font, "GSUB");
        Assert.True(gsub >= 0, "no GSUB table");
        int list = gsub + BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(gsub + 6));
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(list));
        var tags = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            tags.Add(System.Text.Encoding.ASCII.GetString(font, list + 2 + (6 * i), 4));
        }

        return tags;
    }

    // The offset of a table of the font, or -1.
    private static int Table(byte[] font, string tag)
    {
        int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < tables; i++)
        {
            int record = 12 + (16 * i);
            if (System.Text.Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            }
        }

        return -1;
    }
}
