using Core.Factions;
using Core.Fog;
using Core.Sim;
using Core.WorldGen;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.Factions;

/// <summary>The read-only snapshot behind the factions window (M5 C1, FR-FAC-05, FR-UI-04).</summary>
public sealed class FactionsViewTests
{
    private const byte Player = FactionIds.Player;

    private static FactionView Of(Simulation sim, byte faction) => FactionsView.Build(sim).Single(f => f.Faction == faction);

    [Fact]
    [Trait("Req", "FR-FAC-05")]
    public void EveryAiFactionIsListedWithItsRelationAndStance()
    {
        Simulation sim = NewRealGame();
        sim.Step(10);

        IReadOnlyList<FactionView> view = FactionsView.Build(sim);

        Assert.Equal([Human, Orc], view.Select(f => f.Faction));
        Assert.Equal(("human", "good", 20, 20, FactionsView.Friendly), (view[0].RaceId, view[0].Side, view[0].Relation, view[0].Base, view[0].Stance));
        Assert.Equal(("orc", "evil", -80, -80, FactionsView.Hostile), (view[1].RaceId, view[1].Side, view[1].Relation, view[1].Base, view[1].Stance));
        Assert.All(view, f => Assert.Empty(f.Reasons));
    }

    [Theory]
    [Trait("Req", "FR-FAC-05")]
    [InlineData(-50, FactionsView.Hostile)]
    [InlineData(-20, FactionsView.Unfriendly)]
    [InlineData(-10, FactionsView.Neutral)]
    [InlineData(9, FactionsView.Neutral)]
    [InlineData(10, FactionsView.Friendly)] // the friend's discount applies from friendlyMin (10) on: the label must agree (wave 6)
    [InlineData(11, FactionsView.Friendly)]
    [InlineData(50, FactionsView.Alliance)]
    public void TheStanceFollowsTheBandsOfTheBalance(int wanted, string stance)
    {
        Simulation sim = NewRealGame();
        sim.Step(10);
        // The humans' base is 20, so a debug shift of (wanted - 20) gives the wanted relation.
        Assert.True(RelationRules.Add(sim, Player, Human, Id("debug"), 0, wanted - 20));

        Assert.Equal(wanted, Of(sim, Human).Relation);
        Assert.Equal(stance, Of(sim, Human).Stance);
    }

    [Fact]
    [Trait("Req", "FR-FAC-05")]
    public void TheEightLargestReasonsComeFirstBySizeAndTheRestIsGroupedAsOther()
    {
        Simulation sim = NewRealGame();
        sim.Step(10);
        int[] shifts = [1, -2, 3, -4, 5, -6, 7, -8, 9, -10];
        foreach (int shift in shifts)
        {
            Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, shift));
        }

        FactionView orc = Of(sim, Orc);

        Assert.Equal(-85, orc.Relation);
        Assert.Equal(FactionsView.MaxReasons + 1, orc.Reasons.Count);
        Assert.Equal([-10, 9, -8, 7, -6, 5, -4, 3], orc.Reasons.Take(FactionsView.MaxReasons).Select(r => r.Value));
        Assert.All(orc.Reasons.Take(FactionsView.MaxReasons), r => Assert.Equal(("debug", 1), (r.Reason, r.Count)));
        Assert.Equal(new FactionReasonView(FactionsView.OtherReason, 0, -1, 2), orc.Reasons[^1]);
        // The listed values and the rest add up to the whole shift.
        Assert.Equal(orc.Relation - orc.Base, orc.Reasons.Sum(r => r.Value));
    }

    [Fact]
    [Trait("Req", "FR-FAC-05")]
    public void EqualReasonsKeepTheirOrderAndFewReasonsAreNotGrouped()
    {
        Simulation sim = NewRealGame();
        sim.Step(10);
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 4));
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("poach_resident"), 7));
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, -4));

        IReadOnlyList<FactionReasonView> reasons = Of(sim, Orc).Reasons;

        Assert.Equal(3, reasons.Count);
        Assert.DoesNotContain(reasons, r => r.Reason == FactionsView.OtherReason);
        Assert.Equal(("poach_resident", 7), (reasons[0].Reason, reasons[0].Param));
        Assert.Equal([4, -4], reasons.Skip(1).Select(r => r.Value));
    }

    [Fact]
    [Trait("Req", "FR-FAC-05")]
    [Trait("Req", "FR-FAC-03")]
    public void TheMirroredFriendOfEvilModifierIsAVisibleReason()
    {
        Simulation sim = NewRealGame();
        sim.Step(10);
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 30));

        FactionView human = Of(sim, Human);

        Assert.Equal(new FactionReasonView("friend_of_evil", Orc, -15, 1), Assert.Single(human.Reasons));
        Assert.Equal(5, human.Relation);
        Assert.Equal(FactionsView.Neutral, human.Stance);
    }

    [Fact]
    [Trait("Req", "FR-FAC-05")]
    public void AFactionWithoutSettlementsHasAnEmptyList()
    {
        // Only orc sites on the map: the humans own no settlement.
        WorldMap probe = WorldGenerator.Generate(new WorldGenRequest(SmallSeed, SmallSize, Data.WorldGen));
        Simulation sim = NewSmallGame([new SettlementSite(Faction.Orc, probe.Start.X + 20, probe.Start.Y)]);

        Assert.Empty(Of(sim, Human).Settlements);
        Assert.Single(Of(sim, Orc).Settlements);
    }

    [Fact]
    [Trait("Req", "FR-FAC-05")]
    public void ASettlementShowsItsLevelOnlyOnceTheSiteIsExplored()
    {
        Simulation sim = NewSmallGame();
        sim.Step(5);
        SettlementRecord record = sim.World!.Factions.Settlements
            .Where(s => s.Faction == Orc)
            .MaxBy(s => Math.Max(Math.Abs(s.X - sim.World.Map.Start.X), Math.Abs(s.Y - sim.World.Map.Start.Y)));

        Assert.False(sim.World.Fog.IsExplored(record.X, record.Y));
        FactionSettlementView hidden = Of(sim, Orc).Settlements.Single(s => s.Id == record.Id);
        Assert.Equal(new FactionSettlementView(record.Id, false, string.Empty, 0, 0, 0, string.Empty), hidden);

        Assert.True(sim.World.Fog.Update([new RevealSource(record.X, record.Y, 2)]));

        FactionSettlementView seen = Of(sim, Orc).Settlements.Single(s => s.Id == record.Id);
        Assert.Equal(new FactionSettlementView(record.Id, true, "orc_camp", 1, record.X, record.Y, "strategic"), seen);
        Assert.Equal(Of(sim, Orc).Settlements.OrderBy(s => s.Id).Select(s => s.Id), Of(sim, Orc).Settlements.Select(s => s.Id));
    }
}
