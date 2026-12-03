using Core.Combat;
using Core.DevConsole;
using Core.Factions;
using Core.Logging;
using Core.Raids;
using Core.Sim;
using Core.Tests.War;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.DevConsoleTests;

/// <summary>The raids' console commands (NFR-07, slice C3): raid, alarm, raids.</summary>
public sealed class DevConsoleRaidTests
{
    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, sim.Content, Path.GetTempPath()));

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WAR-05")]
    public void RaidTestQueuesATestRaidAndRecruitQueuesARecruit()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        ConsoleType console = Console(sim);

        ConsoleResult plain = console.Execute("raidtest");
        Assert.True(plain.Success, plain.Text);
        Assert.Equal(new DevTestRaidCommand(sim.Content.Raids.TestRaidRules.Count, "auto", false), Assert.Single(sim.PendingCommands).Command);
        sim.Step();
        Assert.Equal(PartyState.Marching, RaidTestWorld.Party(sim).State); // announced; on the map after testRaid.warningTicks
        sim.Step(sim.Content.Raids.TestRaidRules.WarningTicks);
        Assert.Equal(PartyState.Engaged, RaidTestWorld.Party(sim).State);

        Assert.True(console.Execute("raidtest 8 w ram").Success);
        Assert.Equal(new DevTestRaidCommand(8, "w", true), Assert.Single(sim.PendingCommands).Command);
        Assert.True(console.Execute("raidtest 3").Success);
        Assert.True(console.Execute("raidtest S").Success);
        Assert.Equal(new DevTestRaidCommand(sim.Content.Raids.TestRaidRules.Count, "s", false), sim.PendingCommands[^1].Command);
        Assert.False(console.Execute("raidtest 0").Success);
        Assert.False(console.Execute("raidtest 6 up").Success);
        Assert.False(console.Execute("raidtest 6 w ram more").Success);

        // Wave 2b: a habit for the test raid (the sentinel's hint can be tried at will).
        Assert.True(console.Execute("raidtest 4 n weak_wall").Success);
        Assert.Equal(new DevTestRaidCommand(4, "n", false, "weak_wall"), sim.PendingCommands[^1].Command);
        Assert.True(console.Execute("raidtest 4 ram direct").Success);
        Assert.Equal(new DevTestRaidCommand(4, "auto", true, "direct"), sim.PendingCommands[^1].Command);
        Assert.False(console.Execute("raidtest 4 n none").Success);
        Assert.False(console.Execute("raidtest 4 n weak_wall ram").Success);

        // 25.10.2026: «promote» is gone; «recruit» recruits a chosen resident for a role.
        Core.Entities.EntityId storage = sim.World!.Buildings.Entities[0];
        Core.Entities.EntityId resident = sim.World.Residents.Entities[0];
        ConsoleResult recruit = console.Execute($"recruit {storage.Index} {resident.Index} archer");
        Assert.True(recruit.Success, recruit.Text);
        Assert.Equal(new RecruitSoldierCommand(storage, resident, "archer"), sim.PendingCommands[^1].Command);
        Assert.False(console.Execute($"recruit {storage.Index} {resident.Index} farmer").Success);
        Assert.False(console.Execute("recruit").Success);
        Assert.False(console.Execute("promote 1").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WAR-05")]
    public void RaidTestTakesCatapultsUpToTheDataCap()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        ConsoleType console = Console(sim);
        int cap = sim.Content.Raids.TestRaidRules.MaxCatapults;

        Assert.True(console.Execute("raidtest 6 n ram catapult=2").Success);
        Assert.Equal(new DevTestRaidCommand(6, "n", true, string.Empty, 2), Assert.Single(sim.PendingCommands).Command);
        Assert.True(console.Execute("raidtest catapult").Success);
        Assert.Equal(new DevTestRaidCommand(sim.Content.Raids.TestRaidRules.Count, "auto", false, string.Empty, 1), sim.PendingCommands[^1].Command);
        Assert.True(console.Execute("raidtest 4 s CATAPULT=3 weak_wall").Success);
        Assert.Equal(new DevTestRaidCommand(4, "s", false, "weak_wall", 3), sim.PendingCommands[^1].Command);

        int queued = sim.PendingCommands.Count;
        Assert.False(console.Execute("raidtest 6 catapult=0").Success);
        Assert.False(console.Execute("raidtest 6 catapult=x").Success);
        Assert.False(console.Execute("raidtest 6 catapult=").Success);
        Assert.False(console.Execute("raidtest 6 catapults").Success);
        Assert.False(console.Execute($"raidtest 6 catapult={cap + 1}").Success);
        Assert.False(console.Execute("raidtest 6 weak_wall catapult").Success);
        Assert.Equal(queued, sim.PendingCommands.Count);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ATestRaidBringsTheRequestedCatapultsAndRefusesMoreThanTheCap()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        Assert.True(sim.Content.TryGetId(sim.Content.Raids.TestRaidRules.Catapult, out Core.Content.DefId catapult));
        int cap = sim.Content.Raids.TestRaidRules.MaxCatapults;

        sim.Enqueue(new DevTestRaidCommand(6, "n", true, string.Empty, cap));
        sim.Step();
        PartyRecord party = RaidTestWorld.Party(sim);
        Assert.Equal(cap, party.Composition.Where(u => u.Unit == catapult).Sum(u => u.Count));
        Assert.Equal(6 + 1 + cap, RaidParty.CountOf(party.Composition));

        (Simulation plain, _) = RaidTestWorld.NewTown(villagers: 3);
        plain.Enqueue(new DevTestRaidCommand(6, "n", false));
        plain.Step();
        Assert.DoesNotContain(RaidTestWorld.Party(plain).Composition, u => u.Unit == catapult);

        (Simulation over, _) = RaidTestWorld.NewTown(villagers: 3);
        over.Enqueue(new DevTestRaidCommand(6, "n", false, string.Empty, cap + 1));
        over.Enqueue(new DevTestRaidCommand(6, "n", false, string.Empty, -1));
        over.Step();
        Assert.Empty(over.World!.Factions.Parties);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void ACatapultTestRaidRoundTripsAndOldCommandsHashAsBefore()
    {
        var withCatapults = new DevTestRaidCommand(5, "e", true, "direct", 2);
        Assert.Equal(withCatapults, Core.Save.CommandDto.FromCommand(withCatapults).ToCommand());
        var noHabit = new DevTestRaidCommand(5, "e", false, string.Empty, 3);
        Assert.Equal(noHabit, Core.Save.CommandDto.FromCommand(noHabit).ToCommand());

        var plain = new DevTestRaidCommand(5, "e", true, "direct");
        Core.Save.DevTestRaidCommandDto plainDto = Assert.IsType<Core.Save.DevTestRaidCommandDto>(Core.Save.CommandDto.FromCommand(plain));
        Assert.Null(plainDto.Catapults);
        Assert.Equal(plain, plainDto.ToCommand());
        Assert.Null(Assert.IsType<Core.Save.DevTestRaidCommandDto>(Core.Save.CommandDto.FromCommand(new DevTestRaidCommand(5, "e", true))).Catapults);

        // Without catapults the hashed state is exactly what it was before the field existed.
        var before = new Core.Determinism.StateWriter();
        before.WriteInt32(5);
        before.WriteString("e");
        before.WriteBool(true);
        before.WriteString("direct");
        var now = new Core.Determinism.StateWriter();
        plain.WriteState(now);
        Assert.Equal(before.ToArray(), now.ToArray());
        var bare = new Core.Determinism.StateWriter();
        new DevTestRaidCommand(5, "e", true).WriteState(bare);
        Assert.Equal(before.ToArray()[..^10], bare.ToArray());

        var tail = new Core.Determinism.StateWriter();
        noHabit.WriteState(tail);
        var expected = new Core.Determinism.StateWriter();
        expected.WriteInt32(5);
        expected.WriteString("e");
        expected.WriteBool(false);
        expected.WriteString(string.Empty);
        expected.WriteInt32(3);
        Assert.Equal(expected.ToArray(), tail.ToArray());
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WAR-05")]
    public void RaidForcesARaidAndRaidsListsIt()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        ConsoleType console = Console(sim);

        ConsoleResult raid = console.Execute("raid orc 60");
        Assert.True(raid.Success, raid.Text);
        Assert.Equal($"raid orc queued for tick {sim.Tick + 1} (see 'raids')", raid.Text);
        sim.Step();
        PartyRecord party = RaidTestWorld.Party(sim);
        Assert.Equal(60, party.Points);

        string[] lines = [.. console.Execute("raids").Lines];
        Assert.StartsWith("alarm: off", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("goods wealth ", lines[1], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("  orc: anger 0/-", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("party 1 raid of orc: gathering, 2 fighters (60 points, habit ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  settlement 2 (orc_camp): garrison 180, might 0, next raid ", StringComparison.Ordinal));

        Assert.True(console.Execute("raid").Success);
        Assert.False(console.Execute("raid elf").Success);
        Assert.False(console.Execute("raid player").Success);
        Assert.False(console.Execute("raid orc -5").Success);
        Assert.False(console.Execute("raid orc 1 2").Success);
        Assert.False(console.Execute("raids now").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-NPC-10")]
    public void AlarmRingsTheBellAndCallsItOff()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1);
        ConsoleType console = Console(sim);

        Assert.True(console.Execute("alarm").Success);
        sim.Step();
        Assert.True(AlarmRules.IsOn(sim));
        Assert.StartsWith("alarm: on (manual)", console.Execute("raids").Lines[0], StringComparison.Ordinal);
        Assert.True(console.Execute("alarm").Success);
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.True(console.Execute("alarm on").Success);
        sim.Step();
        Assert.True(AlarmRules.IsOn(sim));
        Assert.True(console.Execute("alarm off").Success);
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.False(console.Execute("alarm maybe").Success);
        Assert.Contains(sim.World!.CombatEvents, e => e.Kind == CombatEventKind.AlarmChanged);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WAR-02")]
    public void MilitiaTellsThePriceCallsAndDismisses()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 10);
        ConsoleType console = Console(sim);

        ConsoleResult price = console.Execute("militia price");
        Assert.True(price.Success, price.Text);
        Assert.StartsWith("militia: 3 of 10 villagers (cap 3 of 10 residents)", price.Text, StringComparison.Ordinal);
        Assert.Empty(sim.PendingCommands);
        Assert.Equal($"militia on queued for tick {sim.Tick + 1}", console.Execute("militia").Text);
        Assert.Equal(new CallMilitiaCommand(true), Assert.Single(sim.PendingCommands).Command);
        sim.Step();
        Assert.NotNull(sim.World!.Combat.Militia);
        Assert.Contains(", militia 3 of 3 until tick", console.Execute("raids").Lines[0], StringComparison.Ordinal);
        Assert.EndsWith("refused: already_called", console.Execute("militia price").Text, StringComparison.Ordinal);
        Assert.True(console.Execute("militia").Success); // switches it off
        sim.Step();
        Assert.Null(sim.World.Combat.Militia);
        Assert.True(console.Execute("militia on").Success);
        Assert.True(console.Execute("militia off").Success);
        Assert.False(console.Execute("militia maybe").Success);
        Assert.False(console.Execute("militia on now").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-NPC-10")]
    public void AlarmArmsCallsEveryoneToTheDefenceAndResidentsShowHealthAndFightingSkills()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1);
        ConsoleType console = Console(sim);

        ConsoleResult arms = console.Execute("alarm arms");
        Assert.True(arms.Success, arms.Text);
        Assert.Equal($"everyone to the defence on queued for tick {sim.Tick + 1}", arms.Text);
        Assert.Equal(new CallToArmsCommand(true), Assert.Single(sim.PendingCommands).Command);
        sim.Step();
        Assert.True(AlarmRules.IsOn(sim) && AlarmRules.IsCallToArms(sim));
        Assert.EndsWith("everyone to the defence", console.Execute("raids").Lines[0], StringComparison.Ordinal);
        Assert.True(console.Execute("alarm arms off").Success);
        sim.Step();
        Assert.False(AlarmRules.IsCallToArms(sim));
        Assert.False(console.Execute("alarm arms maybe").Success);
        Assert.False(console.Execute("alarm arms on now").Success);

        // Wave 1a: the player is not offered "everyone to arms" any more; the argument is hidden from the usage and the help.
        Assert.DoesNotMatch(@"\barms\b", console.Execute("help").Text);
        Assert.DoesNotMatch(@"\barms\b", console.Execute("help alarm").Text);
        Assert.DoesNotMatch(@"\barms\b", console.Execute("alarm maybe").Text);

        string line = console.Execute("residents").Lines[2];
        Assert.Contains(" | hp 40/40", line, StringComparison.Ordinal);
        Assert.Contains(" | melee ", line, StringComparison.Ordinal);
        Assert.Contains(" shooting ", line, StringComparison.Ordinal);
        Assert.Contains(" trained 0 | skills ", line, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-NPC-09")]
    public void GarrisonSetsTheTargetAndTheRecruiting()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1);
        ConsoleType console = Console(sim);
        EntityIdText(sim, out string storage);

        ConsoleResult set = console.Execute($"garrison {storage} 3 auto");
        Assert.True(set.Success, set.Text);
        Assert.StartsWith("garrison 3 auto at ", set.Text, StringComparison.Ordinal);
        Assert.IsType<SetGarrisonCommand>(Assert.Single(sim.PendingCommands).Command);
        Assert.True(((SetGarrisonCommand)sim.PendingCommands[0].Command).AutoRecruit);
        sim.Step();
        Assert.True(console.Execute($"garrison {storage} 0").Success);
        Assert.False(((SetGarrisonCommand)sim.PendingCommands[0].Command).AutoRecruit);
        Assert.False(console.Execute($"garrison {storage}").Success);
        Assert.False(console.Execute($"garrison {storage} -1").Success);
        Assert.False(console.Execute($"garrison {storage} 2 sometimes").Success);
    }

    // The first building's id as the console writes it.
    private static void EntityIdText(Simulation sim, out string id) => id = sim.World!.Buildings.Entities[0].Index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    [Trait("Req", "NFR-07")]
    public void TheRaidCommandsNeedAWorld()
    {
        var sim = new Simulation(3, Tests.Sim.SimTestData.Real);
        ConsoleType console = Console(sim);
        Assert.False(console.Execute("raid").Success);
        Assert.False(console.Execute("alarm").Success);
        Assert.False(console.Execute("raids").Success);
    }
}
