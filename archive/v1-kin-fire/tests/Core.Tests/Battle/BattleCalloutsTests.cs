using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Tests.Content;
using Game.World;

namespace Core.Tests.Battle;

/// <summary>
/// VIS-05: a broken gate, a breach and a destroyed engine get a big word over their place, told apart by whose they were; other events and
/// events without a place get none; every word has its ru and en line (<see cref="BattleCallouts"/>).
/// </summary>
public sealed class BattleCalloutsTests
{
    private static readonly ContentCatalog _content = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

    [Fact]
    [Trait("Req", "FR-UI-01")]
    [Trait("Req", "FR-COMBAT")]
    public void GatesBreachesAndEnginesGetTheirWordsByWhoseTheyWere()
    {
        Assert.Equal(new BattleCallout("ui.fx.callout.gate", 4, 5, true), BattleCallouts.Of(Event(CombatEventKind.GateBroken, "gate", string.Empty), _content));
        Assert.Equal(new BattleCallout("ui.fx.callout.enemy_gate", 4, 5, false), BattleCallouts.Of(Event(CombatEventKind.GateBroken, "gate", "enemy"), _content));
        Assert.Equal(new BattleCallout("ui.fx.callout.breach", 4, 5, true), BattleCallouts.Of(Event(CombatEventKind.WallBreached, "wall", string.Empty), _content));
        Assert.Equal(new BattleCallout("ui.fx.callout.breach", 4, 5, false), BattleCallouts.Of(Event(CombatEventKind.WallBreached, "wall", "enemy"), _content));
        Assert.Equal(new BattleCallout("ui.fx.callout.engine.ram", 4, 5, false), BattleCallouts.Of(Event(CombatEventKind.EngineDestroyed, "orc_ram", "enemy"), _content));
        Assert.Equal(new BattleCallout("ui.fx.callout.engine.catapult", 4, 5, true), BattleCallouts.Of(Event(CombatEventKind.EngineDestroyed, "siege_catapult", "player"), _content));
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void OtherEventsAndEventsWithoutAPlaceGetNoWord()
    {
        Assert.Null(BattleCallouts.Of(Event(CombatEventKind.EnemyKilled, "orc_warrior", string.Empty), _content));
        Assert.Null(BattleCallouts.Of(Event(CombatEventKind.EngineDestroyed, "orc_warrior", "enemy"), _content));
        Assert.Null(BattleCallouts.Of(Event(CombatEventKind.EngineDestroyed, "no_such_unit", "enemy"), _content));
        Assert.Null(BattleCallouts.Of(Event(CombatEventKind.GateBroken, "gate", string.Empty) with { X = -1, Y = -1 }, _content));
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void EveryWordHasItsLinesInBothLanguages()
    {
        Dictionary<string, string[]> rows = LocalizationTests.ReadCsv(out _);
        var keys = new List<string> { "ui.fx.callout.gate", "ui.fx.callout.enemy_gate", "ui.fx.callout.breach" };
        keys.AddRange(_content.Units.Where(u => u.Engine is not null).Select(u => "ui.fx.callout.engine." + u.Engine));
        Assert.All(keys, key =>
        {
            Assert.True(rows.TryGetValue(key, out string[]? row), key);
            Assert.All(row!, text => Assert.False(string.IsNullOrWhiteSpace(text), key));
        });
    }

    private static CombatEvent Event(CombatEventKind kind, string name, string reason) =>
        new(1, 10, kind, new EntityId(7, 1), EntityId.None, name, reason, 4, 5);
}
