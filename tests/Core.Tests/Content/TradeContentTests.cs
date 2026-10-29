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
        Assert.Equal([("healer", 180), ("blacksmith", 240), ("armorer", 300)], trade.Specialists.Select(s => (s.Profession, trade.HirePrice(s))));
        Assert.All(trade.Goods, g => Assert.True(g.Sell <= g.Buy, g.Item));
        Assert.Equal(trade.Levels[^1], trade.LevelAt(99));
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
    [InlineData("goods", 0, "sell", 3, ContentErrorKind.Validation, "$.items[0].goods[0].sell")]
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

        Assert.Equal(new PoachingDef("poach_resident", -10, 20, 25, 10, 2, 1, 10), poaching);
        Assert.Equal([[2, 3, 4], [2, 3, 4], [1, 2, 3]], trade.Specialists.Select(s => s.SettlementStock!.ToArray()));
        Assert.Equal(1, trade.Specialists[2].StockAt(0));
        Assert.Equal(3, trade.Specialists[2].StockAt(7));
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
