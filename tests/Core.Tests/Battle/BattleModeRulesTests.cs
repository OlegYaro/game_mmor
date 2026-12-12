using Core.Battle;
using Core.Entities;
using Core.Factions;
using Core.Geometry;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.War;
using Game.Battle;
using Game.Gameplay;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.Battle;

/// <summary>
/// The rules of the battle mode the game shows (iteration 2, Б22 part 1, 03_combat_design §17.2, §17.5): the city's defence opens the mode
/// from its deployment (the threat stays the city's), the mode goes on to its result card once the theatre is in its result or gone,
/// the camera's bounds are the theatre plus the margin and never below the least size, a point is held over them, the clock counts down
/// to the raid and then up from the fight, the battle's speeds stop at ×2.
/// </summary>
public sealed class BattleModeRulesTests
{
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI")]
    public void TheDefenceOpensTheModeFromItsDeploymentAndEndsItAtItsResult()
    {
        // Step 4, wave 4.3: the data without small raids, so a raid of a few is a full battle (the small one has its own test below).
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 4, guards: 2, content: Sim.SimTestData.NoSmallRaid);
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 60);
        GameWorld world = sim.World!;
        Assert.Null(BattleModeRules.Shown(world));

        StepTo(sim, party.WarnTick);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.TheatreOfParty(world, party.Id));
        Assert.Equal(BattlePhase.Threat, theatre.Phase);
        Assert.Equal(BattleScale.Full, theatre.Scale);
        Assert.False(BattleModeRules.IsSmall(theatre));
        Assert.Null(BattleModeRules.Expandable(world, BattleSetup.None));
        Assert.False(BattleModeRules.Opens(theatre));
        Assert.Null(BattleModeRules.Shown(world));
        Assert.False(BattleModeRules.Ended(world, theatre));
        Assert.Equal((party.ArriveTick - sim.Tick) * 60 / (sim.Calendar.TicksPerDay / Calendar.HoursPerDay),
            BattleModeRules.ClockMinutes(theatre, sim.Tick, party.ArriveTick, sim.Calendar.TicksPerDay));

        // «К обороне»: the deployment opens the mode at once.
        sim.Enqueue(new PrepareBattleCommand());
        Step(sim);
        Assert.Equal(BattlePhase.Deploy, theatre.Phase);
        Assert.Same(theatre, BattleModeRules.Shown(world));

        // The fight: the clock counts from its first tick.
        StepUntil(sim, () => theatre.Phase == BattlePhase.Fight);
        Assert.Same(theatre, BattleModeRules.Shown(world));
        Step(sim, 10);
        Assert.Equal(0, BattleModeRules.ClockMinutes(theatre, theatre.FightTick, 0, sim.Calendar.TicksPerDay));
        Assert.Equal(60, BattleModeRules.ClockMinutes(theatre, theatre.FightTick + (sim.Calendar.TicksPerDay / Calendar.HoursPerDay), 0, sim.Calendar.TicksPerDay));
        Assert.Equal(BattleModeRules.AttackersLeft(theatre.Party), theatre.Party.InitialCount - theatre.Party.Fallen - theatre.Party.Survivors);

        // Every raider killed: the theatre reaches its result (one tick), then leaves; either way the mode goes on to the card.
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        StepUntil(sim, () => BattleModeRules.Ended(world, theatre), 2_000);
        Assert.Null(BattleModeRules.Shown(world));
        Assert.Equal(Core.Battle.BattleOutcome.Held, BattleRules.ResultOf(sim, theatre)?.Outcome);
        Step(sim, 2);
        Assert.True(BattleModeRules.Ended(world, theatre));
        Assert.Equal(0, BattleModeRules.AttackersLeft(theatre.Party));
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheCameraKeepsToTheTheatrePlusItsMarginAndNeverBelowTheLeastSize()
    {
        const int MapSize = 256;
        BattleSetup wide = Setup(center: (100 * MapSize) + 120, halfWidth: 30, halfHeight: 25);
        TileBounds bounds = BattleModeRules.CameraBounds(wide, MapSize, margin: 12, minSize: 40);
        Assert.Equal(new TileBounds(120 - 42, 100 - 37, 120 + 42, 100 + 37), bounds);
        Assert.Equal((120, 100), bounds.Center);

        // A small theatre: at least 40×40 around its centre.
        TileBounds small = BattleModeRules.CameraBounds(Setup(center: (100 * MapSize) + 120, halfWidth: 3, halfHeight: 2), MapSize, margin: 12, minSize: 40);
        Assert.True(small.Width >= 40 && small.Height >= 40, $"{small}");
        Assert.Equal((120, 100), small.Center);

        // By the map's edge: cut to the map.
        TileBounds edge = BattleModeRules.CameraBounds(Setup(center: (2 * MapSize) + 3, halfWidth: 10, halfHeight: 10), MapSize, margin: 12, minSize: 40);
        Assert.Equal((0, 0), (edge.MinX, edge.MinY));
        Assert.True(edge.MaxX < MapSize && edge.MaxY < MapSize);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void APointIsHeldOverTheBoundsAndAPointInsideStaysWhereItIs()
    {
        var bounds = new TileBounds(10, 20, 30, 40);
        (int ix, int iy) = IsoProjection.TileCenter(15, 25);
        Assert.Equal(((float)ix, (float)iy), BattleModeRules.Clamp(ix, iy, bounds));

        // Far to the east and north: held at the corner of the bounds (tile coordinates 31, 20 — the outer edges of tile 30 and row 20).
        (int fx, int fy) = IsoProjection.TileCenter(200, 5);
        (float x, float y) = BattleModeRules.Clamp(fx, fy, bounds);
        (int cx, int cy) = IsoProjection.TileCenter(31, 20);
        Assert.Equal(cx, x, 3);
        Assert.Equal(cy - IsoProjection.HalfHeight, y, 3);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void ThePhasesAndTheSidesHaveTheirTextKeys()
    {
        Assert.Equal("ui.battle.phase.deploy", BattleModeRules.PhaseKey(BattlePhase.Deploy));
        Assert.Equal("ui.battle.phase.result", BattleModeRules.PhaseKey(BattlePhase.Result));
        Assert.Equal("direction.south_west", BattleModeRules.DirectionKey(CompassDirection.SouthWest));
        Assert.Equal("direction.north_west", BattleModeRules.DirectionKey(CompassDirection.NorthWest));
        string locale = File.ReadAllText(Path.Combine(TestPaths.Root, "locale", "strings.csv"));
        foreach (BattlePhase phase in Enum.GetValues<BattlePhase>())
        {
            Assert.Contains("\n" + BattleModeRules.PhaseKey(phase) + ",", locale, StringComparison.Ordinal);
        }

        foreach (CompassDirection direction in Enum.GetValues<CompassDirection>())
        {
            Assert.Contains("\n" + BattleModeRules.DirectionKey(direction) + ",", locale, StringComparison.Ordinal);
        }

        foreach (string outcome in BattleNames.Outcomes)
        {
            Assert.Contains("\nui.battle.outcome." + outcome + ",", locale, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheBattleSpeedsStopAtTwoAndEnteringAtFourDropsToTwo()
    {
        Assert.Equal([GameSpeed.X1, GameSpeed.X2], InputRules.BattleSpeeds);
        Assert.Equal(GameSpeed.X2, InputRules.StepSpeed(GameSpeed.X2, +1, InputRules.BattleSpeeds));
        Assert.Equal(GameSpeed.X1, InputRules.StepSpeed(GameSpeed.X2, -1, InputRules.BattleSpeeds));
        Assert.Equal(GameSpeed.X2, InputRules.Cap(GameSpeed.X4, InputRules.BattleSpeeds));
        Assert.Equal(GameSpeed.X1, InputRules.Cap(GameSpeed.X1, InputRules.BattleSpeeds));

        // The city's steps are as before.
        Assert.Equal(GameSpeed.X4, InputRules.StepSpeed(GameSpeed.X2, +1));
        Assert.Equal(GameSpeed.X4, InputRules.StepSpeed(GameSpeed.X20, -1));
        Assert.Equal(GameSpeed.X20, InputRules.StepSpeed(GameSpeed.X20, +1));
    }

    private static BattleSetup Setup(int center, int halfWidth, int halfHeight) =>
        new(1, BattleKind.Defense, 0, center, halfWidth, halfHeight, center, 1, 0, BattleSetup.None, 1, [], [], [], [], 0, 1, 1, -1, -1);
}
