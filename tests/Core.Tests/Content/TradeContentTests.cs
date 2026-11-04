using System.Text.Json.Nodes;
using Core.Content;

namespace Core.Tests.Content;

/// <summary>The trade balance (M5 slice C2, <c>data/balance/trade.json</c>): the real numbers and the checks.</summary>
public sealed class TradeContentTests
{
    private const string TradeFile = "balance/trade.json";

    // The real data with the trade file edited by `edit` (or left out when null).
    private static ContentLoadResult LoadWith(Action<JsonObject>? edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path != TradeFile)
            {
                source.Add(file.Path, file.Text);
            }
            else if (edit is not null)
            {
                JsonObject root = JsonNode.Parse(file.Text)!.AsObject();
                edit(root["items"]![0]!.AsObject());
                source.Add(file.Path, root.ToJsonString());
            }
        }

        return ContentCatalog.Load(source);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-NPC-14")]
    public void TheTradeDataHasTheProposedNumbers()
    {
        TradeBalanceDef trade = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!.Trade;

        Assert.True(trade.Provisional);
        Assert.Equal(["human"], trade.Races);
        Assert.Equal((3, 5, 9000, 20, "trade"), (trade.IntervalMinDays, trade.IntervalMaxDays, trade.StandTicks, trade.SpecialistMarkupPercent, trade.TradeReason));
        Assert.Equal([1, 2, 2], trade.Levels.Select(l => l.MaxSpecialists));
        // Wave 4 (plan §5): the armorer is cut from the MVP (hidden in professions.json, nobody offers it).
        Assert.Equal([("healer", 180), ("blacksmith", 240)], trade.Specialists.Select(s => (s.Profession, trade.HirePrice(s))));
        Assert.All(trade.Goods, g => Assert.True(g.Sell <= g.Buy, g.Item));
        Assert.Equal(trade.Levels[^1], trade.LevelAt(99));

        // Wave 3 (V2 = A, К11): prices from the work (buying ×2–3, selling ×0.3–0.4 of it; tools/analysis/economy_calc.py), bulk
        // goods per ten, swords, bows and ingots only from the town on, a market that comes back a quarter a day and moves its
        // price a tenth per lot within ×0.5…×2; no good can be bought cheap and sold dear anywhere.
        MarketDef market = Assert.IsType<MarketDef>(trade.Market);
        Assert.Equal((250, 100, 500, 2000), (market.RestorePermillePerDay, market.StepPermille, market.MinPricePermille, market.MaxPricePermille));
        Assert.Equal((18, 2, 1), Of("ore"));
        Assert.Equal((150, 21, 1), Of("sword"));
        Assert.Equal((28, 4, 10), Of("wood"));
        Assert.Equal(["ingot", "bow", "sword"], trade.Goods.Where(g => g.MinEra == "town").Select(g => g.Item));
        Assert.All(trade.Goods, g => Assert.True((long)g.Sell * market.MaxPricePermille < (long)g.Buy * market.MinPricePermille, g.Item));
        Assert.Empty(market.CheapGoods.Intersect(market.WantedGoods));

        // A processed good sells for at least one and a half times what its inputs would (К11, ECO-004): boards, blocks, flour.
        Assert.True(Unit("lumber").Sell >= 1.5m * 2 * Unit("wood").Sell);
        Assert.True(Unit("stone_block").Sell >= 1.5m * 2 * Unit("stone").Sell);
        Assert.True(Unit("flour").Sell >= 1.5m * 2 * Unit("wheat").Sell);
        Assert.True(Unit("ingot").Sell >= 1.5m * ((2 * Unit("ore").Sell) + Unit("wood").Sell));

        (int Buy, int Sell, int Lot) Of(string item) => trade.Goods.Single(g => g.Item == item) is var g ? (g.Buy, g.Sell, g.Lot) : default;

        (decimal Buy, decimal Sell) Unit(string item) => trade.Goods.Single(g => g.Item == item) is var g ? ((decimal)g.Buy / g.Lot, (decimal)g.Sell / g.Lot) : default;
    }

    [Theory]
    [Trait("Req", "FR-ECO-07")]
    [InlineData("minPricePermille", 1001)]
    [InlineData("maxPricePermille", 999)]
    public void BadMarketBoundsAreRejected(string member, int value)
    {
        ContentLoadResult result = LoadWith(trade => trade["market"]![member] = JsonValue.Create(value));

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.File == TradeFile && e.JsonPath.StartsWith("$.items[0].market", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void ACheapGoodThatIsWantedOrNoItemIsRejected()
    {
        ContentLoadResult both = LoadWith(trade => trade["market"]!["wantedGoods"]!.AsArray().Add("wood"));
        ContentLoadResult unknown = LoadWith(trade => trade["market"]!["cheapGoods"]!.AsArray().Add("silk"));

        Assert.Contains(both.Errors, e => e.Kind == ContentErrorKind.Validation && e.JsonPath == "$.items[0].market.wantedGoods");
        Assert.Contains(unknown.Errors, e => e.Kind == ContentErrorKind.Reference && e.JsonPath.StartsWith("$.items[0].market.cheapGoods", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheTradeBalanceIsRequired()
    {
        ContentLoadResult missing = LoadWith(null);

        Assert.Null(missing.Catalog);
        Assert.Contains(missing.Errors, e => e.Kind == ContentErrorKind.Missing && e.Message.Contains(nameof(TradeBalanceDef), StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Req", "FR-ECO-07")]
    [InlineData("goods", 0, "item", "gold", ContentErrorKind.Validation, "$.items[0].goods[0].item")]
    [InlineData("goods", 0, "item", "no_such_item", ContentErrorKind.Reference, "$.items[0].goods[0].item")]
    [InlineData("goods", 0, "sell", 30, ContentErrorKind.Validation, "$.items[0].goods[0].sell")]
    [InlineData("goods", 0, "sell", 8, ContentErrorKind.Validation, "$.items[0].goods[0].sell")] // wave 3 (К11): 8 × 2 ≥ 28 × 0.5, a round trip pays
    [InlineData("goods", 0, "minEra", "empire", ContentErrorKind.Reference, "$.items[0].goods[0].minEra")]
    [InlineData("goods", 1, "item", "wood", ContentErrorKind.Validation, "$.items[0].goods[1].item")]
    [InlineData("goods", 0, "minLevel", 5, ContentErrorKind.Validation, "$.items[0].goods[0].minLevel")]
    [InlineData("specialists", 0, "profession", "farmer", ContentErrorKind.Validation, "$.items[0].specialists[0].profession")]
    [InlineData("specialists", 0, "profession", "nobody", ContentErrorKind.Reference, "$.items[0].specialists[0].profession")]
    public void BadTradeEntriesAreRejected(string list, int index, string member, object value, ContentErrorKind kind, string path)
    {
        ContentLoadResult result = LoadWith(trade => trade[list]![index]![member] = value switch
        {
            int number => JsonValue.Create(number),
            _ => JsonValue.Create((string)value),
        });

        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal((kind, TradeFile, path), (error.Kind, error.File, error.JsonPath));
    }

    [Theory]
    [Trait("Req", "FR-ECO-07")]
    [InlineData("intervalMaxDays", 2, ContentErrorKind.Validation)]
    [InlineData("tradeReason", "raid_loot_x", ContentErrorKind.Reference)]
    [InlineData("tradeReason", "wood", ContentErrorKind.Reference)]
    public void BadTradeNumbersAreRejected(string member, object value, ContentErrorKind kind)
    {
        ContentLoadResult result = LoadWith(trade => trade[member] = value is int number ? JsonValue.Create(number) : JsonValue.Create((string)value));

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == kind && e.File == TradeFile && e.JsonPath == "$.items[0]." + member);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-FAC-04")]
    public void ThePoachingDataHasTheProposedNumbers()
    {
        TradeBalanceDef trade = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!.Trade;
        PoachingDef poaching = Assert.IsType<PoachingDef>(trade.Poaching);

        // Wave 4 (ECO-040): 70 % of the price at any level, below the town's hire (100 %) and the caravan's (120 %).
        Assert.Equal(new PoachingDef("poach_resident", -10, 20, 25, 10, 2, 1, 10, 70, 0), poaching);
        Assert.Equal([[2, 3, 4], [2, 3, 4]], trade.Specialists.Select(s => s.SettlementStock!.ToArray()));
        Assert.Equal(2, trade.Specialists[1].StockAt(0));
        Assert.Equal(4, trade.Specialists[1].StockAt(7));
        Assert.Equal(0, new TradeSpecialistDef("healer", 150).StockAt(1));
    }

    [Theory]
    [Trait("Req", "FR-NPC-14")]
    [InlineData("reason", "trade_x", ContentErrorKind.Reference)]
    [InlineData("limitDays", 30, ContentErrorKind.Validation)]
    [InlineData("limitCount", 0, ContentErrorKind.Validation)]
    public void BadPoachingNumbersAreRejected(string member, object value, ContentErrorKind kind)
    {
        ContentLoadResult result = LoadWith(trade => trade["poaching"]![member] = value is int number ? JsonValue.Create(number) : JsonValue.Create((string)value));

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == kind && e.File == TradeFile && e.JsonPath.StartsWith("$.items[0].poaching", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void ARaceThatIsNotThereIsRejected()
    {
        ContentLoadResult result = LoadWith(trade => trade["races"] = new JsonArray("elf"));

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Reference && e.JsonPath == "$.items[0].races[0]");
    }
}
