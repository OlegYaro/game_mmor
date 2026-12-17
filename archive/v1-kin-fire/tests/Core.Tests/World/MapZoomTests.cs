using System.Text.Json.Nodes;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Travel;
using Core.Tests.War;
using Core.Travel;
using Game.World;

namespace Core.Tests.World;

/// <summary>
/// The map as the camera's farthest step and the armies on it (step 4, wave 4.9, A3-17, UX-28, P-337): the rules of the zoom (out from the
/// widest step opens the window «Мир», in past its closest zoom closes it, the fade), the data of the speed a travel takes, and which armies
/// the map draws (the player's always, a column of the enemy only on a tile the player sees). Windows stay three: the map is no new window.
/// </summary>
public sealed class MapZoomTests
{
    private static string DataPath => Path.Combine(TestPaths.Data, CameraFile.Folder, CameraFile.FileName);

    [Theory]
    [InlineData(0, -1, false, MapZoomAction.OpenMap)]
    [InlineData(0, 1, false, MapZoomAction.None)]
    [InlineData(1, -1, false, MapZoomAction.None)]
    [InlineData(4, -1, false, MapZoomAction.None)]
    [InlineData(0, -1, true, MapZoomAction.None)]
    public void ZoomingOutFromTheWidestStepOpensTheMapAndNothingElseDoes(int index, int direction, bool open, MapZoomAction expected) =>
        Assert.Equal(expected, MapZoomRules.OnCameraStep(index, direction, open));

    [Theory]
    [InlineData(12f, 1, true, MapZoomAction.CloseMap)]
    [InlineData(11.9995f, 1, true, MapZoomAction.CloseMap)]
    [InlineData(11.99f, 1, true, MapZoomAction.None)]
    [InlineData(5f, 1, true, MapZoomAction.None)]
    [InlineData(12f, -1, true, MapZoomAction.None)]
    [InlineData(1f, -1, true, MapZoomAction.None)]
    [InlineData(12f, 1, false, MapZoomAction.None)]
    public void ZoomingInPastTheClosestMapZoomClosesTheMapAndZoomingOutNeverLeavesIt(float zoom, int direction, bool open, MapZoomAction expected) =>
        Assert.Equal(expected, MapZoomRules.OnMapZoom(zoom, 12f, direction, open)); // 12: MapViewState.MaxZoom

    [Fact]
    public void TheFadeRisesFromNothingToWholeAndZeroSecondsIsNoFade()
    {
        Assert.Equal(0f, MapZoomRules.FadeAlpha(0f, 0.4f));
        Assert.Equal(0.5f, MapZoomRules.FadeAlpha(0.2f, 0.4f), 3);
        Assert.Equal(1f, MapZoomRules.FadeAlpha(5f, 0.4f));
        Assert.Equal(1f, MapZoomRules.FadeAlpha(0f, 0f));
    }

    [Fact]
    public void TheDataGiveTheFadeAndTheSpeedOfATravelAndTheParserRefusesAForeignSpeed()
    {
        CameraFile data = CameraFile.Parse(File.ReadAllText(DataPath));
        Assert.InRange(data.MapFadeSeconds, 0.1f, 1f);
        Assert.Equal(8, data.TravelSpeed);
        Assert.Contains((GameSpeed)data.TravelSpeed, new[] { GameSpeed.X1, GameSpeed.X2, GameSpeed.X4, GameSpeed.X8 });
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        root["travelSpeed"] = 3;
        Assert.Throws<InvalidDataException>(() => CameraFile.Parse(root.ToJsonString()));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void TheHeroOnATravelIsSeenAndAColumnOnAnUnseenTileIsNot()
    {
        (Simulation sim, EntityId farmer, _) = TravelTestWorld.NewTown();
        TravelTestWorld.Start(sim, TravelTestWorld.Target(sim), farmer);
        List<MapArmy> seen = MapArmyRules.Seen(sim);
        Assert.Equal(MapArmyKind.Hero, Assert.Single(seen).Kind);
    }

    [Fact]
    [Trait("Req", "FR-RAID-01")]
    public void AColumnOfTheEnemyIsDrawnOnlyOnATileThePlayerSeesNow()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 0);
        RaidTestWorld.EndGrace(sim);
        RaidTestWorld.ForceRaid(sim);
        RaidTestWorld.StepUntil(sim, PartyState.Marching);
        sim.Step(5);
        MapArmy column = Assert.Single(MapArmies.Of(sim), a => a.Kind == MapArmyKind.Enemy);
        int size = sim.World!.Size;
        bool seesNow = sim.World.Fog.GetState(column.Tile % size, column.Tile / size) == Core.Fog.FogState.Visible;
        Assert.Equal(seesNow, MapArmyRules.Seen(sim).Exists(a => a.Kind == MapArmyKind.Enemy));
        Assert.False(seesNow, "a column far out in the fog must stay hidden");
    }
}
