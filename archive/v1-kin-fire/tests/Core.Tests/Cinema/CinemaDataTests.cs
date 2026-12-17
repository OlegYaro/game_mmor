using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.Cinema;
using Json.Schema;

namespace Core.Tests.Cinema;

/// <summary>
/// The cinema data (ADR 0019): data/ui/cinema.json against its schema and the parser's own checks, and the data out of the
/// content. The fonts and the look moved to data/ui/theme.json (ADR 0032, <c>Ui.UiThemeDataTests</c>).
/// </summary>
public sealed class CinemaDataTests
{
    private static string Path_ => Path.Combine(TestPaths.Data, CinemaFile.Folder, CinemaFile.FileName);

    private static string Text => File.ReadAllText(Path_);

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(Text)!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Fact]
    public void TheDataMatchesItsSchemaAndParses()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", CinemaFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(Text);
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);

        CinemaFile file = CinemaFile.Parse(Text);
        // The owner's open decisions start at the recommendations of docs/audit/_atm_4_cinema.md §4.
        Assert.Equal(CinemaLevel.Full, file.Defaults.Level);
        Assert.True(file.Defaults.RaidAutoPause);
        Assert.Equal(CinemaFile.SceneLevel, file.LevelOf(MomentKind.RaidArrived));
        Assert.Equal(CinemaFile.SceneLevel, file.LevelOf(MomentKind.EraReached));
        Assert.Equal(CinemaFile.LetterLevel, file.LevelOf(MomentKind.RaidWarning));
        Assert.True(file.Shake.Of(MomentKind.GateBroken) > file.Shake.Of(MomentKind.LadderPlaced));
        Assert.Equal(0f, file.Shake.Of(MomentKind.Found));
    }

    [Fact]
    public void TheParserRefusesAMissingMomentAScenePastTheLimitAndTheOldLookAndFonts()
    {
        string missing = Changed(root => root["moments"]!.AsArray().RemoveAt(0));
        string tooLong = Changed(root => root["timing"]!["shotHoldSeconds"] = 4.5);
        // The look and its fonts moved to data/ui/theme.json (ADR 0032): the old members are refused, not ignored.
        string direction = Changed(root => root["defaults"]!["direction"] = "classic");
        string fonts = Changed(root => root["fonts"] = new JsonArray());

        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(missing));
        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(tooLong));
        Assert.ThrowsAny<JsonException>(() => CinemaFile.Parse(direction));
        Assert.ThrowsAny<JsonException>(() => CinemaFile.Parse(fonts));
    }

    [Fact]
    public void TheContentSourceLeavesTheCinemaDataOut()
    {
        // Presentation: not content, not in the content hash, so tuning a scene never breaks a replay.
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path.StartsWith(CinemaFile.Folder + "/", StringComparison.Ordinal));
    }

}
