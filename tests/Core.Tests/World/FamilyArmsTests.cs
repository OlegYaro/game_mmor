using Game.World;

namespace Core.Tests.World;

/// <summary>
/// The arms of the player's family (step 4 wave 4.8, VIS-15) and the colours of the garrison, the regiments and the militia (VIS-20):
/// stable by seed, every combination builds, the second colour reads on the field, the file next to the save keeps a chosen coat, and the
/// colours of a regiment, the garrison and the militia differ.
/// </summary>
public sealed class FamilyArmsTests
{
    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheArmsOfASeedAreStableValidAndTheSecondColourReadsOnTheField()
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            FamilyArms arms = FamilyCrest.Of(seed);
            Assert.Equal(arms, FamilyCrest.Of(seed));
            Assert.Equal(arms, FamilyCrest.Variant(seed, 0));
            Assert.True(FamilyCrest.IsValid(arms));
            for (int variant = 0; variant < 8; variant++)
            {
                FamilyArms v = FamilyCrest.Variant(seed, variant);
                Assert.True(FamilyCrest.IsValid(v));
                Assert.True(MathF.Abs(FamilyCrest.Luma(FamilyCrest.SecondOf(v)) - FamilyCrest.Luma(FamilyCrest.PrimaryOf(v))) >= FamilyCrest.MinContrast - 0.0001f);
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void EveryFieldDivisionFigureAndSecondColourOccursOverTheSeeds()
    {
        HashSet<int> fields = [];
        HashSet<FamilyDivision> divisions = [];
        HashSet<FamilyFigure> figures = [];
        HashSet<int> seconds = [];
        for (ulong seed = 1; seed <= 400; seed++)
        {
            FamilyArms arms = FamilyCrest.Of(seed);
            fields.Add(arms.Field);
            divisions.Add(arms.Division);
            figures.Add(arms.Figure);
            seconds.Add(arms.Second);
        }

        Assert.Equal(FamilyCrest.FieldCount, fields.Count);
        Assert.Equal(FamilyCrest.DivisionCount, divisions.Count);
        Assert.Equal(FamilyCrest.FigureCount, figures.Count);
        Assert.Equal(SquadColors.CountOf(SquadColors.PlayerSide), seconds.Count);
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheVariantsOfASeedDifferSoThePanelHasSomethingToCycleThrough()
    {
        for (ulong seed = 1; seed <= 50; seed++)
        {
            Assert.True(Enumerable.Range(0, 6).Select(i => FamilyCrest.Variant(seed, i)).Distinct().Count() >= 4);
        }
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheGarrisonTheRegimentsAndTheMilitiaWearDifferentColours()
    {
        FamilyArms arms = FamilyCrest.Of(7);
        Assert.Equal(FamilyCrest.PrimaryColour, FamilyCrest.WornIndex(arms, 0, militia: false, soldier: true));
        Assert.Equal(FamilyCrest.LinenColour, FamilyCrest.WornIndex(arms, 3, militia: true, soldier: false));
        Assert.Equal(FamilyCrest.PrimaryOf(arms), FamilyCrest.ColourOf(arms, SquadColors.PlayerSide, FamilyCrest.PrimaryColour));
        Assert.Equal(FamilyCrest.Linen, FamilyCrest.ColourOf(arms, SquadColors.PlayerSide, FamilyCrest.LinenColour));
        Assert.Equal(arms.Second, FamilyCrest.WornIndex(arms, 1, militia: false, soldier: true));
        var regiments = Enumerable.Range(1, 8).Select(n => FamilyCrest.WornIndex(arms, n, false, true)).ToList();
        Assert.Equal(8, regiments.Distinct().Count()); // eight regiments, eight colours
        Assert.NotEqual(FamilyCrest.Linen, FamilyCrest.PrimaryOf(arms));
        Assert.Equal(0, FamilyCrest.WornIndex(arms, 0, militia: false, soldier: false));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void WithoutArmsTheOldPaletteStaysAndOtherSidesKeepTheirs()
    {
        Assert.Equal(SquadColors.IndexOf(SquadColors.PlayerSide, 2), FamilyCrest.WornIndex(null, 2, false, true));
        Assert.Equal(SquadColors.Of(SquadColors.PlayerSide, 0), FamilyCrest.ColourOf(null, SquadColors.PlayerSide, FamilyCrest.PrimaryColour));
        Assert.Equal(SquadColors.Of(SquadColors.OtherSide, 2), FamilyCrest.ColourOf(FamilyCrest.Of(1), SquadColors.OtherSide, 2));
        Assert.InRange(FamilyCrest.OrcSkinLift, 1.1f, 1.2f);
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheCompanionFileKeepsAChosenCoatAndASeedsOwnNeedsNoFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "arms_" + Guid.NewGuid().ToString("N"));
        try
        {
            FamilyArms chosen = FamilyCrest.Variant(99, 3);
            FamilyArmsStore.Pending = chosen;
            Assert.Equal(chosen, FamilyArmsStore.Open(dir, 99, 512, isNew: true));
            Assert.Equal(chosen, FamilyArmsStore.Current);
            Assert.Null(FamilyArmsStore.Pending);
            Assert.True(File.Exists(Path.Combine(dir, FamilyCrest.FileName(99, 512))));

            // A load of the same game reads the file; a game of another seed bears its own.
            Assert.Equal(chosen, FamilyArmsStore.Open(dir, 99, 512, isNew: false));
            Assert.Equal(FamilyCrest.Of(100), FamilyArmsStore.Open(dir, 100, 512, isNew: false));

            // A new game of the same seed with no choice is the seed's arms and the stale file is gone.
            Assert.Equal(FamilyCrest.Of(99), FamilyArmsStore.Open(dir, 99, 512, isNew: true));
            Assert.False(File.Exists(Path.Combine(dir, FamilyCrest.FileName(99, 512))));
        }
        finally
        {
            FamilyArmsStore.Close();
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void ABrokenOrOutOfRangeFileIsIgnored()
    {
        Assert.False(FamilyCrest.TryParse("nonsense", out _));
        Assert.False(FamilyCrest.TryParse("{\"field\":9,\"division\":0,\"figure\":0,\"second\":0}", out _));
        Assert.False(FamilyCrest.TryParse("{\"field\":1}", out _));
        FamilyArms arms = FamilyCrest.Variant(5, 2);
        Assert.True(FamilyCrest.TryParse(FamilyCrest.ToJson(arms), out FamilyArms back));
        Assert.Equal(arms, back);
    }
}
