using Game.Cinema;

namespace Core.Tests.Cinema;

/// <summary>The chronicle book (ADR 0019): the limit, the cut after a load, the companion file round trip and the fallen.</summary>
public sealed class ChronicleTests
{
    private static ChronicleEntry Entry(long tick, string key = "chronicle.gate_broken", params TextArg[] args) =>
        new(tick, 0, 1, (int)(tick / 100), new TextLine(key, args), "mark_sword", 3, 4);

    [Fact]
    public void TheOldestEntriesGoBeyondTheLimit()
    {
        var book = new Chronicle(3);
        for (int i = 1; i <= 5; i++)
        {
            book.Add(Entry(i));
        }

        Assert.Equal([3L, 4L, 5L], book.Entries.Select(e => e.Tick));
    }

    [Fact]
    public void ALoadedSaveForgetsWhatCameAfterIt()
    {
        var book = new Chronicle(10);
        book.Add(Entry(100));
        book.Add(Entry(200));
        book.Add(Entry(300));

        book.TrimAfter(200);

        Assert.Equal([100L, 200L], book.Entries.Select(e => e.Tick));
    }

    [Fact]
    public void TheCompanionFileKeepsEveryFieldAndTheFallen()
    {
        var book = new Chronicle(10);
        book.Add(Entry(50, "chronicle.resident_killed", TextArg.Plain("Ann")));
        book.Add(Entry(60, "chronicle.era", TextArg.Key("title.era.village"), TextArg.Keys(["building.house.name", "building.field.name"])));
        book.Add(Entry(70, "chronicle.resident_killed", TextArg.Plain("Bram")));

        var read = new Chronicle(10);
        read.Load(book.ToJson());

        Assert.Equal(book.Entries.Select(e => (e.Tick, e.Year, e.Season, e.DayOfSeason, e.Line.Key, e.Mark, e.X, e.Y)),
            read.Entries.Select(e => (e.Tick, e.Year, e.Season, e.DayOfSeason, e.Line.Key, e.Mark, e.X, e.Y)));
        Assert.Equal(book.Entries[1].Line.Args, read.Entries[1].Line.Args);
        Assert.Equal(["Ann", "Bram"], read.Fallen());
        Assert.Equal("chronicle_42_256.json", Chronicle.FileName(42, 256));
    }

    [Fact]
    public void ABrokenFileThrowsAJsonError() =>
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => new Chronicle(5).Load("{ not json"));
}
