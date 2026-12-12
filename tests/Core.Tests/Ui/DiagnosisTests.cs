using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Residents;
using Core.Siege.Engines;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.Ui;

/// <summary>The «почему не работает» lists of step 4, wave 4.7 (UX-40): the keys, their order and their states, read without changing the world.</summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class DiagnosisTests
{
    private static DiagnosisItem Item(IReadOnlyList<DiagnosisItem> list, string key) => list.Single(i => i.Key == key);

    [Fact]
    [Trait("Req", "UX-40")]
    public void TheHelpersTellWhetherItWorksAndWhatToLightFirst()
    {
        DiagnosisItem ok = new("a", DiagnosisState.Ok);
        DiagnosisItem warn = new("b", DiagnosisState.Warn, "fix");
        DiagnosisItem fail = new("c", DiagnosisState.Fail, "fix2");
        Assert.True(Diagnoses.Works([ok, warn]));
        Assert.False(Diagnoses.Works([ok, warn, fail]));
        Assert.Equal(fail, Diagnoses.First([ok, warn, fail]));
        Assert.Equal(warn, Diagnoses.First([ok, warn]));
        Assert.Null(Diagnoses.First([ok]));
        Assert.Equal([fail, warn], Diagnoses.Problems([ok, warn, fail], 5));
        Assert.Equal([fail], Diagnoses.Problems([ok, warn, fail], 1));
    }

    [Fact]
    [Trait("Req", "UX-40")]
    public void ANoBuildingAndAnUnfinishedOneEndTheListAtOneLine()
    {
        Simulation sim = NewResidentGame();
        Assert.Equal("building.gone", Assert.Single(BuildingDiagnosis.Of(sim, EntityId.None)).Key);

        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire");
        EntityId building = Place(sim, "campfire", x, y, give: false);
        DiagnosisItem built = Assert.Single(BuildingDiagnosis.Of(sim, building));
        Assert.Equal(("building.built", DiagnosisState.Fail), (built.Key, built.State));
        Assert.Equal(100, built.Need);
    }

    [Fact]
    [Trait("Req", "UX-40")]
    public void AFinishedBuildingStartsWithABuiltTick()
    {
        Simulation sim = NewResidentGame();
        EntityId fire = Build(sim, "campfire");
        DiagnosisItem first = BuildingDiagnosis.Of(sim, fire)[0];
        Assert.Equal(("building.built", DiagnosisState.Ok), (first.Key, first.State));
    }

    [Fact]
    [Trait("Req", "UX-40")]
    public void WithoutACentreNobodyComesAndTheListSaysSo()
    {
        Simulation sim = NewResidentGame();
        IReadOnlyList<DiagnosisItem> list = Arrivals.Diagnose(sim);
        Assert.Equal(DiagnosisState.Fail, Item(list, "arrivals.center").State);
        Assert.Equal("hall", Item(list, "arrivals.center").Fix);
        Assert.Equal(["arrivals.center", "arrivals.room", "arrivals.limit", "arrivals.food", "arrivals.quiet"], list.Select(i => i.Key));
    }

    [Fact]
    [Trait("Req", "UX-40")]
    public void ACentreAndFreePlacesTurnTheFirstTwoLinesGreen()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 2);
        IReadOnlyList<DiagnosisItem> list = Arrivals.Diagnose(sim);
        Assert.Equal(DiagnosisState.Ok, Item(list, "arrivals.center").State);
        Assert.Equal(DiagnosisState.Ok, Item(list, "arrivals.room").State);
        Assert.Equal(DiagnosisState.Ok, Item(list, "arrivals.quiet").State);
    }

    [Fact]
    [Trait("Req", "UX-40")]
    public void ACampaignAgainstNoSettlementFailsAtTheTarget()
    {
        Simulation sim = NewResidentGame();
        IReadOnlyList<DiagnosisItem> list = Core.Raids.CampaignRules.Diagnose(sim, 999, new UnitSelection([]));
        Assert.Equal("campaign.target", list[0].Key);
        Assert.Equal(DiagnosisState.Fail, list[0].State);
    }

    [Fact]
    [Trait("Req", "UX-40")]
    public void AnEngineWithoutACrewNamesTheCrewFirstAndAGoneOneSaysGone()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        Assert.Equal("engine.gone", Assert.Single(EngineRules.Diagnose(sim, EntityId.None)).Key);

        (int x, int y) = FlatArea(sim, 16, 6);
        EntityId catapult = Spawn(sim, "siege_catapult", FactionIds.Player, x + 2, y + 2);
        IReadOnlyList<DiagnosisItem> list = EngineRules.Diagnose(sim, catapult);
        Assert.Equal(DiagnosisState.Fail, Item(list, "engine.crew").State);
        Assert.Equal("crew", Item(list, "engine.crew").Fix);
        Assert.False(Diagnoses.Works(list));
        Assert.Equal("engine.crew", Diagnoses.First(list)!.Value.Key);
    }
}
