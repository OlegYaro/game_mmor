using System.Reflection;
using Core.Combat;

namespace Core.Tests.Content;

/// <summary>
/// The command mode turns every skip and rejection reason of <see cref="CommandOrders"/> into words (24.10.2026: no order
/// fails silently): each reason has its <c>ui.command.reason.*</c> key, and the two follow notes their <c>ui.command.note.*</c>.
/// </summary>
public sealed class CommandStringsTests
{
    [Fact]
    [Trait("Req", "FR-UI-11")]
    [Trait("Req", "FR-WAR-02")]
    public void EveryOrderReasonHasWords()
    {
        Dictionary<string, string[]> rows = LocalizationTests.ReadCsv(out _);
        string[] reasons = typeof(CommandOrders).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.Name != nameof(CommandOrders.LogCategory))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();

        Assert.Contains(CommandOrders.HeroSheltered, reasons);
        Assert.All(reasons, r => Assert.Contains("ui.command.reason." + r, rows.Keys));
        Assert.Contains("ui.command.note." + CommandOrders.HeroSheltered, rows.Keys);
        Assert.Contains("ui.command.note." + CommandOrders.HeroDown, rows.Keys);
        Assert.Contains("ui.command.reason." + CombatEvent.NotImplementedYet, rows.Keys);

        // Wave 5b-1: the refusals of the siege works (a ram at the barracks, a cauldron over the gate) are said the same way.
        string[] siege = typeof(Core.Siege.SiegeWorks).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();
        Assert.Contains(Core.Siege.SiegeWorks.EngineLimit, siege);
        Assert.All(siege, r => Assert.Contains("ui.command.reason." + r, rows.Keys));
    }
}
