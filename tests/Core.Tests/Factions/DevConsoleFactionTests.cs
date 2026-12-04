using Core.DevConsole;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Factions.FactionTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Factions;

/// <summary>The faction console commands (M4 C1, NFR-07): factions, relation, settlements.</summary>
public sealed class DevConsoleFactionTests
{
    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, SimTestData.Real, Path.GetTempPath()));

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-FAC-02")]
    public void FactionsShowTheRelationsWithTheirReasons()
    {
        Simulation sim = NewRealGame();
        ConsoleType console = Console(sim);

        ConsoleResult list = console.Execute("factions");
        Assert.True(list.Success, list.Text);
        Assert.Equal(
            [
                "factions: grace until tick 90000 (day 10), hostile at -50 or below",
                "  human (good): relation 20 (base 20), friendly; anger 0; settlements 1",
                "  orc (evil): relation -80 (base -80), hostile; anger 0; settlements 1",
            ],
            list.Lines);

        ConsoleResult queued = console.Execute("relation orc 30");
        Assert.True(queued.Success, queued.Text);
        Assert.Equal("relation orc +30 queued for tick 1 (see 'factions')", queued.Text);
        Assert.Equal(new DevRelationCommand("orc", 30), Assert.Single(sim.PendingCommands).Command);
        sim.Step();
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Orc, Id("subjugate_camp"), 4));
        Assert.True(RelationRules.Add(sim, Human, Orc, Id("debug"), 0, 12));
        sim.Step(100);

        Assert.Equal(
            [
                "factions: grace until tick 90000 (day 10), hostile at -50 or below",
                "  human (good): relation 5 (base 20), neutral; anger 0; settlements 1",
                "    -15 friend_of_evil (now -15, kept, about 2, since tick 1, age 100)",
                "  orc (evil): relation -69 (base -80), hostile; anger 0; settlements 1",
                "    +30 debug (now +30, kept, since tick 1, age 100)",
                "    -20 subjugate_camp (now -19, fading over 540000 ticks, about 4, since tick 1, age 100)",
                "  human-orc: relation 12",
                "    +12 debug (now +12, kept, since tick 1, age 100)",
            ],
            console.Execute("factions").Lines);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void RelationChecksItsArguments()
    {
        ConsoleType console = Console(NewRealGame());

        Assert.False(console.Execute("relation").Success);
        Assert.False(console.Execute("relation orc").Success);
        Assert.Contains("Unknown faction 'elf' (one of: human, orc)", console.Execute("relation elf 5").Text, StringComparison.Ordinal);
        Assert.Contains("Unknown faction 'player'", console.Execute("relation player 5").Text, StringComparison.Ordinal);
        Assert.Contains("whole number from -200 to 200", console.Execute("relation orc x").Text, StringComparison.Ordinal);
        Assert.False(console.Execute("relation orc 0").Success);
        Assert.False(console.Execute("relation orc 201").Success);
        Assert.True(console.Execute("relation human -200").Success);
        Assert.False(console.Execute("factions now").Success);
        Assert.False(console.Execute("settlements all").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-FAC-09")]
    public void SettlementsShowLevelGarrisonTreasuryAndPlace()
    {
        Simulation sim = NewRealGame();
        ConsoleType console = Console(sim);
        SettlementRecord camp = sim.World!.Factions.Settlements.Single(s => s.Faction == Orc);
        SettlementRecord village = sim.World.Factions.Settlements.Single(s => s.Faction == Human);
        int Distance(SettlementRecord s) => Math.Max(Math.Abs(s.X - RealMap.Start.X), Math.Abs(s.Y - RealMap.Start.Y));

        StepTo(sim, (10L * TicksPerDay) + TicksPerHour);
        ConsoleResult list = console.Execute("settlements");

        Assert.True(list.Success, list.Text);
        Assert.Equal(
            [
                "settlements: 2 (day 10)",
                $"  #{village.Id} human human_town (level 2 of 3) at {village.X},{village.Y}, {Distance(village)} tiles from the start: population 25, garrison 305/600, treasury 253/500, strategic", // no depleted boost (wave 2)
                $"  #{camp.Id} orc orc_camp (level 1 of 3) at {camp.X},{camp.Y}, {Distance(camp)} tiles from the start: population 10, garrison 240/240, treasury 200/200, strategic", // the camp grows on day 32 (wave 2)
            ],
            list.Lines);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void FactionCommandsNeedAWorld()
    {
        ConsoleType console = Console(new Simulation(42, SimTestData.Real));

        Assert.False(console.Execute("factions").Success);
        Assert.False(console.Execute("relation orc 5").Success);
        Assert.False(console.Execute("settlements").Success);
    }
}
