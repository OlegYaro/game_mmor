using Core.Combat;
using Core.Sim;
using Game.Battle;
using Game.Ui;

namespace Core.Tests.Ui;

/// <summary>The four gestures, the line a right drag draws, the advisor's pick and the card's words (step 4, wave 4.7: A3-24, UX-40).</summary>
public sealed class GestureRulesTests
{
    [Fact]
    [Trait("Req", "A3-24")]
    public void ThereAreFourGesturesAndEveryHintLineIsShort()
    {
        Assert.Equal(["select", "act", "face", "pause"], GestureRules.Four);
        Assert.Equal("ui.command.hint.attack", GestureRules.RightClickHint(CommandTarget.Attack));
        Assert.Equal("ui.command.hint.sortie", GestureRules.RightClickHint(CommandTarget.Attack, enemyEngine: true));
        Assert.Equal("ui.command.hint.tower_full", GestureRules.RightClickHint(CommandTarget.Station, tower: true, full: true));
        Assert.Null(GestureRules.RightClickHint(CommandTarget.None));
    }

    [Theory]
    [InlineData(0, 0, 10, false)]
    [InlineData(3, 4, 5, true)]
    [InlineData(3, 3, 5, false)]
    [InlineData(-9, 0, 8, true)]
    [Trait("Req", "A3-24")]
    public void ADragNeedsTheThresholdInAnyDirection(int dx, int dy, int threshold, bool drag) =>
        Assert.Equal(drag, GestureRules.IsDrag(dx, dy, threshold));

    [Theory]
    [InlineData(10, 0, 1, 0)]
    [InlineData(10, 3, 1, 0)]
    [InlineData(10, 6, 1, 1)]
    [InlineData(0, -7, 0, -1)]
    [InlineData(-5, -5, -1, -1)]
    [InlineData(0, 0, 0, 0)]
    [Trait("Req", "A3-24")]
    public void TheDragFacesOneOfEightDirections(int dx, int dy, int sx, int sy) =>
        Assert.Equal((sx, sy), GestureRules.Step(dx, dy));

    [Fact]
    [Trait("Req", "A3-24")]
    public void TheLineHasDistinctTilesInRanksAndIsCentredOnTheDragStart()
    {
        IReadOnlyList<(int X, int Y)> slots = GestureRules.LineSlots(20, 20, (1, 0), 30);
        Assert.Equal(30, slots.Count);
        Assert.Equal(30, slots.Distinct().Count());
        Assert.Equal(GestureRules.RankWidth, slots.Count(s => s.X == 20)); // the front rank crosses the facing at the tile
        Assert.Empty(GestureRules.LineSlots(0, 0, (1, 0), 0));
    }

    [Fact]
    [Trait("Req", "A3-24")]
    public void FightersTakeSlotsWithoutCrossingTheLine()
    {
        (int X, int Y)[] from = [(0, 5), (0, 1), (0, 3)];
        IReadOnlyList<(int X, int Y)> slots = GestureRules.LineSlots(10, 10, (1, 0), 3);
        int[] pick = GestureRules.Assign(from, slots, (1, 0));
        Assert.Equal(3, pick.Distinct().Count());
        // Left to right across the facing: the lowest y takes the lowest slot y.
        Assert.True(slots[pick[1]].Y < slots[pick[2]].Y && slots[pick[2]].Y < slots[pick[0]].Y);
    }

    [Fact]
    [Trait("Req", "A3-24")]
    public void TheAdvisorLightsAtMostTwoThingsTheSignFirst()
    {
        DiagnosisItem fail = new("engine.shot", DiagnosisState.Fail, "stock");
        DiagnosisItem warn = new("engine.crew", DiagnosisState.Warn, "crew", 1, 3);
        DiagnosisItem fine = new("engine.set_up", DiagnosisState.Ok);
        (string, IReadOnlyList<DiagnosisItem>)[] engines =
        [
            ("a", [fine, warn, fail]),
            ("b", [fine]),
            ("c", [warn]),
        ];
        IReadOnlyList<AdviceLine> lines = BattleAdvice.Pick(engines, 0);
        Assert.Equal(2, lines.Count);
        Assert.Equal(fail, lines[0].Item);
        Assert.Equal("c", lines[1].Subject);

        IReadOnlyList<AdviceLine> withSign = BattleAdvice.Pick(engines, 2);
        Assert.Equal(2, withSign.Count);
        Assert.Equal((BattleAdvice.SignKey, 2), (withSign[0].Item.Key, withSign[0].Item.Value));
        Assert.Equal("a", withSign[1].Subject);
        Assert.Empty(BattleAdvice.Pick([("x", [fine])], 0));
    }

    [Fact]
    [Trait("Req", "UX-40")]
    public void TheCardsWordsCarryTheSignTheKeyAndTheNumbers()
    {
        Func<string, string> tr = k => k == "ui.why.engine.crew" ? "Crew {0} of {1}" : k;
        DiagnosisItem crew = new("engine.crew", DiagnosisState.Warn, "crew", 1, 3);
        Assert.Equal("ui.why.engine.crew", WhyText.LineKey(crew));
        Assert.Equal("ui.why.fix.crew", WhyText.FixKey(crew));
        Assert.Null(WhyText.FixKey(new DiagnosisItem("engine.shot", DiagnosisState.Ok)));
        Assert.Equal("Crew 1 of 3", WhyText.Line(crew, tr));
        Assert.StartsWith(WhyText.Sign(DiagnosisState.Warn), WhyText.WithSign(crew, tr));
        Assert.NotEqual(WhyText.Sign(DiagnosisState.Ok), WhyText.Sign(DiagnosisState.Fail));
    }
}
