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
    public void TheTradeDataHasTheProposedNumbers()
    {
        TradeBalanceDef trade = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!.Trade;

        Assert.True(trade.Provisional);
        Assert.Equal(["human"], trade.Races);
        Assert.Equal((3, 5, 9000, "trade"), (trade.IntervalMinDays, trade.IntervalMaxDays, trade.StandTicks, trade.TradeReason));
        Assert.All(trade.Goods, g => Assert.True(g.Sell <= g.Buy, g.Item));

        // Step 2 wave 2.4б (CUT-12): constant prices per ten for every good (wave 3, V2 = A: buying ×2–3 of the work an item takes;
        // tools/analysis/economy_calc.py), the per-one goods turned into per ten at the same price; ore from the village era on (P-269),
        // swords, bows and ingots from the town on. Selling brings half the old list price (P-270: the market's saturation and purse used
        // to halve a bulk sale).
        Assert.Equal(10, TradeBalanceDef.PriceCount);
        Assert.Equal((180, 10), Of("ore"));
        Assert.Equal((560, 40), Of("ingot"));
        Assert.Equal((900, 60), Of("bow"));
        Assert.Equal((1500, 105), Of("sword"));
        Assert.Equal((28, 2), Of("wood"));
        Assert.Equal((40, 3), Of("stone"));
        Assert.Equal(["ore"], trade.Goods.Where(g => g.MinEra == "village").Select(g => g.Item));
        Assert.Equal(["ingot", "bow", "sword"], trade.Goods.Where(g => g.MinEra == "town").Select(g => g.Item));

        // A processed good sells for at least one and a half times what its inputs would (К11, ECO-004): boards, blocks, flour.
        Assert.True(Unit("lumber").Sell >= 1.5m * 2 * Unit("wood").Sell);
        Assert.True(Unit("stone_block").Sell >= 1.5m * 2 * Unit("stone").Sell);
        Assert.True(Unit("flour").Sell >= 1.5m * 2 * Unit("wheat").Sell);
        Assert.True(Unit("ingot").Sell >= 1.5m * ((2 * Unit("ore").Sell) + Unit("wood").Sell));

        (int Buy, int Sell) Of(string item) => trade.Goods.Single(g => g.Item == item) is var g ? (g.Buy, g.Sell) : default;

        (decimal Buy, decimal Sell) Unit(string item) =>
            trade.Goods.Single(g => g.Item == item) is var g ? ((decimal)g.Buy / TradeBalanceDef.PriceCount, (decimal)g.Sell / TradeBalanceDef.PriceCount) : default;
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-FAC-04")]
    public void TheFriendsDiscountNeverBuysBelowTheSalePrice()
    {
        // 28 × 0.9 × the trader's 0.8 < 27 × the trader's 1.2: with the discount wood could be bought for less than it sells for.
        ContentLoadResult result = LoadWith(trade => trade["goods"]![0]!["sell"] = JsonValue.Create(27));

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Validation && e.JsonPath.EndsWith("friendPerks.marketDiscountPermille", StringComparison.Ordinal));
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
    [InlineData("goods", 0, "minEra", "empire", ContentErrorKind.Reference, "$.items[0].goods[0].minEra")]
    [InlineData("goods", 1, "item", "wood", ContentErrorKind.Validation, "$.items[0].goods[1].item")]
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
    [Trait("Req", "FR-ECO-07")]
    public void ARaceThatIsNotThereIsRejected()
    {
        ContentLoadResult result = LoadWith(trade => trade["races"] = new JsonArray("elf"));

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Reference && e.JsonPath == "$.items[0].races[0]");
    }
}
