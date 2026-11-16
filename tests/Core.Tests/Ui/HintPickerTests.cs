using System.Text.Json;
using Core.Tests.Content;
using Game.Ui.Hints;
using Json.Schema;

namespace Core.Tests.Ui;

/// <summary>The newcomer's hints of the first raid (В16): the data, its schema, its texts and the choice of the hint.</summary>
public sealed class HintPickerTests
{
    private static string DataPath { get; } = Path.Combine(TestPaths.Data, HintsFile.Folder, HintsFile.FileName);

    private static HintsFile File { get; } = HintsFile.Parse(System.IO.File.ReadAllText(DataPath));

    [Fact]
    public void TheDataMatchesItsSchemaAndStaysOutOfTheContent()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(TestPaths.Data, "schema", HintsFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(System.IO.File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path == HintsFile.Folder + "/" + HintsFile.FileName);
    }

    [Fact]
    public void EveryPhaseHasAHintAndEveryTextIsShortAndTranslated()
    {
        foreach (HintPhase phase in Enum.GetValues<HintPhase>())
        {
            Assert.Contains(File.Hints, h => h.Phase == phase);
        }

        string[] lines = System.IO.File.ReadAllLines(Path.Combine(TestPaths.Locale, "strings.csv"));
        foreach (HintEntry hint in File.Hints)
        {
            string line = Assert.Single(lines, l => l.StartsWith(hint.Key + ",", StringComparison.Ordinal));
            string[] cells = line.Split(',');
            Assert.True(cells.Length >= 3 && cells[1].Length is > 0 and <= 60 && cells[2].Length is > 0 and <= 60, hint.Key);
        }
    }

    [Fact]
    public void ADuplicateIdIsRefused()
    {
        string json = System.IO.File.ReadAllText(DataPath).Replace("raid_deploy", "raid_threat", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => HintsFile.Parse(json));
    }

    [Fact]
    public void ANewPlayerGetsTheHintOfEachPhaseInTurn()
    {
        HintState state = HintState.Fresh;
        foreach (HintPhase phase in Enum.GetValues<HintPhase>())
        {
            HintEntry? hint = HintPicker.Pick(File, phase, state);
            Assert.NotNull(hint);
            Assert.Equal(phase, hint.Phase);
            state = state.With(hint.Id);
        }
    }

    [Fact]
    public void AShownHintDoesNotComeAgain()
    {
        HintState state = HintState.Fresh.With("raid_threat");
        Assert.Null(HintPicker.Pick(File, HintPhase.Threat, state));
        Assert.NotNull(HintPicker.Pick(File, HintPhase.Deploy, state));
    }

    [Fact]
    public void AfterTheLastHintTheSecondRaidIsQuiet()
    {
        HintEntry last = Assert.Single(File.Hints, h => h.Last && HintPicker.SeriesOf(h.Phase) == 0);
        HintState state = HintState.Fresh.With(last.Id);
        foreach (HintPhase phase in Enum.GetValues<HintPhase>().Where(p => HintPicker.SeriesOf(p) == 0))
        {
            Assert.Null(HintPicker.Pick(File, phase, state));
        }

        // Wave 3b (В16 for the storm): the raid's last hint leaves the first assault its own hints.
        Assert.Equal(HintPhase.Approach, HintPicker.Pick(File, HintPhase.Approach, state)?.Phase);
        HintEntry storm = Assert.Single(File.Hints, h => h.Last && HintPicker.SeriesOf(h.Phase) == 1);
        Assert.Null(HintPicker.Pick(File, HintPhase.Approach, state.With(storm.Id)));
        Assert.Null(HintPicker.Pick(File, HintPhase.Storm, state.With(storm.Id)));
    }

    [Fact]
    public void TurnedOffHintsNeverShow()
    {
        var off = new HintState(false, new HashSet<string>());
        foreach (HintPhase phase in Enum.GetValues<HintPhase>())
        {
            Assert.Null(HintPicker.Pick(File, phase, off));
        }
    }
}
