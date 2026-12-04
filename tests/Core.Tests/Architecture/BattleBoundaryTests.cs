using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Core.Tests.Content;

namespace Core.Tests.Architecture;

/// <summary>
/// «Бой меняет город только через порт» (iteration 2, Б21, scenario 20 of 03_combat_design §17.11, §17.9, ADR 0038): the battle modules —
/// <c>src/Core/Battle</c>, <c>src/Core/Combat</c>, <c>src/Core/Siege</c> and the raid tactics in <c>src/Core/Raids</c> — name no type of
/// <c>Core.Economy</c>, <c>Core.Jobs</c>, <c>Core.Trade</c> or <c>Core.Residents</c> (the types are read from the assembly) and touch no
/// store or field of the economy and the residents on the world (<c>world.Residents</c>, <c>world.Treasury</c>, <c>world.Ledger</c>…); they
/// go through <see cref="Core.Battle.IBattleCity"/>, whose implementation <c>Economy.CityPort</c> is the one door. What step 3a-6 did not move
/// (the soldiers' posts and pay, the reads of the militia's price, the fight's own use of the residents' records) is listed in
/// <c>BattleBoundary.allow.txt</c> with its count and the reason, like the style allowance of <see cref="UiStyleBanTests"/>: the list only
/// shrinks. The files whose storage calls step 3a-6 moved onto the port name the storages, the treasury and the yards no more.
/// </summary>
public sealed partial class BattleBoundaryTests
{
    // The raid tactics of 03 §17.9 and the files step 3a-6 moved onto the port.
    private static readonly string[] _raidTactics =
    [
        "src/Core/Raids/RaidTactics.cs", "src/Core/Raids/PlayerRaidRules.cs", "src/Core/Raids/SortieRules.cs", "src/Core/Raids/PlunderRules.cs",
        "src/Core/Raids/AlarmRules.cs", "src/Core/Raids/AlarmRules.Militia.cs", "src/Core/Raids/CampaignRules.Supplies.cs",
    ];

    // The files whose storage calls step 3a-6 moved onto the port: none of them names the storages, the treasury or the yards again.
    private static readonly string[] _moved =
    [
        "src/Core/Raids/PlunderRules.cs", "src/Core/Raids/AlarmRules.cs", "src/Core/Raids/AlarmRules.Militia.cs",
        "src/Core/Raids/CampaignRules.Supplies.cs",
    ];

    // The economy's and the residents' state on the world.
    private static readonly string[] _worldMembers =
        ["Residents", "Jobs", "StorageFilters", "Workshops", "Crews", "Reservations", "Ledger", "Treasury", "Yard", "StockHolds", "Wants", "Trend"];

    private static readonly string[] _cityNamespaces = ["Core.Economy", "Core.Jobs", "Core.Trade", "Core.Residents"];

    private static readonly Lazy<Regex> _banned = new(BuildBanned);

    private static string AllowPath => Path.Combine(TestPaths.Root, "tests", "Core.Tests", "Architecture", "BattleBoundary.allow.txt");

