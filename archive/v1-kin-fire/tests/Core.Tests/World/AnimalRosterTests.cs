using Game.World;

namespace Core.Tests.World;

/// <summary>Which animals of the decorative life are shown: stable, limited by the wanted set, fading and entering instead of blinking.</summary>
public sealed class AnimalRosterTests
{
    private static readonly AnimalRoster.Box _frame = new(0, 0, 1000, 600);
    private static readonly AnimalRoster.Box _zone = _frame.Grow(500);

    private static AnimalRoster.Candidate Hen(int n, float x, float y) => new((ulong)n, AnimalRoster.AnimalKind.Hen, x, y, (uint)n * 2654435761u);

    private static AnimalRoster.Candidate Deer(int n, float x, float y) => new(1000UL + (ulong)n, AnimalRoster.AnimalKind.Deer, x, y, (uint)n * 40503u);

    private static List<AnimalRoster.Candidate> Yards(int count, float x0 = 10)
    {
        var list = new List<AnimalRoster.Candidate>();
        for (int i = 0; i < count; i++)
        {
            list.Add(Hen(i, x0 + (i * 15 % 900), 20 + (i * 11 % 500)));
        }

        return list;
    }

    [Fact]
    public void TheSameCandidatesOnHundredPassesChangeNothingAfterTheFirst()
    {
        var roster = new AnimalRoster();
        List<AnimalRoster.Candidate> places = Yards(30);
        roster.Update(places, _frame, _zone,0);
        Assert.Equal(30, roster.Spawned.Count);
        for (int pass = 0; pass < 100; pass++)
        {
            roster.Update(places, _frame, _zone,0);
            Assert.Empty(roster.Spawned);
            Assert.Empty(roster.Removed);
        }

        Assert.Equal(30, roster.Count);
    }

    [Fact]
    public void FiftyYardsGiveAStableForty()
    {
        var roster = new AnimalRoster();
        List<AnimalRoster.Candidate> places = Yards(50);
        for (int pass = 0; pass < 100; pass++)
        {
            roster.Update(places, _frame, _zone,0);
            Assert.Equal(AnimalRoster.MaxAnimals, roster.Count);
            if (pass > 0)
            {
                Assert.Empty(roster.Spawned);
                Assert.Empty(roster.Removed);
            }
        }
    }

    [Fact]
    public void TenForestEdgesGiveAStableFourDeerAndHensStillFillTheRest()
    {
        var roster = new AnimalRoster();
        List<AnimalRoster.Candidate> places = Yards(22);
        for (int i = 0; i < 10; i++)
        {
            places.Add(Deer(i, 100 + (i * 70), 300));
        }

        for (int pass = 0; pass < 100; pass++)
        {
            roster.Update(places, _frame, _zone,0);
            Assert.Equal(AnimalRoster.MaxDeer, roster.Deer);
            Assert.Equal(26, roster.Count);
            if (pass > 0)
            {
                Assert.Empty(roster.Spawned);
                Assert.Empty(roster.Removed);
            }
        }
    }

    [Fact]
    public void TheLimitCountsTheAnimalsOutsideTheRosterToo()
    {
        var roster = new AnimalRoster();
        roster.Update(Yards(50), _frame, _zone,3);
        Assert.Equal(AnimalRoster.MaxAnimals - 3, roster.Count);
    }

    [Fact]
    public void ANewAnimalInTheFrameEntersAndOneOutsideAppearsPlain()
    {
        var roster = new AnimalRoster();
        AnimalRoster.Candidate inside = Hen(1, 500, 300);
        AnimalRoster.Candidate outside = Hen(2, 1300, 300);
        roster.Update([inside, outside], _frame, _zone,0);
        Assert.Equal(2, roster.Spawned.Count);
        Assert.True(roster.Spawned.Single(s => s.Place.Key == 1).Entry);
        Assert.False(roster.Spawned.Single(s => s.Place.Key == 2).Entry);

        // Another one beyond the zone is not wanted at all.
        roster.Update([inside, outside, Hen(3, 5000, 300)], _frame, _zone,0);
        Assert.Empty(roster.Spawned);
        Assert.False(roster.Holds(3));
    }

    [Fact]
    public void ShiftingTheZoneDropsOnlyTheAnimalsOutsideTheFrame()
    {
        var roster = new AnimalRoster();
        List<AnimalRoster.Candidate> places = [Hen(1, 500, 300), Hen(2, -300, 300), Hen(3, 1300, 300)];
        roster.Update(places, _frame, _zone,0);
        Assert.Equal(3, roster.Count);

        // The camera moves right by 900: hen 1 is still in the frame, 2 leaves the zone, 3 comes into the frame.
        AnimalRoster.Box frame = new(900, 0, 1000, 600);
        roster.Update(places, frame, frame.Grow(500), 0);
        Assert.Contains(roster.Removed, r => r.Key == 2 && !r.Fade);
        Assert.DoesNotContain(roster.Removed, r => r.Key == 3);
        Assert.True(roster.Holds(3));
        Assert.False(roster.Holds(2));
    }

    [Fact]
    public void APlaceThatDisappearsInTheFrameFadesAndOutsideItGoesAtOnce()
    {
        var roster = new AnimalRoster();
        roster.Update([Hen(1, 500, 300), Hen(2, 1300, 300)], _frame, _zone,0);
        roster.Update([], _frame, _zone,0);
        Assert.Equal(2, roster.Removed.Count);
        Assert.True(roster.Removed.Single(r => r.Key == 1).Fade);
        Assert.False(roster.Removed.Single(r => r.Key == 2).Fade);
        Assert.Equal(0, roster.Count);
    }

    [Fact]
    public void AnAnimalInTheFrameKeepsItsPlaceWhenCrowdedOutAndAScaredOneFreesIt()
    {
        var roster = new AnimalRoster();
        List<AnimalRoster.Candidate> places = Yards(40);
        roster.Update(places, _frame, _zone,0);
        Assert.Equal(40, roster.Count);

        // Three fish splash: the limit shrinks, but nobody in the frame is taken away.
        roster.Update(places, _frame, _zone,3);
        Assert.Empty(roster.Removed);

        roster.Release(places[0].Key);
        Assert.Equal(39, roster.Count);
        Assert.False(roster.Holds(places[0].Key));
    }

    [Fact]
    public void ClearForgetsEverything()
    {
        var roster = new AnimalRoster();
        roster.Update([Deer(1, 100, 100)], _frame, _zone,0);
        Assert.Equal(1, roster.Deer);
        roster.Clear();
        Assert.Equal(0, roster.Count);
        Assert.Equal(0, roster.Deer);
    }
}
