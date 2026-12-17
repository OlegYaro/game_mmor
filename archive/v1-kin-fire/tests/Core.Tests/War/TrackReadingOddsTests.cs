using Core.Content;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.War;

/// <summary>
/// The odds of reading a raid's trail (concept rework step 3b, A2-06; <see cref="TrackReading"/>, <see cref="TrackingDef"/>): the pure functions,
/// and the walk of a synthetic trail of 15 marks on meadow by the same rules as the game's (a reading of 1–3 game hours before every mark, a
/// miss sends the scout circling an hour a circle, three circles in vain lose the trail) over the keys 1…200 of the rolls. Found here means he
/// stands at the camp's mark; the ambush there is a roll of its own (<see cref="ScoutingDef.LossPermille"/>). The trail is the way back of a
/// typical first raid (two fled a broken raid: strength 900 by the data). The targets are the plan's:
/// a fresh way back read by a lodge's scout is found at least 850 times in 1000 with a median of 24–48 game hours, a week-old one 250–450
/// times, a resident on his own slower and rarer.
/// </summary>
public sealed class TrackReadingOddsTests(ITestOutputHelper output)
{
    private const int Marks = 15;
    private const int Keys = 200;
    private const int TilesBetweenMarks = 16;

    private static ScoutingDef Scouting => SimTestData.Real.Campaign.Scouting!;

    private static TrackingDef Rules => Scouting.Tracking;

    private static RaidTrailDef Trail => SimTestData.Real.Raids.Trail!;

    private static long TicksPerDay => new Calendar(SimTestData.Real.Time).TicksPerDay;

    private static long TicksPerHour => TicksPerDay / Calendar.HoursPerDay;

