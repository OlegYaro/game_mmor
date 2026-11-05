using System.Diagnostics;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The ally's help (wave 6, plan «Замирить край» п. 5, <see cref="AllyHelpRules"/>): from the alliance line (relation 50) on, an announced
/// raid brings the human town's guards once — not at 49, not again within the cooldown; they come onto the map at their tick, fight the
/// raiders on the player's side (the defence goes better than without them), take no orders of the player, walk home after the raid and
/// leave the map, or turn back when the raid is over first; everything is deterministic, saves mid-help and goes on tick for tick, and a
/// game without an alliance saves and hashes as before.
/// </summary>
public sealed class AllyHelpTests(ITestOutputHelper output)
{
    private static AllyHelpDef Rules => SimTestData.Real.Factions.AllyHelp;

    private static int AllianceMin => SimTestData.Real.Factions.AllianceMin;

    // A small town with a human village and an orc camp (the same corner), the grace over and the relation with the humans at `relation`.
    private static Simulation NewTown(int relation, int guards = 0)
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 2, guards: guards);
        AddCamp(sim, Human);
        EndGrace(sim);
        Assert.True(sim.Content.TryGetId(sim.Content.Factions.DebugReason, out DefId debug));
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, debug, 0, relation - RelationRules.Get(sim, FactionIds.Player, Human)));
        Assert.Equal(relation, RelationRules.Get(sim, FactionIds.Player, Human));
        return sim;
    }

    private static AllyHelp Help(Simulation sim) => Assert.Single(sim.World!.Factions.AllyHelps);

    // Steps until the help is in `state` (or, for Home, back after having been out).
    private static void StepUntil(Simulation sim, AllyHelpState state, int limit = 20_000) =>
        CombatTestWorld.StepUntil(sim, () => sim.World!.Factions.AllyHelps.Count == 1 && sim.World.Factions.AllyHelps[0].State == state, limit);

    // A raid of `points` is forced and warned; returns the party.
    private static PartyRecord WarnedRaid(Simulation sim, int points)
    {
        PartyRecord party = ForceRaid(sim, points);
        CombatTestWorld.StepUntil(sim, () => sim.Tick > Party(sim).WarnTick, 5000);
        return party;
    }

    private static int Killed(Simulation sim, PartyRecord party) =>
        sim.World!.Factions.Parties.FirstOrDefault(p => p.Id == party.Id)?.FallenList.Sum(f => f.Count)
        ?? sim.World.FactionEvents.Where(e => e.Kind is FactionEventKind.RaidRepelled).Select(e => e.Shift).DefaultIfEmpty(0).Last();

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-WAR-05")]
    public void AnAllySendsItsGuardsForAnAnnouncedRaidFromTheAllianceLineOnButNotBelowIt()
    {
        Simulation below = NewTown(AllianceMin - 1);
        Assert.False(FriendPerks.IsAlly(below, Human));
        Assert.Empty(AllyHelpRules.Views(below)); // a friend, no ally: no help to tell of
        WarnedRaid(below, 120);
        Assert.Empty(below.World!.Factions.AllyHelps);
        Assert.DoesNotContain(below.World.FactionEvents, e => e.Kind == FactionEventKind.AllyHelpSent);

        Simulation sim = NewTown(AllianceMin);
        GameWorld world = sim.World!;
        AllyHelpView ready = Assert.Single(AllyHelpRules.Views(sim));
        Assert.Equal((Human, "human", AllyHelpState.Home, Rules.GuardCount, true, 0L), (ready.Faction, ready.RaceId, ready.State, ready.Guards, ready.Ready, ready.ReadyTick));
        PartyRecord party = WarnedRaid(sim, 120);
        AllyHelp help = Help(sim);
        int town = world.Factions.Settlements.Single(x => x.Faction == Human).Id;
        long warned = world.FactionEvents.Single(e => e.Kind == FactionEventKind.RaidWarning).Tick;
        Assert.Equal((Human, town, party.Id, warned), (help.Faction, help.Settlement, help.Raid, help.SentTick));
        Assert.True(help.State == AllyHelpState.Coming || help.State == AllyHelpState.Here, help.ToString());
        Assert.Equal(warned + RaidParty.TravelTicks(sim, world, town, help.EntryTile), help.ArriveTick);
        FactionEvent sent = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.AllyHelpSent);
        Assert.Equal((Human, town, Rules.GuardCount, party.Id, help.ArriveTick, warned), (sent.Faction, sent.Settlement, sent.Shift, sent.Total, sent.AtTick, sent.Tick));
        Assert.False(AllyHelpRules.WouldHelp(sim, Human, out _)); // help is out
        Assert.Equal(warned + Rules.CooldownTicks, AllyHelpRules.ReadyTick(sim, Human));

        // They come onto the map at their tick: the player's fighters of the data's unit, no residents, no orders of the player.
        StepUntil(sim, AllyHelpState.Here);
        help = Help(sim);
        Assert.Equal(Rules.GuardCount, help.Guards.Count);
        Assert.True(sim.Content.TryGetId(Rules.Unit, out DefId unit));
        foreach (EntityId guard in help.Guards)
        {
            Combatant c = world.Combatants.Get(guard);
            Assert.Equal((FactionIds.Player, unit), (c.Faction, c.Unit));
            Assert.False(world.Residents.Has(guard));
            Assert.True(AllyHelpRules.IsGuard(world, guard));
            Assert.False(CommandOrders.IsCommandable(sim, guard));
            Assert.Equal(CommandOrders.Foreign, CommandOrders.WhyNot(sim, world, guard));
            Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend), (world.CombatOrders.Get(guard).Kind, world.CombatOrders.Get(guard).Stance));
        }

        FactionEvent arrived = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.AllyArrived);
        Assert.Equal((Human, town, Rules.GuardCount, party.Id), (arrived.Faction, arrived.Settlement, arrived.Shift, arrived.Total));
        AllyHelpView here = Assert.Single(AllyHelpRules.Views(sim));
        Assert.Equal((AllyHelpState.Here, Rules.GuardCount, false), (here.State, here.Guards, here.Ready));
        var squad = new List<SquadMember>();
        CommandOrders.CollectSquad(sim, squad);
        Assert.DoesNotContain(squad, m => help.Guards.Contains(m.Entity));
    }

    // The same raid on the same town, with and without the ally: the guards kill raiders, and fewer of the player's die or more raiders fall.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-WAR-05")]
    public void TheGuardsFightAlongsideTheDefendersAndTheDefenceGoesBetter()
    {
        (int killed, int lost, int stacks) Defend(int relation)
        {
            Simulation sim = NewTown(relation, guards: 1);
            CombatTestWorld.Arm(sim, 1);
            PartyRecord party = WarnedRaid(sim, 150);
            RaidTestWorld.StepUntil(sim, null, 30_000);
            int residentsLost = sim.World!.CombatEvents.Count(e => e.Kind == CombatEventKind.ResidentKilled);
            PartyRecord? left = sim.World.Factions.Parties.FirstOrDefault(p => p.Id == party.Id);
            return (Killed(sim, party), residentsLost, left?.StacksTaken ?? 0);
        }

        (int killedAlone, int lostAlone, int stacksAlone) = Defend(AllianceMin - 1);
        (int killedAllied, int lostAllied, int stacksAllied) = Defend(AllianceMin);
        output.WriteLine($"alone: {killedAlone} raiders killed, {lostAlone} residents lost, {stacksAlone} stacks; allied: {killedAllied}, {lostAllied}, {stacksAllied}");
        Assert.True(killedAllied > killedAlone,
            $"alone: {killedAlone} raiders killed, {lostAlone} residents lost, {stacksAlone} stacks; allied: {killedAllied}, {lostAllied}, {stacksAllied}");
        Assert.True(lostAllied <= lostAlone && stacksAllied <= stacksAlone,
            $"alone: {killedAlone} raiders killed, {lostAlone} residents lost, {stacksAlone} stacks; allied: {killedAllied}, {lostAllied}, {stacksAllied}");
    }

    // After the raid the guards walk to the entry tile and leave the map; the record keeps only the tick (the cooldown's clock).
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheGuardsGoHomeAfterTheRaidAndLeaveTheMap()
    {
        Simulation sim = NewTown(AllianceMin, guards: 1);
        GameWorld world = sim.World!;
        PartyRecord party = WarnedRaid(sim, 120);
        StepUntil(sim, AllyHelpState.Here);
        List<EntityId> guards = [.. Help(sim).Guards];
        RaidTestWorld.StepUntil(sim, null, 30_000);
        StepUntil(sim, AllyHelpState.Leaving, 10);
        AllyHelp leaving = Help(sim);
        Assert.All(leaving.Guards, g => Assert.Equal(CombatOrderKind.Retreat, world.CombatOrders.Get(g).Kind));
        int fallen = leaving.Fallen;
        Assert.Equal((guards.Count, guards.Count), (leaving.Sent, leaving.Guards.Count + fallen));
        int home = leaving.Guards.Count;

        StepUntil(sim, AllyHelpState.Home, 5000);
        Assert.All(guards, g => Assert.False(sim.Entities.IsAlive(g)));
        AllyHelp back = Help(sim);
        Assert.Equal(new AllyHelp(Human, AllyHelpState.Home, leaving.SentTick, 0, 0, FactionTable.Never, -1, 0, 0, []), back);
        FactionEvent left = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.AllyLeft);
        Assert.Equal((Human, AllyHelpRules.WentHome, home, fallen), (left.Faction, left.Reason, left.Shift, left.Total));
        Assert.NotEqual(0, party.Id);

        // Back home, within the cooldown: no help, the view says when it is ready.
        AllyHelpView view = Assert.Single(AllyHelpRules.Views(sim));
        Assert.Equal((AllyHelpState.Home, false, back.SentTick + Rules.CooldownTicks, 0), (view.State, view.Ready, view.ReadyTick, view.Guards));
    }

    // Once per raid and the cooldown between: a second raid within it brings none; one tick after it, the next one does.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheCooldownHoldsTheNextHelpAndItComesOnceItIsOver()
    {
        Simulation sim = NewTown(AllianceMin, guards: 1);
        GameWorld world = sim.World!;
        WarnedRaid(sim, 90);
        StepUntil(sim, AllyHelpState.Here);
        RaidTestWorld.StepUntil(sim, null, 30_000);
        StepUntil(sim, AllyHelpState.Home, 5000);
        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.Count == 0 && !AlarmRules.IsOn(sim), 30_000);

        // Within the cooldown (one tick short of it at the warning): nothing.
        AllyHelp home = Help(sim);
        PartyRecord second = ForceRaid(sim, 90);
        List<AllyHelp> helps = world.Factions.AllyHelpsList;
        helps[0] = home with { SentTick = second.WarnTick - Rules.CooldownTicks + 1 };
        CombatTestWorld.StepUntil(sim, () => sim.Tick > second.WarnTick, 30_000);
        Assert.Equal(AllyHelpState.Home, Help(sim).State);
        Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.AllyHelpSent);
        RaidTestWorld.StepUntil(sim, null, 30_000);
        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.Count == 0 && !AlarmRules.IsOn(sim), 30_000);

        // Exactly the cooldown since the last help at the warning: it comes.
        PartyRecord third = ForceRaid(sim, 90);
        helps[0] = Help(sim) with { SentTick = third.WarnTick - Rules.CooldownTicks };
        CombatTestWorld.StepUntil(sim, () => sim.Tick > third.WarnTick, 30_000);
        Assert.Equal(third.Id, Help(sim).Raid);
        Assert.NotEqual(AllyHelpState.Home, Help(sim).State);
        Assert.Equal(2, world.FactionEvents.Count(e => e.Kind == FactionEventKind.AllyHelpSent));
    }

    // A raid over before the guards arrive turns them back on the way; dead guards count among the fallen.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheGuardsTurnBackWhenTheRaidIsOverFirstAndTheFallenAreCounted()
    {
        Simulation sim = NewTown(AllianceMin);
        GameWorld world = sim.World!;
        ForceRaid(sim, 120);
        CombatTestWorld.StepUntil(sim, () => world.Factions.AllyHelps.Count == 1, 5000);
        Assert.Equal(AllyHelpState.Coming, Help(sim).State); // sent in the warning's tick, still on the way
        List<AllyHelp> helps = world.Factions.AllyHelpsList;
        helps[0] = Help(sim) with { ArriveTick = sim.Tick + 100_000 };
        RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        foreach (EntityId member in Members(sim, Party(sim)))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        StepUntil(sim, AllyHelpState.Home, 200);
        FactionEvent left = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.AllyLeft);
        Assert.Equal((AllyHelpRules.TurnedBack, 0, 0), (left.Reason, left.Shift, left.Total));
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.AllyArrived);

        // A guard killed on the map: out of the list, one more fallen.
        Simulation other = NewTown(AllianceMin);
        WarnedRaid(other, 120);
        StepUntil(other, AllyHelpState.Here);
        EntityId first = Help(other).Guards[0];
        other.Enqueue(new DevKillCommand(first));
        other.Step();
        Assert.False(other.Entities.IsAlive(first));
        Assert.Equal((Rules.GuardCount - 1, 1), (Help(other).Guards.Count, Help(other).Fallen));
        Assert.Equal(1, Assert.Single(AllyHelpRules.Views(other)).Fallen);
    }

    // The bell ends the alarm and takes the alarm's orders of the player's fighters away; the guards take their posts again.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheGuardsKeepTheirPostsWhenTheAlarmIsRungOff()
    {
        Simulation sim = NewTown(AllianceMin);
        GameWorld world = sim.World!;
        WarnedRaid(sim, 120);
        StepUntil(sim, AllyHelpState.Here);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.All(Help(sim).Guards, g => Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend), (world.CombatOrders.Get(g).Kind, world.CombatOrders.Get(g).Stance)));
    }

    // Two runs give the same help tick for tick; a save while the guards are coming, on the map and leaving loads into the same bytes and goes
    // on tick for tick until they are home.
    [Theory]
    [InlineData(AllyHelpState.Coming)]
    [InlineData(AllyHelpState.Here)]
    [InlineData(AllyHelpState.Leaving)]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheHelpIsDeterministicAndASaveMidHelpGoesOnAlike(AllyHelpState at)
    {
        Simulation a = NewTown(AllianceMin, guards: 1);
        Simulation b = NewTown(AllianceMin, guards: 1);
        foreach (Simulation sim in new[] { a, b })
        {
            ForceRaid(sim, 120);
            if (at == AllyHelpState.Coming)
            {
                // Sent in the warning's tick, the guards come some ticks later: a save in between.
                CombatTestWorld.StepUntil(sim, () => sim.World!.Factions.AllyHelps.Count == 1, 5000);
                Assert.Equal(AllyHelpState.Coming, Help(sim).State);
            }
            else
            {
                StepUntil(sim, at, 40_000);
                sim.Step(at == AllyHelpState.Here ? 300 : 1);
            }
        }

        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.World!.Factions.AllyHelps, b.World!.Factions.AllyHelps);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));

        byte[] bytes = SaveGame.ToBytes(a);
        SaveLoadResult loaded = SaveGame.Read(bytes, a.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(a.World.Factions.CaptureState(), copy.World!.Factions.CaptureState());
        Assert.Contains("\"allyHelps\":", System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(a, new SaveWriteOptions(Indented: true))), StringComparison.Ordinal);

        for (int i = 0; i < 40_000 && !(Help(a).State == AllyHelpState.Home && a.World.Factions.Parties.Count == 0); i++)
        {
            a.Step();
            copy.Step();
            b.Step();
            if (a.Tick % 25 == 0 || Help(a).State != Help(copy).State)
            {
                Assert.True(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {a.Tick}: {a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes())} differs after the load.");
                Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
            }
        }

        Assert.Equal(AllyHelpState.Home, Help(a).State);
        Assert.Equal(a.World.Factions.AllyHelps, copy.World.Factions.AllyHelps);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Contains(a.World.FactionEvents, e => e.Kind == FactionEventKind.AllyLeft);
    }

    // A game that never reached the alliance writes no field and hashes as without one; a record changes the factions' hash; a save naming a
    // guard that is no living fighter, or help of the player, is refused.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AGameWithoutAnAllianceSavesAndHashesAsBeforeAndABrokenHelpIsRefused()
    {
        Simulation sim = NewTown(AllianceMin - 1);
        WarnedRaid(sim, 120);
        Assert.Empty(sim.World!.Factions.AllyHelps);
        string json = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        Assert.DoesNotContain("allyHelps", json, StringComparison.Ordinal);

        SubsystemHashes before = sim.ComputeHashes();
        sim.World.Factions.AllyHelpsList.Add(new AllyHelp(Human, AllyHelpState.Home, 5, 0, 0, FactionTable.Never, -1, 0, 0, []));
        Assert.Equal("factions", sim.ComputeHashes().FindFirstMismatch(before));
        byte[] good = SaveGame.ToBytes(sim);
        Assert.True(SaveGame.Read(good, sim.Content).Succeeded);

        // A guard that is no fighter (the storage), and help by the player itself.
        Simulation allied = NewTown(AllianceMin);
        WarnedRaid(allied, 120);
        StepUntil(allied, AllyHelpState.Here);
        List<AllyHelp> helps = allied.World!.Factions.AllyHelpsList;
        AllyHelp help = helps[0];
        EntityId building = allied.World.Buildings.Entities[0];
        helps[0] = help with { Guards = [building] };
        SaveLoadResult broken = SaveGame.Read(SaveGame.ToBytes(allied), allied.Content);
        Assert.False(broken.Succeeded);
        Assert.Contains("no living fighter", broken.Error!.Message, StringComparison.Ordinal);

        helps[0] = help with { Guards = [help.Guards[0], help.Guards[0]] };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(allied), allied.Content).Succeeded);
        helps[0] = help with { State = AllyHelpState.Home };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(allied), allied.Content).Succeeded);
        helps[0] = help with { State = AllyHelpState.Coming };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(allied), allied.Content).Succeeded); // coming with guards on the map
        helps[0] = help with { Settlement = 999 };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(allied), allied.Content).Succeeded);
        helps[0] = help;
        Assert.True(SaveGame.Read(SaveGame.ToBytes(allied), allied.Content).Succeeded);
    }
}

