using Core.Content;
using Core.Heroes;
using Core.Sim;
using Core.Tests.Heroes;
using Core.Tests.Sim;
using Core.WorldGen;

namespace Core.Tests.Loot;

/// <summary>Iteration 2 (I5): a blueprint found when the chief knows the whole list is gold, not a lost roll.</summary>
[Collection(LootTestWorld.Collection)]
public sealed class BlueprintExhaustTests
{
    // Ruins that always hold a blueprint (the real chance is 350 in 1000), so one opening is enough.
    private static readonly Lazy<ContentCatalog> _sure = new(() => SimTestData.WithFiles(
        ("balance/loot.json", json => json.Replace("\"blueprintChancePermille\": 350", "\"blueprintChancePermille\": 1000", StringComparison.Ordinal))));

    private static Simulation NewGame() =>
        Simulation.CreateNewGame(_sure.Value, new NewGameOptions(LootTestWorld.Map.Seed, LootTestWorld.Size, Difficulty.Normal), null, LootTestWorld.Map);

    private static void OpenRuins(Simulation sim)
    {
        PointOfInterest ruins = LootTestWorld.First(PoiKind.Ruins);
        LootTestWorld.PlaceHeroNear(sim, ruins.X, ruins.Y, 1);
        sim.Enqueue(new OpenPointOfInterestCommand(ruins.X, ruins.Y));
        HeroTestWorld.StepUntil(sim, () => sim.World!.Pois.IsOpenedAt(ruins.X, ruins.Y), limit: 500);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void ARuinsBlueprintOfAnUnknownListIsLearnedAndPaysNoGold()
    {
        Simulation sim = NewGame();
        Assert.Empty(sim.World!.Chief.Blueprints);

        OpenRuins(sim);

        Assert.Single(sim.World.Chief.Blueprints);
        ChiefEvent found = Assert.Single(sim.World.ChiefEvents, e => e.Kind == ChiefEventKind.BlueprintFound);
        Assert.Equal(0, found.Amount);
        Assert.NotEmpty(found.Name);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void ABlueprintRolledWhenTheWholeListIsKnownPaysGoldInstead()
    {
        Simulation sim = NewGame();
        IReadOnlyList<string> list = sim.Content.Loot.TableOf("ruins")!.Blueprints!;
        foreach (string id in list)
        {
            Assert.True(GearRules.LearnBlueprint(sim, id, "test"));
        }

        int known = sim.World!.Chief.Blueprints.Count;
        int events = sim.World.ChiefEvents.Count(e => e.Kind == ChiefEventKind.BlueprintFound);
        int before = sim.World.Treasury;

        OpenRuins(sim);

        // The roll is not lost: no new blueprint, the chief's gold for a duplicate, and an event carrying it.
        Assert.Equal(known, sim.World.Chief.Blueprints.Count);
        ChiefEvent paid = sim.World.ChiefEvents.Last(e => e.Kind == ChiefEventKind.BlueprintFound);
        Assert.Equal(events + 1, sim.World.ChiefEvents.Count(e => e.Kind == ChiefEventKind.BlueprintFound));
        Assert.Equal(sim.Content.Chief.DuplicateGearGold, paid.Amount);
        Assert.Equal("ruins", paid.Reason);
        Assert.True(sim.World.Treasury - before >= sim.Content.Chief.DuplicateGearGold);
    }
}