    // The way back of a typical first raid (the full gauge: four fighters, two fall, two flee a broken raid without loot).
    private static int FirstRaidsWayBack => TrailRules.RetreatStrengthOf(Trail, 2, loot: false, brokenWithFugitives: true);

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheChanceIsTheStrengthTimesTheSkillTimesTheGroundAndTheCirclesFindLess()
    {
        Assert.Equal(900, TrackReading.ChanceOf(Rules, 900, fromLodge: true, 1000));
        Assert.Equal(900 * Rules.AloneSkillPermille / 1000, TrackReading.ChanceOf(Rules, 900, fromLodge: false, 1000));
        Assert.Equal(900 * Rules.Terrain.Ford / 1000, TrackReading.ChanceOf(Rules, 900, fromLodge: true, Rules.Terrain.Ford));
        Assert.Equal(1000, TrackReading.ChanceOf(Rules, 1500, fromLodge: true, 1000)); // never more than sure
        Assert.Equal(0, TrackReading.ChanceOf(Rules, -5, fromLodge: true, 1000));

        // A reading that holds goes on; a miss starts the circles; a circle finds at its share of the chance; the third circle in vain loses it.
        Assert.Equal((ScoutMode.Reading, 0, true), TrackReading.Next(Rules, ScoutMode.Reading, 0, 600, 599));
        Assert.Equal((ScoutMode.Circling, 0, false), TrackReading.Next(Rules, ScoutMode.Reading, 0, 600, 600));
        int circle = 600 * Rules.CircleChancePermille / 1000;
        Assert.Equal((ScoutMode.Reading, 0, true), TrackReading.Next(Rules, ScoutMode.Circling, 2, 600, circle - 1));
        Assert.Equal((ScoutMode.Circling, 1, false), TrackReading.Next(Rules, ScoutMode.Circling, 0, 600, circle));
        Assert.Equal((ScoutMode.Circling, 2, false), TrackReading.Next(Rules, ScoutMode.Circling, 1, 600, circle));
        Assert.Equal((ScoutMode.Returning, Rules.MissesToLose, false), TrackReading.Next(Rules, ScoutMode.Circling, Rules.MissesToLose - 1, 600, circle));

        // The circles widen by the data, the last repeating; a reading takes the data's hours.
        Assert.Equal([8, 16, 24], Rules.CircleRadii);
        Assert.Equal((8, 16, 24, 24), (TrackReading.CircleRadius(Rules, 0), TrackReading.CircleRadius(Rules, 1), TrackReading.CircleRadius(Rules, 2),
            TrackReading.CircleRadius(Rules, 7)));
        Assert.Equal((Rules.ReadHoursMin, Rules.ReadHoursMax), (TrackReading.ReadHours(Rules, 0), TrackReading.ReadHours(Rules, 999)));
        Assert.Equal(Enumerable.Range(Rules.ReadHoursMin, Rules.ReadHoursMax - Rules.ReadHoursMin + 1),
            Enumerable.Range(0, 1000).Select(r => TrackReading.ReadHours(Rules, r)).Distinct().Order());

        // The rolls repeat for the same key and spread over the range.
        Assert.Equal(TrackReading.Roll(7, 3, 100, 500, TrackReading.ReadRollSalt, 1000), TrackReading.Roll(7, 3, 100, 500, TrackReading.ReadRollSalt, 1000));
        Assert.True(Enumerable.Range(0, 400).Select(i => TrackReading.Roll(7, 3, 100, i, TrackReading.ReadRollSalt, 1000)).Distinct().Count() > 300);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AFreshWayBackIsFoundByALodgesScoutInADayOrTwo()
    {
        RaidTrail trail = Synthetic(FirstRaidsWayBack);
        (int found, long median) = Odds(trail, start: 0, fromLodge: true);
        output.WriteLine($"fresh, lodge: found {found}‰, median {median / TicksPerHour} h");
        Assert.True(found >= 850, $"a fresh trail is found {found} times in 1000");
        Assert.InRange(median / TicksPerHour, 24, 48);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AWeekOldTrailIsFoundAboutOnceInThree()
    {
        RaidTrail trail = Synthetic(FirstRaidsWayBack);
        (int found, long median) = Odds(trail, start: TicksPerDay * 7, fromLodge: true);
        output.WriteLine($"a week old, lodge: found {found}‰, median {median / TicksPerHour} h");
        Assert.InRange(found, 250, 450);
        Assert.False(TrailRules.IsCold(Trail, trail, trail.Marks[1], TicksPerDay * 7, TicksPerDay));
        Assert.True(TrailRules.IsCold(Trail, trail, trail.Marks[1], TicksPerDay * 19, TicksPerDay), "cold after three weeks");
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AResidentOnHisOwnReadsSlowerAndFindsLessOften()
    {
        RaidTrail trail = Synthetic(FirstRaidsWayBack);
        (int scoutFound, long scoutMedian) = Odds(trail, start: 0, fromLodge: true);
        (int aloneFound, long aloneMedian) = Odds(trail, start: 0, fromLodge: false);
        output.WriteLine($"fresh, alone: found {aloneFound}‰, median {aloneMedian / TicksPerHour} h");
        Assert.True(aloneFound < scoutFound, $"a resident finds {aloneFound}, a scout {scoutFound}");
        Assert.True(aloneMedian > scoutMedian, $"a resident takes {aloneMedian} ticks, a scout {scoutMedian}");
    }

    // A trail of 15 marks of `strength` laid at tick 0, a travel cell apart.
    private static RaidTrail Synthetic(int strength) => new(1, 1, 1, 1, TrailLeg.Retreat, 0,
        [.. Enumerable.Range(0, Marks).Select(i => new TrailMark(i * TilesBetweenMarks, TrailMarkKind.Path, strength))], 0);

    // In thousandths, how often the trail is read to its camp over the keys, and the median ticks of those found.
    private static (int Found, long Median) Odds(RaidTrail trail, long start, bool fromLodge)
    {
        var hours = new List<long>();
        for (int key = 1; key <= Keys; key++)
        {
            (bool found, long ticks) = Walk((ulong)key, trail, start, fromLodge);
            if (found)
            {
                hours.Add(ticks);
            }
        }

        hours.Sort();
        return (hours.Count * 1000 / Keys, hours.Count == 0 ? long.MaxValue : hours[hours.Count / 2]);
    }

    // The walk of the scout from the trail's first mark (just reached) to its camp by TrackReading's rules: found, and the ticks it took.
    private static (bool Found, long Ticks) Walk(ulong key, RaidTrail trail, long start, bool fromLodge)
    {
        const int Scout = 1;
        long tick = start + (TrackReading.ReadHours(Rules, TrackReading.Roll(key, Scout, start, start, TrackReading.HoursRollSalt, 1000)) * TicksPerHour);
        ScoutMode mode = ScoutMode.Reading;
        int misses = 0;
        int at = 0;
        while (at < trail.LastMark)
        {
            int strength = TrailRules.StrengthAt(Trail, trail, trail.Marks[at + 1], tick, TicksPerDay);
            int chance = TrackReading.ChanceOf(Rules, strength, fromLodge, Rules.Terrain.Meadow);
            (mode, misses, bool advance) = TrackReading.Next(Rules, mode, misses, chance, TrackReading.Roll(key, Scout, start, tick, TrackReading.ReadRollSalt, 1000));
            if (advance)
            {
                long next = tick + TrackReading.WalkTicks(Scouting, TilesBetweenMarks, fromLodge);
                at++;
                if (at < trail.LastMark)
                {
                    next += TrackReading.ReadHours(Rules, TrackReading.Roll(key, Scout, start, tick, TrackReading.HoursRollSalt, 1000)) * TicksPerHour;
                }

                tick = next;
            }
            else if (mode == ScoutMode.Returning)
            {
                return (false, tick - start);
            }
            else
            {
                tick += TicksPerHour;
            }
        }

        return (true, tick - start);
    }
}
