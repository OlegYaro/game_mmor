using Game.World;

namespace Core.Tests.World;

// Q22 (VIS-19): the weather is a pure function of the world's seed, the day and the hour — the same everywhere, nothing stored;
// warm days get rain and now and then a storm, winter days a blizzard and never rain; a spell rises and falls instead of popping.
public sealed class WeatherRulesTests
{
    [Fact]
    public void TheSameWorldAndDayGiveTheSameWeatherAndDifferentWorldsDiffer()
    {
        for (long day = 0; day < 50; day++)
        {
            Assert.Equal(WeatherRules.At(42, day, 9.5f, false), WeatherRules.At(42, day, 9.5f, false));
            Assert.Equal(WeatherRules.SpellOf(42, day), WeatherRules.SpellOf(42, day));
        }

        Assert.NotEqual(
            Enumerable.Range(0, 60).Select(d => WeatherRules.KindOf(1, d, false)).ToArray(),
            Enumerable.Range(0, 60).Select(d => WeatherRules.KindOf(2, d, false)).ToArray());
    }

    [Fact]
    public void WarmDaysRainSometimesAndStormRarelyWinterDaysOnlySnow()
    {
        int[] warm = new int[4], cold = new int[4];
        for (long day = 0; day < 4000; day++)
        {
            warm[(int)WeatherRules.KindOf(7, day, winter: false)]++;
            cold[(int)WeatherRules.KindOf(7, day, winter: true)]++;
        }

        Assert.InRange(warm[(int)WeatherKind.Rain], 4000 * (WeatherRules.RainPercent - 4) / 100, 4000 * (WeatherRules.RainPercent + 4) / 100);
        Assert.InRange(warm[(int)WeatherKind.Storm], 4000 * (WeatherRules.StormPercent - 3) / 100, 4000 * (WeatherRules.StormPercent + 3) / 100);
        Assert.Equal(0, warm[(int)WeatherKind.Blizzard]);
        Assert.True(warm[(int)WeatherKind.Clear] > 4000 / 2);
        Assert.Equal(0, cold[(int)WeatherKind.Rain] + cold[(int)WeatherKind.Storm]);
        Assert.InRange(cold[(int)WeatherKind.Blizzard], 4000 * (WeatherRules.BlizzardPercent - 4) / 100, 4000 * (WeatherRules.BlizzardPercent + 4) / 100);
    }

    [Fact]
    public void ASpellStaysInsideItsDayAndRisesAndFallsGently()
    {
        int checkedDays = 0;
        for (long day = 0; day < 400 && checkedDays < 30; day++)
        {
            WeatherKind kind = WeatherRules.KindOf(3, day, false);
            (int start, int length) = WeatherRules.SpellOf(3, day);
            Assert.InRange(start, WeatherRules.StartMin, WeatherRules.StartMax);
            Assert.InRange(length, 1, WeatherRules.LengthMax);
            Assert.True(start + length <= WeatherRules.HoursPerDay);
            if (kind == WeatherKind.Clear)
            {
                Assert.Equal(WeatherNow.Clear, WeatherRules.At(3, day, start + 1.5f, false));
                continue;
            }

            checkedDays++;
            Assert.Equal(WeatherNow.Clear, WeatherRules.At(3, day, start - 0.1f, false));
            Assert.Equal(WeatherNow.Clear, WeatherRules.At(3, day, start + length + 0.1f, false));
            Assert.Equal(kind, WeatherRules.At(3, day, start + (length / 2f), false).Kind);
            Assert.Equal(1f, WeatherRules.At(3, day, start + (length / 2f), false).Strength);

            // No jumps: a tenth of an hour moves the strength by at most a tenth over the ramp.
            float before = 0f;
            for (float hour = start; hour <= start + length; hour += 0.1f)
            {
                float now = WeatherRules.At(3, day, hour, false).Strength;
                Assert.InRange(Math.Abs(now - before), 0f, (0.1f / WeatherRules.RampHours) + 0.001f);
                before = now;
            }
        }

        Assert.True(checkedDays >= 10);
    }
}
