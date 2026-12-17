using Game.World;

namespace Core.Tests.World;

// Q18 (VIS-20): the colours of the squads and the fall of their banners.
public sealed class SquadColorsTests
{
    [Fact]
    public void EachSideKeepsItsOwnFamilyAndTheSquadsOfASideDiffer()
    {
        // The player's squads 1 to 8 wear eight different colours, the ninth wraps to the first.
        var player = new HashSet<(float, float, float)>();
        for (int number = 1; number <= SquadColors.CountOf(SquadColors.PlayerSide); number++)
        {
            player.Add(SquadColors.Of(SquadColors.PlayerSide, SquadColors.IndexOf(SquadColors.PlayerSide, number)));
        }

        Assert.Equal(8, player.Count);
        Assert.Equal(SquadColors.IndexOf(SquadColors.PlayerSide, 1), SquadColors.IndexOf(SquadColors.PlayerSide, 9));

        // No colour of the player's family is red or green (the colours of the other sides), so the sides never mix.
        foreach ((float r, float g, float b) in player)
        {
            Assert.False(r > 0.6f && g < 0.4f && b < 0.4f, $"({r}, {g}, {b}) reads as the orcs' red");
            Assert.False(g > 0.6f && r < 0.5f && b < 0.4f, $"({r}, {g}, {b}) reads as a human town's green");
        }

        // The orcs' colours are warm (red over blue), a human town's green (green over red and blue).
        for (int i = 0; i < SquadColors.CountOf(SquadColors.OtherSide); i++)
        {
            (float r, _, float b) = SquadColors.Of(SquadColors.OtherSide, i);
            Assert.True(r > b, $"orc colour {i} is not warm");
        }

        for (int i = 0; i < SquadColors.CountOf(SquadColors.HumanSide); i++)
        {
            (float r, float g, float b) = SquadColors.Of(SquadColors.HumanSide, i);
            Assert.True(g > r && g > b, $"town colour {i} is not green");
        }
    }

    [Fact]
    public void FightersOfNoSquadAndUnknownSidesFallBackSafely()
    {
        Assert.Equal(0, SquadColors.IndexOf(SquadColors.OtherSide, 0));
        Assert.Equal(0, SquadColors.IndexOf(SquadColors.HumanSide, -3));
        Assert.Equal(SquadColors.Of(SquadColors.OtherSide, 1), SquadColors.Of(7, 1));
        Assert.Equal(SquadColors.Of(SquadColors.HumanSide, 0), SquadColors.Of(SquadColors.HumanSide, SquadColors.CountOf(SquadColors.HumanSide)));
        Assert.Equal(SquadColors.Of(SquadColors.HumanSide, 2), SquadColors.Of(SquadColors.HumanSide, -1));
    }

    [Fact]
    public void TheShadeKeepsTheDollsLightAndDarkInOrder()
    {
        float outline = SquadColors.ShadeOf(0.13f);
        float body = SquadColors.ShadeOf(0.29f);
        float lit = SquadColors.ShadeOf(0.36f);
        Assert.True(outline < body && body < lit);
        Assert.Equal(0.3f, SquadColors.ShadeOf(0f));
        Assert.Equal(1.3f, SquadColors.ShadeOf(1f));
    }

    [Fact]
    public void ABannerFallsWhileItsSquadFleesAndRisesWhenItRallies()
    {
        float tilt = 0f;
        for (int frame = 0; frame < 30; frame++)
        {
            tilt = SquadColors.Tilt(tilt, fleeing: true, 1.0 / 60);
        }

        Assert.InRange(tilt, 0.8f, 0.9f);
        tilt = SquadColors.Tilt(tilt, fleeing: true, 1.0);
        Assert.Equal(1f, tilt);
        Assert.Equal(SquadColors.FallenDegrees, SquadColors.AngleOf(tilt));
        Assert.True(SquadColors.AngleOf(0.5f) < SquadColors.FallenDegrees / 2, "the fall is not eased");

        tilt = SquadColors.Tilt(tilt, fleeing: false, SquadColors.FallSeconds);
        Assert.Equal(0f, tilt);
        Assert.Equal(0f, SquadColors.AngleOf(tilt));
    }

    [Fact]
    public void TheBannerIsTwiceThePlaque()
    {
        // The plaque of a squad is 28×6 (CombatLayer.PlaqueWidth × PlaqueHeight).
        Assert.True(SquadColors.BannerWidth * SquadColors.BannerHeight >= 2 * 28 * 6 * 0.9f);
        Assert.True(SquadColors.PoleHeight > SquadColors.BannerHeight * 2);
    }
}