/// <summary>
/// NFR-02 for the ally's help (wave 6, the budget of <see cref="RaidBenchmarkTests"/>): the raid of 40 orcs on the real 512² map against a
/// town of 8 villagers and 12 guards, alone and with the human ally's guards; the average tick from the arrival on stays within 2 ms with
/// the guards and costs at most a little more than without them. Excluded with <c>--filter "Category!=Benchmark"</c>; the budget is for
/// Release.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class AllyHelpBenchmarkTests(ITestOutputHelper output)
{
    private const int Ticks = 1500;
    private const double MaxAverageMilliseconds = 2.0;

    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Category", "Benchmark")]
    public void TheAllysGuardsKeepTheRaidsTickWithinBudget()
    {
        (double alone, int none) = Measure(allied: false);
        (double allied, int guards) = Measure(allied: true);
        output.WriteLine($"40 orcs vs 12 guards, {Ticks} ticks from the arrival at most: alone {alone:F3} ms, with {guards} allied guards {allied:F3} ms a tick");
        Assert.Equal(0, none);
        Assert.Equal(SimTestData.Real.Factions.AllyHelp.GuardCount, guards);
        Assert.InRange(allied, 0.0, MaxAverageMilliseconds);
        Assert.InRange(allied, 0.0, (alone * 1.5) + 0.25);
    }

    // The average tick of the raid from its arrival on, and how many allied guards came.
    private static (double Average, int Guards) Measure(bool allied)
    {
        Simulation sim = Factions.FactionTestWorld.NewRealGame();
        Buildings.BuildingTestWorld.Build(sim, "campfire");
        EntityId storage = Buildings.BuildingTestWorld.Build(sim, "storage");
        Jobs.JobTestWorld.Fill(sim, storage, "berries", 200);
        Jobs.JobTestWorld.Fill(sim, storage, "wood", 200);
        for (int i = 0; i < 8; i++)
        {
            Jobs.JobTestWorld.Spawn(sim, "farmer");
        }

        for (int i = 0; i < 12; i++)
        {
            Jobs.JobTestWorld.Spawn(sim, "guard");
        }

        if (allied)
        {
            Assert.True(sim.Content.TryGetId(sim.Content.Factions.DebugReason, out DefId debug));
            Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, debug, 0, sim.Content.Factions.AllianceMin - RelationRules.Get(sim, FactionIds.Player, Human)));
        }

        GameWorld world = sim.World!;
        sim.Enqueue(new DevForceRaidCommand("orc", 100_000));
        sim.Step();
        PartyRecord party = Party(sim);
        Factions.FactionTestWorld.StepTo(sim, party.ArriveTick - 1);
        int guards = world.Factions.AllyHelps.Sum(h => h.Guards.Count);
        double total = 0;
        int ticks = 0;
        for (int i = 0; i < Ticks && world.Factions.Parties.Count > 0 && world.Factions.Parties[0].State != PartyState.Returning; i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            total += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            ticks++;
        }

        return (total / ticks, guards);
    }
}
