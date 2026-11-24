using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Game.Battle;
using Game.World;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.SiegeEngines;

/// <summary>What the presentation of wave 4a reads of the siege engines and the walls: the engine's state and progress, the assembly of a group, the wear of a wall.</summary>
public sealed class EngineShowTests
{
    private static UnitDef Unit(string id) => Sim.SimTestData.Real.Units.Single(u => u.Id == id);

    // A fighter that holds its tile.
    private static EntityId Holder(Simulation sim, string unit, byte faction, int x, int y)
    {
        EntityId entity = Spawn(sim, unit, faction, x, y);
        Assert.True(CombatRules.SetOrder(sim, entity, new CombatOrder(CombatOrderKind.Hold, Tile(sim, x, y), EntityId.None, CombatStance.Hold, sim.Tick)));
        return entity;
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void APackedEngineIsPackedThenSettingUpThenReadyThenReloading()
    {
        UnitDef catapult = Unit("siege_catapult");
        Assert.Equal((EngineState.Packed, 0), EngineReadouts.StateOf(catapult, 0, -1, 100, setUp: false));

        // Setting up: half of the pack time left is half done.
        (EngineState state, int progress) = EngineReadouts.StateOf(catapult, 0, 100 + (catapult.PackTicks / 2), 100, setUp: false);
        Assert.Equal(EngineState.SettingUp, state);
        Assert.InRange(progress, 490, 510);

        Assert.Equal((EngineState.Ready, 1000), EngineReadouts.StateOf(catapult, 0, 50, 100, setUp: true));
        (EngineState reload, int share) = EngineReadouts.StateOf(catapult, catapult.CooldownTicks / 2, 50, 100, setUp: true);
        Assert.Equal(EngineState.Reloading, reload);
        Assert.InRange(share, 490, 510);

        // A ram needs no set-up: it is ready or between blows.
        UnitDef ram = Unit("orc_ram");
        Assert.Equal((EngineState.Ready, 1000), EngineReadouts.StateOf(ram, 0, -1, 100, setUp: true));
        Assert.Equal(EngineState.Reloading, EngineReadouts.StateOf(ram, 10, -1, 100, setUp: true).State);
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheAssemblyCountsOnlyTheEnginesThatMustBeSetUp()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        (int x, int y) = FlatArea(sim, 16, 6);
        EntityId catapult = Holder(sim, "siege_catapult", FactionIds.Player, x + 2, y + 2);
        EntityId mantlet = Holder(sim, "siege_mantlet", FactionIds.Player, x + 4, y + 2);
        EntityId guard = Holder(sim, "unit_guard", FactionIds.Player, x + 1, y + 1);

        IReadOnlyList<EngineReadout> engines = EngineReadouts.Among(sim, [catapult, mantlet, guard]);
        Assert.Equal(2, engines.Count);
        Assert.Equal(engines.Count, EngineReadouts.OfPlayer(sim).Count);
        EngineReadout cat = engines.Single(e => e.Entity == catapult);
        Assert.Equal(EngineState.Packed, cat.State);
        Assert.True(cat.Shoots);
        Assert.Equal(cat.Unit.CrewMin, cat.CrewMin);
        Assert.Equal(1, cat.Crew); // the guard stands beside it
        Assert.True(cat.ShortOfCrew);
        Assert.False(engines.Single(e => e.Entity == mantlet).Shoots);

        EngineAssembly assembly = EngineReadouts.AssemblyOf(engines);
        Assert.Equal(new EngineAssembly(1, 0, 0), assembly);
        Assert.Equal(new EngineAssembly(0, 0, 0), EngineReadouts.AssemblyOf([]));
        Assert.Null(EngineReadouts.Of(sim, guard));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ASetUpEngineCountsAsReadyInTheAssembly()
    {
        UnitDef catapult = Unit("siege_catapult");
        EngineReadout ready = new(default, catapult, 200, 200, EngineState.Ready, 1000, 3, 3, EntityId.None);
        EngineReadout half = ready with { State = EngineState.SettingUp, ProgressPermille = 500 };
        Assert.Equal(new EngineAssembly(2, 1, 750), EngineReadouts.AssemblyOf([ready, half]));
    }

    [Theory]
    [Trait("Req", "FR-WAR-12")]
    [InlineData(900, 900, WallWear.Whole)]
    [InlineData(600, 900, WallWear.Whole)]
    [InlineData(594, 900, WallWear.Cracked)]
    [InlineData(300, 900, WallWear.Cracked)]
    [InlineData(297, 900, WallWear.Broken)]
    [InlineData(1, 900, WallWear.Broken)]
    [InlineData(0, 900, WallWear.Breached)]
    public void AWallShowsCracksBelowTwoThirdsAndRubbleAtNoHealth(int hp, int max, WallWear expected) => Assert.Equal(expected, WallDamage.Of(hp, max));

    [Fact]
    [Trait("Req", "FR-FACTION-01")]
    public void NoCampSignsShowWhereNothingIsScouted()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        Assert.Empty(CampSigns.Of(sim));
    }
}
