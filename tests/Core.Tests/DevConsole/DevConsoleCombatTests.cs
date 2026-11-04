using Core.Combat;
using Core.DevConsole;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Sim;
using Core.Tests.Sim;
using Core.Tests.War;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.DevConsoleTests;

/// <summary>The fight's console commands (NFR-07, slice C2): spawn a unit, kill, fighters.</summary>
public sealed class DevConsoleCombatTests
{
    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, sim.Content, Path.GetTempPath()));

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WAR-01")]
    public void SpawnPutsAFighterNextToTheHeroAndKillRemovesIt()
    {
        Simulation sim = CombatTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        ConsoleType console = Console(sim);
        Position hero = sim.Positions.Get(world.HeroEntity);

        ConsoleResult spawn = console.Execute("spawn orc_warrior");
        Assert.True(spawn.Success, spawn.Text);
        Assert.Equal($"orc_warrior of orc queued at {hero.TileX + 8},{hero.TileY} for tick {sim.Tick + 1} (see 'fighters')", spawn.Text);
        Assert.True(console.Execute("spawn orc_archer 3 4 human").Success);
        sim.Step();
        EntityId[] enemies = [.. world.Combatants.Entities.ToArray().Where(e => !world.Heroes.Has(e) && !world.Residents.Has(e))];
        Assert.Equal(2, enemies.Length);
        Assert.Equal((byte)2, world.Combatants.Get(enemies[0]).Faction);
        Assert.Equal((byte)1, world.Combatants.Get(enemies[1]).Faction);

        string[] fighters = [.. console.Execute("fighters").Lines];
        Assert.StartsWith("fighters: weapon tier 0", fighters[0], StringComparison.Ordinal);
        Assert.Contains(fighters, l => l.Contains("orc_warrior of orc", StringComparison.Ordinal) && l.Contains("hp 73/73", StringComparison.Ordinal)); // wave 2: the calibration 1:1
        Assert.Contains(fighters, l => l.Contains("hero (Idle)", StringComparison.Ordinal));

        Assert.True(console.Execute($"kill #{enemies[1].Index}v{enemies[1].Generation}").Success);
        sim.Step(2);
        Assert.False(sim.Entities.IsAlive(enemies[1]));
        Assert.True(console.Execute("kill enemies").Success);
        sim.Step(2);
        Assert.False(sim.Entities.IsAlive(enemies[0]));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EnemyKilled && e.Name == "orc_archer");

        // Kill on the hero's tile: the hero goes down.
        Position at = sim.Positions.Get(world.HeroEntity);
        Assert.True(console.Execute($"kill {at.TileX} {at.TileY}").Success);
        sim.Step();
        Assert.Equal(HeroActivity.Downed, world.Heroes.Get(world.HeroEntity).Activity);
    }

    [Theory]
    [Trait("Req", "NFR-07")]
    [InlineData("spawn wizard")]
    [InlineData("spawn unit_hero")]
    [InlineData("spawn orc_warrior 1")]
    [InlineData("spawn orc_warrior a b")]
    [InlineData("spawn orc_warrior 1 2 elves")]
    [InlineData("spawn orc_warrior 1 2 orc extra")]
    [InlineData("kill")]
    [InlineData("kill enemies")]
    [InlineData("kill 99")]
    [InlineData("kill a b")]
    [InlineData("kill 1 2 3")]
    [InlineData("fighters now")]
    public void BadFightCommandsAreRejected(string line)
    {
        Simulation sim = CombatTestWorld.NewSettlement();
        Assert.False(Console(sim).Execute(line).Success);
        Assert.Empty(sim.PendingCommands);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void TheFightCommandsNeedAWorld()
    {
        ConsoleType console = Console(new Simulation(1, SimTestData.Real));
        Assert.False(console.Execute("spawn orc_warrior").Success);
        Assert.False(console.Execute("kill enemies").Success);
        Assert.False(console.Execute("fighters").Success);
    }
}
