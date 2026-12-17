using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.Battle;
using Json.Schema;

namespace Core.Tests.Battle;

/// <summary>
/// The battle mode's view data (iteration 2, Б22, step 3a-0, 03_combat_design §17.5 and §17.10): data/ui/battle.json matches its
/// schema, has the design numbers and stays out of the content (the view never changes the simulation).
/// </summary>
public sealed class BattleViewDataTests
{
    private static string DataPath => Path.Combine(TestPaths.Data, BattleViewFile.Folder, BattleViewFile.FileName);

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheDataMatchesItsSchemaHasTheDesignNumbersAndStaysOutOfTheContent()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", BattleViewFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);

        BattleViewFile view = BattleViewFile.Parse(File.ReadAllText(DataPath));
        Assert.Equal((12, 40), (view.MarginTiles, view.MinBoundsTiles));
        Assert.Equal((0.6f, 0.4f), (view.IntroSeconds, view.EnterCameraSeconds));
        Assert.Equal((true, false, true), (view.AutoPauseDeploy, view.EventCamera, view.SlowStart));
        Assert.Equal((0.5f, 4), (view.SlowStartScale, view.DelegateMaxSpeed));
        Assert.Equal((10f, 12_000), (view.ResultAutoCloseSeconds, view.FastFrameBudgetMicroseconds));
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path == BattleViewFile.Folder + "/" + BattleViewFile.FileName);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheParserRefusesNumbersOutOfRangeAndUnknownFields()
    {
        Assert.ThrowsAny<Exception>(() => BattleViewFile.Parse(Changed(r => r["marginTiles"] = 65)));
        Assert.ThrowsAny<Exception>(() => BattleViewFile.Parse(Changed(r => r["slowStartScale"] = 2.0)));
        Assert.ThrowsAny<Exception>(() => BattleViewFile.Parse(Changed(r => r["zoomOnHit"] = true)));
        Assert.ThrowsAny<Exception>(() => BattleViewFile.Parse(Changed(r => r.Remove("introSeconds"))));
    }
}
