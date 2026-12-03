using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Tests.Content;

namespace Core.Tests.Architecture;

/// <summary>
/// The rule of the zero knobs (CUT-31, concept rework step 2, STEP2-PLAN.md row 26, docs/zero-knobs.md): a setting of
/// <c>data/balance/*.json</c> that stands at 0 or <c>false</c> and so switches a branch of code off lives one milestone; then the branch
/// is either switched on and tested or removed with its field. Every such zero must be named in docs/zero-knobs.md: in the table of the
/// knobs with the milestone it lives to and its date, or in the table of the zeros that are values (the zero is the setting's meaning,
/// the code runs). A new zero that is in neither table fails, and so does a listed key that is gone or no longer zero: the list follows
/// the data. Content lists (buildings, units, items…) and the lists inside a setting hold values, not switches, and are not scanned.
/// </summary>
public sealed partial class ZeroKnobTests
{
    private static string DocPath => Path.Combine(TestPaths.Root, "docs", "zero-knobs.md");

    private static string BalanceDir => Path.Combine(TestPaths.Data, "balance");

    // The heading of the knobs' table and of the table of the zeros that are values (docs/zero-knobs.md).
    private const string KnobsHeading = "## Нулевые ручки";
    private const string ValuesHeading = "## Нули-значения";

    [GeneratedRegex(@"^\|\s*`(?<key>[a-z_]+\.json:[A-Za-z0-9_.]+)`\s*\|")]
    private static partial Regex Row();

    [GeneratedRegex(@"\d{2}\.\d{2}\.\d{4}")]
    private static partial Regex Date();

    [Fact]
    [Trait("Req", "NFR-04")]
    public void EveryZeroSettingOfTheBalanceIsListedAndEveryListedOneIsStillZero()
    {
        (Dictionary<string, string> knobs, HashSet<string> values) = ReadList();
        SortedSet<string> found = Scan();
        var problems = new StringBuilder();
        foreach (string key in found.Where(k => !knobs.ContainsKey(k) && !values.Contains(k)))
        {
            problems.AppendLine(CultureInfo.InvariantCulture,
                $"{key}: a new zero setting. A knob that switches code off lives one milestone: list it in docs/zero-knobs.md («{KnobsHeading}», with the milestone and the date) or give it a real value; a zero that is the setting's meaning goes to «{ValuesHeading}».");
        }

        foreach (string key in knobs.Keys.Concat(values).Where(k => !found.Contains(k)))
        {
            problems.AppendLine(CultureInfo.InvariantCulture, $"{key}: listed in docs/zero-knobs.md but no longer a zero of data/balance; remove the row.");
        }

        Assert.True(problems.Length == 0, problems.ToString());
    }

    [Fact]
    public void EveryKnobNamesTheMilestoneItLivesToWithADate()
    {
        (Dictionary<string, string> knobs, HashSet<string> values) = ReadList();
        Assert.NotEmpty(knobs);
        Assert.NotEmpty(values);
        Assert.All(knobs, k => Assert.True(Date().IsMatch(k.Value) && (k.Value.Contains("шага", StringComparison.Ordinal) || k.Value.Contains("волны", StringComparison.Ordinal)),
            $"{k.Key}: the column «живёт до» must name a step or wave of the plan and a date (dd.mm.yyyy), it says '{k.Value}'"));
        Assert.Empty(knobs.Keys.Intersect(values));
    }

    [Fact]
    public void TheScanFindsTheZerosOfASettingAndLeavesItsListsAlone()
    {
        const string Single = """
            { "$schema": "x", "items": [ { "a": 0, "b": false, "c": 1, "d": true, "e": { "f": 0, "g": 0.0 }, "list": [ 0, { "h": 0 } ], "s": "0" } ] }
            """;
        Assert.Equal(["x.json:a", "x.json:b", "x.json:e.f", "x.json:e.g"], ScanText("x.json", Single));

        const string Reasons = """
            { "items": [ { "id": "one", "delta": 0, "decayTicks": 5 }, { "id": "two", "delta": 3 }, { "delta": false } ] }
            """;
        Assert.Equal(["y.json:2.delta", "y.json:one.delta"], ScanText("y.json", Reasons));
    }

    // The zeros of data/balance/*.json.
    private static SortedSet<string> Scan()
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(BalanceDir, "*.json").Order(StringComparer.Ordinal))
        {
            found.UnionWith(ScanText(Path.GetFileName(file), File.ReadAllText(file)));
        }

        return found;
    }

    // The zeros of one settings file as «file:path»: the one item of a setting has no prefix, an item of a list of several is named by its
    // id (or its index); arrays inside an item are not walked.
    private static List<string> ScanText(string file, string json)
    {
        var keys = new List<string>();
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.TryGetProperty("items", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
        {
            int count = items.GetArrayLength();
            int index = 0;
            foreach (JsonElement item in items.EnumerateArray())
            {
                string prefix = count == 1 ? string.Empty
                    : (item.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String ? id.GetString()! : index.ToString(CultureInfo.InvariantCulture)) + ".";
                Walk(item, file + ":" + prefix, keys);
                index++;
            }
        }
        else
        {
            Walk(root, file + ":", keys);
        }

        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    private static void Walk(JsonElement element, string path, List<string> keys)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty p in element.EnumerateObject())
        {
            if (p.Name.StartsWith('$'))
            {
                continue;
            }

            switch (p.Value.ValueKind)
            {
                case JsonValueKind.Object:
                    Walk(p.Value, path + p.Name + ".", keys);
                    break;
                case JsonValueKind.False:
                case JsonValueKind.Number when p.Value.GetDecimal() == 0m:
                    keys.Add(path + p.Name);
                    break;
            }
        }
    }

    // The two tables of docs/zero-knobs.md: the knobs with their last column («живёт до»), and the zeros that are values.
    private static (Dictionary<string, string> Knobs, HashSet<string> Values) ReadList()
    {
        var knobs = new Dictionary<string, string>(StringComparer.Ordinal);
        var values = new HashSet<string>(StringComparer.Ordinal);
        string section = string.Empty;
        foreach (string raw in File.ReadLines(DocPath))
        {
            string line = raw.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                section = line;
                continue;
            }

            Match m = Row().Match(line);
            if (!m.Success)
            {
                continue;
            }

            string key = m.Groups["key"].Value;
            if (section.StartsWith(KnobsHeading, StringComparison.Ordinal))
            {
                string[] cells = line.Trim('|').Split('|');
                Assert.True(knobs.TryAdd(key, cells[^1].Trim()), $"{key} is listed twice");
            }
            else if (section.StartsWith(ValuesHeading, StringComparison.Ordinal))
            {
                Assert.True(values.Add(key), $"{key} is listed twice");
            }
        }

        return (knobs, values);
    }
}