    [GeneratedRegex(@"""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])'")]
    private static partial Regex Literal();

    [GeneratedRegex(@"\bEconomy\.CityPort\b")]
    private static partial Regex Door();

    [GeneratedRegex(@"(?<![\w.])(?:Storages|Treasury|Yards)\b(?=\s*\.)|\b(?:world|World|w)\s*!?\.\s*(?:Treasury|Yard)\b")]
    private static partial Regex StorageCall();

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattleModulesTouchTheCityOnlyThroughThePortBeyondTheirShrinkingAllowance()
    {
        Dictionary<string, (int Count, string Reason)> allowed = ReadAllowance();
        var problems = new StringBuilder();
        var suggestion = new StringBuilder();
        foreach (string file in ScannedFiles())
        {
            (int count, string sample) = Count(file);
            if (count > 0)
            {
                suggestion.Append(file).Append('|').Append(count).Append('|').AppendLine(allowed.TryGetValue(file, out var a) ? a.Reason : "?");
            }

            int allowance = allowed.TryGetValue(file, out var entry) ? entry.Count : 0;
            if (count > allowance)
            {
                problems.AppendLine(CultureInfo.InvariantCulture,
                    $"{file}: {count} references to the city past the battle port, the list allows {allowance} (first: {sample}). Go through IBattleCity.");
            }
            else if (count < allowance)
            {
                problems.AppendLine(CultureInfo.InvariantCulture, $"{file}: {count} references, the list still allows {allowance}: lower it to {count}{(count == 0 ? " (remove the line)." : ".")}");
            }
        }

        foreach (string file in allowed.Keys.Where(f => !File.Exists(Path.Combine(TestPaths.Root, f))))
        {
            problems.AppendLine(CultureInfo.InvariantCulture, $"{file}: on the list but gone; remove the line.");
        }

        Assert.True(problems.Length == 0, problems + "\nCounts now (path|count|reason):\n" + suggestion);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheMovedFilesNeverNameTheStoragesTheTreasuryOrTheYards()
    {
        foreach (string file in _moved)
        {
            string code = Code(File.ReadAllText(Path.Combine(TestPaths.Root, file)));
            Match found = StorageCall().Match(code);
            Assert.False(found.Success, $"{file} reaches the storages past the port: '{found.Value}'");
        }

        // The battle module itself names none of the city's types (the port's implementation is its one door).
        foreach (string file in Directory.EnumerateFiles(Path.Combine(TestPaths.Root, "src", "Core", "Battle"), "*.cs").Select(Relative))
        {
            Assert.Equal(0, Count(file).Count);
        }
    }

    [Fact]
    public void TheRulesCatchTheCityAndLetTheRestThrough()
    {
        Assert.Equal(1, CountText("int stored = Storages.DeliverToStorages(sim, item, count);"));
        Assert.Equal(1, CountText("using Core.Economy;"));
        Assert.Equal(2, CountText("ref Resident resident = ref world.Residents.Get(member);")); // the record's type and the store
        Assert.Equal(1, CountText("bool has = sim.World.Residents.Has(member);"));
        Assert.Equal(1, CountText("JobRules.HoldForCombat(sim, world, entity, sim.Tick);"));
        Assert.Equal(1, CountText("if (Economy.ArmyMorale.IsSoldierInDebt(sim, entity))")); // step 2 wave 2.4a: the debt goes through the port
        Assert.Equal(0, CountText("BattleRules.City(sim).IsSoldierInDebt(leader) ? rules.DebtStartPenalty : 0"));
        Assert.Equal(2, CountText("world.Ledger.Add(LedgerFlow.Found, item, 1);")); // the ledger and its flow
        Assert.Equal(0, CountText("camp.Treasury > 0 && party.StacksTaken > 0")); // a camp's own treasury is no part of the city
        Assert.Equal(0, CountText("settlements[i] = camp with { Treasury = 0, Garrison = 0 };"));
        Assert.Equal(0, CountText("// Storages.DeliverToStorages(sim, item, count);"));
        Assert.Equal(0, CountText("Log(\"Storages are full\");"));
        Assert.Equal(0, CountText("IBattleCity port = new Economy.CityPort(sim);"));
        Assert.Equal(0, CountText("Battle.BattleRules.City(sim).TakeSupplies(item, 1);"));
        Assert.Matches(StorageCall(), "Treasury.Steal(sim, gold);");
        Assert.DoesNotMatch(StorageCall(), "camp.Treasury");
    }

    [Fact]
    public void EveryLineOfTheAllowanceHasAReasonAndTheBattleModuleIsNeverOnIt()
    {
        Dictionary<string, (int Count, string Reason)> allowed = ReadAllowance();
        Assert.All(allowed, a => Assert.True(a.Value.Reason.Length >= 10, $"{a.Key}: the reason is missing"));
        Assert.All(allowed, a => Assert.True(a.Value.Count > 0, $"{a.Key}: a count of 0 is no allowance"));
        Assert.DoesNotContain(allowed.Keys, f => f.StartsWith("src/Core/Battle/", StringComparison.Ordinal));
        Assert.All(_moved, f => Assert.Contains(f, ScannedFiles()));
    }

    // The scanned sources, repo-relative with forward slashes.
    private static IEnumerable<string> ScannedFiles()
    {
        string core = Path.Combine(TestPaths.Root, "src", "Core");
        IEnumerable<string> files = Directory.EnumerateFiles(Path.Combine(core, "Battle"), "*.cs")
            .Concat(Directory.EnumerateFiles(Path.Combine(core, "Combat"), "*.cs"))
            .Concat(Directory.EnumerateFiles(Path.Combine(core, "Siege"), "*.cs"))
            .Select(Relative)
            .Concat(_raidTactics);
        return files.Distinct().Order(StringComparer.Ordinal);
    }

    private static string Relative(string path) => Path.GetRelativePath(TestPaths.Root, path).Replace('\\', '/');

    private static (int Count, string Sample) Count(string file)
    {
        int count = 0;
        string sample = string.Empty;
        int number = 0;
        foreach (string line in Code(File.ReadAllText(Path.Combine(TestPaths.Root, file))).Split('\n'))
        {
            number++;
            int here = CountText(line);
            if (here > 0 && sample.Length == 0)
            {
                sample = $"line {number}: {line.Trim()}";
            }

            count += here;
        }

        return (count, sample);
    }

    // References to the city on one line of code (comments and literals already gone, or dropped here for a single line).
    private static int CountText(string line) => _banned.Value.Count(Door().Replace(Code(line), "CityPort"));

    // The source without comments and string or character literals, line breaks kept.
    private static string Code(string source)
    {
        var code = new StringBuilder(source.Length);
        int i = 0;
        while (i < source.Length)
        {
            if (source[i] == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                while (i < source.Length && source[i] != '\n')
                {
                    i++;
                }
            }
            else if (source[i] == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                int end = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                int stop = end < 0 ? source.Length : end + 2;
                code.Append('\n', source.AsSpan(i, stop - i).Count('\n'));
                i = stop;
            }
            else
            {
                code.Append(source[i]);
                i++;
            }
        }

        return Literal().Replace(code.ToString(), "\"\"");
    }

    // The names of the city's types (from the assembly), its namespaces and its stores on the world.
    private static Regex BuildBanned()
    {
        string[] types = [.. typeof(CoreInfo).Assembly.GetTypes()
            .Where(t => t.Namespace is { } ns && _cityNamespaces.Contains(ns) && !t.IsNested && !t.Name.Contains('<', StringComparison.Ordinal)
                && t != typeof(Core.Economy.CityPort)) // the port's implementation is the door, not a way past it
            .Select(t => t.Name.Split('`')[0])
            .Concat(_cityNamespaces.Select(ns => ns["Core.".Length..]))
            .Distinct()
            .OrderByDescending(n => n.Length)];
        // A name followed by «=» or «:» is a member being set or a named argument (a camp's own `Treasury = 0`), never the type.
        string typePattern = $@"(?<![\w.])(?:{string.Join('|', types)})\b(?!\s*(?:=[^=>]|:))";
        string namespacePattern = $@"\bCore\.(?:{string.Join('|', _cityNamespaces.Select(ns => ns["Core.".Length..]))})\b";
        string memberPattern = $@"\b(?:world|World|w)\s*!?\.\s*(?:{string.Join('|', _worldMembers)})\b";
        return new Regex($"{typePattern}|{namespacePattern}|{memberPattern}", RegexOptions.CultureInvariant);
    }

    // path|count|reason per line; # starts a comment.
    private static Dictionary<string, (int Count, string Reason)> ReadAllowance()
    {
        var allowed = new Dictionary<string, (int, string)>(StringComparer.Ordinal);
        foreach (string raw in File.ReadLines(AllowPath))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            string[] parts = line.Split('|', 3);
            Assert.True(parts.Length == 3, $"BattleBoundary.allow.txt: '{line}' is not path|count|reason");
            Assert.True(allowed.TryAdd(parts[0].Trim(), (int.Parse(parts[1].Trim(), CultureInfo.InvariantCulture), parts[2].Trim())), $"{parts[0]} is listed twice");
        }

        return allowed;
    }
}
