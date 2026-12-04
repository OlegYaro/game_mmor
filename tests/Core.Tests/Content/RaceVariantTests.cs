using Core.Content;
using Core.Tests.Sim;

namespace Core.Tests.Content;

/// <summary>
/// Iteration 2 (I2): a building the player cannot place that stands in a human settlement (the player's race) must say what it
/// is — a race variant of a building the player has, or the market Core trades at — so no human village shows a building that
/// does nothing and has no counterpart.
/// </summary>
public sealed class RaceVariantTests
{
    private const string PlayerRace = "human";

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void EveryUnplaceableBuildingOfAHumanSettlementIsExplained()
    {
        ContentCatalog content = SimTestData.Real;
        IEnumerable<string> used = content.SettlementTemplates.Where(t => t.Race == PlayerRace).SelectMany(t => t.Buildings).Select(b => b.Building).Distinct();

        List<string> unexplained = [];
        foreach (string id in used)
        {
            BuildingDef def = content.Buildings.Single(b => b.Id == id);
            // Step 2 wave 2.4б (CUT-12): nothing trades at a human town's market any more; it stays in the towns as scenery.
            bool linked = def.RaceVariantOf is not null || string.Equals(id, "market", StringComparison.Ordinal);
            if (!def.PlayerBuildable && !linked)
            {
                unexplained.Add(id);
            }
        }

        Assert.Empty(unexplained);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void ARaceVariantNamesABuildingThePlayerCanPlace()
    {
        ContentCatalog content = SimTestData.Real;
        BuildingDef[] variants = [.. content.Buildings.Where(b => b.RaceVariantOf is not null)];

        Assert.Equal(["human_hall", "orc_bonfire", "orc_hall", "orc_hut"], variants.Select(v => v.Id).Order(StringComparer.Ordinal));
        Assert.All(variants, v =>
        {
            Assert.False(v.PlayerBuildable);
            Assert.True(content.Buildings.Single(b => b.Id == v.RaceVariantOf).PlayerBuildable);
        });
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void ARaceVariantOfABuildingThePlayerCannotPlaceIsRejected()
    {
        Func<string, string> edit = json => json.Replace("\"raceVariantOf\": \"house\"", "\"raceVariantOf\": \"human_hall\"", StringComparison.Ordinal);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => SimTestData.WithFiles(("buildings/buildings.json", edit)));

        Assert.Contains("raceVariantOf", error.Message, StringComparison.Ordinal);
    }
}
