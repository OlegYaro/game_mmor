using Core.Jobs;
using Core.Tests.Content;
using Game.Ui;
using Game.World;

namespace Core.Tests.Battle;

// UX-07: a building that stands still for a reason the town can mend shows a sign over it on the map.
public sealed class BuildingBadgesTests
{
    private static readonly IconsFile _icons =
        IconsFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, IconsFile.Folder, IconsFile.FileName)));

    private static string? Icon(BuildingStatus status) => BuildingBadges.IconOf(status, IconAtlasLayout.Has, s => IconsFile.Lookup(_icons.States, s));

    [Fact]
    public void NoWorkerNoInputAndAFullStorageEachGetTheirOwnSign()
    {
        string? noWorker = Icon(new BuildingStatus(BuildingStatusKind.NoWorkers));
        string? noInput = Icon(new BuildingStatus(BuildingStatusKind.WaitsForInput));
        string? full = Icon(new BuildingStatus(BuildingStatusKind.StorageFull));
        string? vein = Icon(new BuildingStatus(BuildingStatusKind.VeinEmpty));

        Assert.All(new[] { noWorker, noInput, full, vein }, icon => Assert.True(icon is not null && IconAtlasLayout.Has(icon), icon));
        Assert.Equal(4, new[] { noWorker, noInput, full, vein }.Distinct().Count());
    }

    [Fact]
    public void TheMissingInputShowsItsOwnPicture()
    {
        Assert.Equal("item_stone", Icon(new BuildingStatus(BuildingStatusKind.WaitsForInput, "stone")));
        Assert.Equal(Icon(new BuildingStatus(BuildingStatusKind.WaitsForInput)), Icon(new BuildingStatus(BuildingStatusKind.WaitsForInput, "no_such_item")));
    }

    [Fact]
    public void AWorkingSiteOrRestingBuildingShowsNothing()
    {
        Assert.Null(Icon(default));
        Assert.Null(Icon(new BuildingStatus(BuildingStatusKind.Building, Count: 2)));
        Assert.Null(Icon(new BuildingStatus(BuildingStatusKind.LimitReached, "wood", Limit: 0)));
        Assert.Null(Icon(new BuildingStatus(BuildingStatusKind.YardWaiting, Count: 3)));
    }
}
