using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Siege.Engines;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.SiegeEngines;

/// <summary>
/// Step 4, wave 4.16 (VIS-23): the pure reads behind the aim view of a siege engine: its reach, its spread, the share of its shots that land
/// on a target and where its shot goes. None of them writes to the world (the world hash stays the same).
/// </summary>
public sealed class EngineAimTests
{
    private static UnitDef Unit(string id) => Sim.SimTestData.Real.Units.Single(u => u.Id == id);

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ReachAndSpreadComeFromTheNumbersTheUnitsAlreadyHave()
    {
        EngineReach catapult = EngineRules.Reach(Unit("siege_catapult"));
        Assert.Equal(new EngineReach(Unit("siege_catapult").MinRange, Unit("siege_catapult").Range), catapult);
        Assert.True(catapult.Min > 0 && catapult.Max > catapult.Min);
        Assert.Equal(0, EngineRules.Reach(Unit("siege_ballista")).Min);
        Assert.Equal(Unit("siege_ballista").Range, EngineRules.Reach(Unit("siege_ballista")).Max);

        Assert.Equal(1, EngineRules.Spread(Unit("siege_catapult")));
        Assert.Equal(0, EngineRules.Spread(Unit("siege_ballista")));

        Assert.Equal(EngineReachState.TooClose, catapult.StateAt(catapult.Min - 1));
        Assert.Equal(EngineReachState.InReach, catapult.StateAt(catapult.Min));
        Assert.Equal(EngineReachState.InReach, catapult.StateAt(catapult.Max));
        Assert.Equal(EngineReachState.TooFar, catapult.StateAt(catapult.Max + 1));
        Assert.Equal(EngineReachState.InReach, EngineRules.Reach(Unit("siege_ballista")).StateAt(0));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheHitChanceIsZeroOutOfReachAndWhatTheBattlementsLeaveInIt()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 40, 14, level: false);
        WallLine(sim, x + 1, x + 4, y + 8);
        WallLine(sim, x + 5, x + 8, y + 8, level: 2);
        EntityId catapult = Spawn(sim, "siege_catapult", Orc, x + 6, y + 2);
        EntityId tooClose = Spawn(sim, "unit_guard", FactionIds.Player, x + 7, y + 3);
        EntityId inReach = Spawn(sim, "unit_guard", FactionIds.Player, x + 3, y + 12);
        EntityId farAway = Spawn(sim, "unit_guard", FactionIds.Player, x + 30, y + 2);
        EntityId onStone = Soldier(sim, "archer", x + 6, y + 8);
        EntityId onPalisade = Soldier(sim, "archer", x + 2, y + 8);
        ulong state = Hash(sim);

        Assert.Equal(0, EngineRules.HitChance(sim, catapult, tooClose));
        Assert.Equal(1000, EngineRules.HitChance(sim, catapult, inReach)); // open ground: nothing catches the stone
        Assert.Equal(0, EngineRules.HitChance(sim, catapult, farAway));
        Assert.Equal(1000 - world.SiegeHooks.CoverPermille(catapult, onStone), EngineRules.HitChance(sim, catapult, onStone));
        Assert.Equal(500, EngineRules.HitChance(sim, catapult, onStone)); // a stone wall II: 500
        Assert.Equal(700, EngineRules.HitChance(sim, catapult, onPalisade)); // a palisade: 300

        // A wall has no roll: the stone lands whenever it is in reach.
        EntityId wall = world.Tiles.GetOccupant(x + 6, y + 8);
        Assert.Equal(1000, EngineRules.HitChance(sim, catapult, wall));

        // A target that is gone, an engine that is not one, a dead engine: nothing.
        Assert.Equal(0, EngineRules.HitChance(sim, catapult, EntityId.None));
        Assert.Equal(0, EngineRules.HitChance(sim, tooClose, inReach));
        CombatRules.DevKill(sim, catapult);
        Assert.Equal(0, EngineRules.HitChance(sim, catapult, inReach));
        Assert.NotEqual(state, Hash(sim)); // only the kill above changed the world
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ReadingTheAimWritesNothingToTheWorld()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        (int x, int y) = FlatArea(sim, 20, 14, level: false);
        WallLine(sim, x + 1, x + 8, y + 8, level: 2);
        EntityId catapult = Spawn(sim, "siege_catapult", Orc, x + 6, y + 2);
        EntityId guard = Spawn(sim, "unit_guard", FactionIds.Player, x + 6, y + 11);
        ulong before = Hash(sim);

        _ = EngineRules.Reach(Unit("siege_catapult"));
        _ = EngineRules.Spread(Unit("siege_catapult"));
        _ = EngineRules.HitChance(sim, catapult, guard);
        _ = EngineRules.AimOf(sim, catapult);

        Assert.Equal(before, Hash(sim));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheAimIsTheAttackOrderThenTheWallThenTheFighter()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 24, 16, level: false);
        WallLine(sim, x + 1, x + 8, y + 8, level: 2);
        EntityId catapult = Spawn(sim, "siege_catapult", Orc, x + 5, y + 2);
        EntityId guard = Spawn(sim, "unit_guard", FactionIds.Player, x + 15, y + 3);
        Assert.Null(EngineRules.AimOf(sim, EntityId.None));
        Assert.Null(EngineRules.AimOf(sim, guard)); // no engine

        // A wall in reach is what the stones go for.
        EngineAimPoint wall = EngineRules.AimOf(sim, catapult)!.Value;
        Assert.Equal(wall.Target, world.Tiles.GetOccupant(wall.Tile % world.Size, wall.Tile / world.Size)); // a wall segment, aimed at its own tile
        Assert.True(world.Durabilities.Has(wall.Target));
        Assert.Equal(6, wall.Distance);
        Assert.Equal(1000, EngineRules.HitChance(sim, catapult, wall.Target));

        // An attack order on a fighter goes first, as in TryBombard.
        Assert.True(CombatRules.SetOrder(sim, catapult, new CombatOrder(CombatOrderKind.Attack, Tile(sim, x + 15, y + 3), guard, CombatStance.Aggressive, sim.Tick)));
        world.Combatants.Get(catapult) = world.Combatants.Get(catapult) with { Target = guard };
        EngineAimPoint ordered = EngineRules.AimOf(sim, catapult)!.Value;
        Assert.Equal(guard, ordered.Target);
        Assert.Equal(Tile(sim, x + 15, y + 3), ordered.Tile);
        Assert.Equal(10, ordered.Distance);
    }

    private static ulong Hash(Simulation sim) => sim.ComputeHashes().Combined;
}
