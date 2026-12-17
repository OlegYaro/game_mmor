using Core.Tests.Content;
using Game.World;

namespace Core.Tests.World;

// Step 3a, wave 3а.4 (VIS-10, VIS-11): the look of the player's town follows the era; which frame a house takes and what the shader does
// to the material marks are plain data and arithmetic (the rules are plain C# over ints and strings).
public sealed class BuildingLooksTests
{
    [Theory]
    [InlineData("camp", BuildingLook.Village)]
    [InlineData("village", BuildingLook.Village)]
    [InlineData("town", BuildingLook.Town)]
    [InlineData("fortress", BuildingLook.Fortress)]
    [InlineData("", BuildingLook.Village)]
    [InlineData("something_new", BuildingLook.Village)]
    public void AnEraGivesItsLookAndAnUnknownOneTheVillageLook(string era, BuildingLook look)
    {
        Assert.Equal(look, BuildingLooks.OfEra(era));
    }

    [Fact]
    public void EveryEraOfTheDataHasALookAndTheThreeLooksAreEras()
    {
        // The data's eras (data/eras/eras.json) in order: camp, village, town, fortress. Their looks never go back.
        string[] eras = ["camp", "village", "town", "fortress"];
        BuildingLook[] looks = eras.Select(BuildingLooks.OfEra).ToArray();
        Assert.Equal(looks.Order(), looks);
        Assert.Equal(3, looks.Distinct().Count());
    }

    [Fact]
    public void TheVillageHouseIsThePlainFrameAndTheOthersHaveASuffix()
    {
        Assert.Equal("house_l1_s3", BuildingLooks.HouseFrameId(1, BuildingLook.Village));
        Assert.Equal("house_l2_s3_town", BuildingLooks.HouseFrameId(2, BuildingLook.Town));
        Assert.Equal("house_l3_s3_fortress", BuildingLooks.HouseFrameId(3, BuildingLook.Fortress));
    }

    [Fact]
    public void TheFrameIdsAreTheOnesArtGenDraws()
    {
        foreach (BuildingLook look in Enum.GetValues<BuildingLook>().Where(l => l != BuildingLook.Village))
        {
            string era = look.ToString().ToLowerInvariant();
            Assert.Contains(era, ArtGen.BuildingArt.HouseEras);
            for (int level = 1; level <= 3; level++)
            {
                Assert.Equal(ArtGen.BuildingArt.EraFrameId("house", level, era), BuildingLooks.HouseFrameId(level, look));
            }
        }

        Assert.Equal(Enum.GetValues<BuildingLook>().Length - 1, ArtGen.BuildingArt.HouseEras.Count);
    }

    [Fact]
    public void TheVillageIsAsDrawnAndEachOtherLookChangesSomethingWithOneTintPerMark()
    {
        Assert.All(BuildingLooks.TintsOf(BuildingLook.Village), t => Assert.Equal((1000, 1000, 1000), t));
        foreach (BuildingLook look in Enum.GetValues<BuildingLook>())
        {
            Assert.Equal(BuildingLooks.MarkCount, BuildingLooks.TintsOf(look).Count);
            Assert.All(BuildingLooks.TintsOf(look), t => Assert.InRange(Math.Min(t.R, Math.Min(t.G, t.B)), 300, 2500));
        }

        Assert.NotEqual(BuildingLooks.TintsOf(BuildingLook.Town), BuildingLooks.TintsOf(BuildingLook.Village));
        Assert.NotEqual(BuildingLooks.TintsOf(BuildingLook.Fortress), BuildingLooks.TintsOf(BuildingLook.Town));
    }

    [Fact]
    public void EveryMarkHasAUniformOfItsOwnAndTheShaderDeclaresThemAll()
    {
        string shader = File.ReadAllText(Path.Combine(FindRoot(), "src", "Game", "World", "building.gdshader"));
        var names = new HashSet<string>();
        for (int mark = 0; mark < BuildingLooks.MarkCount; mark++)
        {
            string uniform = BuildingLooks.UniformOf(mark);
            Assert.True(names.Add(uniform));
            Assert.Contains($"uniform vec3 {uniform}", shader);
            Assert.Contains($"tag == {BuildingLooks.FirstMark + mark}", shader);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => BuildingLooks.UniformOf(BuildingLooks.MarkCount));
    }

    [Fact]
    public void TheMarksOfTheBuildingsStayClearOfTheDollsTags()
    {
        // 254..251 are the hair, the skin, the trousers and the tunic of a doll (creature.gdshader); the buildings' marks end below them.
        string creature = File.ReadAllText(Path.Combine(FindRoot(), "src", "Game", "World", "creature.gdshader"));
        for (int mark = 0; mark < BuildingLooks.MarkCount; mark++)
        {
            Assert.DoesNotContain($"tag == {BuildingLooks.FirstMark + mark}", creature);
        }

        Assert.True(BuildingLooks.FirstMark + BuildingLooks.MarkCount - 1 < 251);
    }

    [Fact]
    public void TheWaveGoesOutFromTheCentreAtAnEvenPace()
    {
        Assert.Equal(0.0, BuildingLooks.DelayOf(0, 40, BuildingLooks.WaveSeconds));
        Assert.Equal(BuildingLooks.WaveSeconds, BuildingLooks.DelayOf(40, 40, BuildingLooks.WaveSeconds));
        Assert.Equal(BuildingLooks.WaveSeconds / 2, BuildingLooks.DelayOf(20, 40, BuildingLooks.WaveSeconds), 6);
        Assert.Equal(BuildingLooks.WaveSeconds, BuildingLooks.DelayOf(400, 40, BuildingLooks.WaveSeconds));
        Assert.Equal(0.0, BuildingLooks.DelayOf(-5, 40, BuildingLooks.WaveSeconds));

        double previous = -1;
        for (int d = 0; d <= 40; d++)
        {
            double delay = BuildingLooks.DelayOf(d, 40, BuildingLooks.WaveSeconds);
            Assert.True(delay >= previous);
            previous = delay;
        }
    }

    [Fact]
    public void WithoutAWaveOrWithoutADistanceEverythingChangesAtOnce()
    {
        Assert.Equal(0.0, BuildingLooks.DelayOf(20, 40, 0));
        Assert.Equal(0.0, BuildingLooks.DelayOf(20, 0, BuildingLooks.WaveSeconds));
        Assert.Equal(0.0, BuildingLooks.DelayOf(0, 0, BuildingLooks.WaveSeconds));
    }

    private static string FindRoot() => TestPaths.Root;
}
