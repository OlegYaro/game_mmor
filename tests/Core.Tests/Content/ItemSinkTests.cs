using Core.Content;
using Core.Tests.Sim;

namespace Core.Tests.Content;

/// <summary>Iteration 2 (I5): every item of the base content has a sink — something that takes it up (no dead stock).</summary>
public sealed class ItemSinkTests
{
    // The ids of everything that uses an item up: recipe inputs, building costs, recruit weapons, ammunition, forge costs,
    // food (eaten), firewood (burned).
    private static HashSet<string> Sinks(ContentCatalog content)
    {
        HashSet<string> sinks = [];
        sinks.UnionWith(content.Recipes.SelectMany(r => r.Inputs).Select(i => i.Item));
        sinks.UnionWith(content.Buildings.SelectMany(b => b.Levels).SelectMany(l => l.Cost).Select(i => i.Item));
        sinks.UnionWith(content.Combat.SoldierRules.Recruits.Select(r => r.Weapon));
        sinks.UnionWith(content.Units.Select(u => u.AmmoItem).OfType<string>());
        sinks.UnionWith(content.Gear.Where(g => g.Forge is not null).SelectMany(g => g.Forge!.Cost).Select(i => i.Item));
        sinks.UnionWith(content.Items.Where(i => i.FoodValue > 0).Select(i => i.Id));
        sinks.Add(content.Time.FirewoodItem);
        return sinks;
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void EveryItemHasASink()
    {
        ContentCatalog content = SimTestData.Real;
        HashSet<string> sinks = Sinks(content);

        Assert.All(content.Items, item => Assert.True(sinks.Contains(item.Id), $"item '{item.Id}' has no sink"));
    }
}
