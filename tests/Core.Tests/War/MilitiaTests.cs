using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The militia instead of «Все к оружию» (wave 2b, owner's V5 = A, 03_plan §D п. 3, SIM-011, CON-032, CON-033): villagers — never a
/// soldier — called to the posts for a while, at most a share of the residents, with the price told before the call; it ends by
/// itself with the alarm or the timer, wounded members withdraw, and a save in the middle goes on like the run.
/// </summary>
public sealed class MilitiaTests
{
    private static MilitiaDef Rules => SimTestData.Real.Combat.MilitiaRules;

    private static EntityId[] Villagers(Simulation sim) =>
        [.. sim.World!.Residents.Entities.ToArray().Where(e => Combatants.IsVillager(sim, e))];

    private static EntityId[] Guards(Simulation sim) =>
        [.. sim.World!.Residents.Entities.ToArray().Where(e => !Combatants.IsVillager(sim, e))];

    private static MilitiaState Militia(Simulation sim) => Assert.IsType<MilitiaState>(sim.World!.Combat.Militia);

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void TheCallTakesAShareOfTheVillagersAndNeverASoldier()
    {
        (Simulation sim, _) = NewTown(villagers: 10, guards: 2);
        sim.Step(5);
        MilitiaQuote quote = AlarmRules.QuoteMilitia(sim);
        int cap = 12 * Rules.SharePermille / 1000;
        Assert.Equal((cap, 10, 12, cap, (string?)null), (quote.Count, quote.Eligible, quote.Residents, quote.Cap, quote.Refusal));
        Assert.Equal(Rules.DurationTicks, quote.ReturnTicks); // no raid, no alarm: the whole call
        Assert.Equal(Rules.WithdrawHpPermille, quote.WithdrawHpPermille);

        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        MilitiaState militia = Militia(sim);
        Assert.Equal(cap, militia.Members.Count);
        Assert.Equal(cap, militia.Called);
        Assert.Equal(militia.StartTick + Rules.DurationTicks, militia.UntilTick);
        Assert.All(militia.Members, m => Assert.True(Combatants.IsVillager(sim, m)));
        Assert.All(militia.Members, m => Assert.Equal(ResidentState.Defending, sim.World!.Residents.Get(m).State));
        Assert.Equal(militia.Members.OrderBy(m => m.Index), militia.Members);
        CombatEvent on = Assert.Single(sim.World!.CombatEvents, e => e.Kind == CombatEventKind.MilitiaChanged);
        Assert.Equal(("on", cap, Rules.DurationTicks), (on.Name, on.X, on.Y));

        // The guards are not touched: no alarm, no post, their service goes on.
        Assert.All(Guards(sim), g => Assert.NotEqual(ResidentState.Defending, sim.World!.Residents.Get(g).State));
        Assert.All(Guards(sim), g => Assert.False(AlarmRules.IsMilitia(sim.World!, g)));

        // A second call is refused while one stands.
        Assert.Equal(AlarmRules.MilitiaAlreadyCalled, AlarmRules.QuoteMilitia(sim).Refusal);
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        Assert.Contains(sim.World!.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == CallMilitiaCommand.KindName
            && e.Reason == AlarmRules.MilitiaAlreadyCalled);
        Assert.Equal(cap, Militia(sim).Members.Count);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void LaborersComeFirstAndTheWoundedStayHome()
    {
        (Simulation sim, _) = NewTown(villagers: 6);
        GameWorld world = sim.World!;
        EntityId builder = JobTestWorld.SpawnIdle(sim, "builder");
        EntityId lumberjack = JobTestWorld.SpawnIdle(sim, "lumberjack");
        EntityId woundedBuilder = JobTestWorld.SpawnIdle(sim, "builder");
        CombatRules.Damage(sim, woundedBuilder, Combatants.MaxHp(sim, woundedBuilder) / 2, EntityId.None); // below the call's least health
        sim.Step();

        // 9 residents: 2 called (300 ‰ rounded down) — the healthy builder, then the lumberjack; the farmers and the wounded stay.
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        Assert.Equal(new[] { builder, lumberjack }.OrderBy(e => e.Index), Militia(sim).Members);
        Assert.Equal(8, AlarmRules.QuoteMilitia(sim).Eligible);
        Assert.False(AlarmRules.IsMilitia(world, woundedBuilder));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void TooSmallATownCannotCallAndADismissalWithoutAMilitiaIsRefused()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        sim.Step();
        MilitiaQuote quote = AlarmRules.QuoteMilitia(sim);
        Assert.Equal((0, AlarmRules.MilitiaTooFew), (quote.Count, quote.Refusal));
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Enqueue(new CallMilitiaCommand(false));
        sim.Step();
        Assert.Null(sim.World!.Combat.Militia);
        Assert.Contains(sim.World.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == AlarmRules.MilitiaTooFew);
        Assert.Contains(sim.World.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == AlarmRules.MilitiaNotCalled);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-NPC-10")]
    public void InPeaceTheMilitiaHoldsThePostsWhileTheOthersWorkAndThePlayerOrdersIt()
    {
        (Simulation sim, _) = NewTown(villagers: 10);
        GameWorld world = sim.World!;
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step(2);
        MilitiaState militia = Militia(sim);
        Assert.False(AlarmRules.IsOn(sim));
        foreach (EntityId member in militia.Members)
        {
            Assert.True(world.CombatOrders.TryGet(member, out CombatOrder post));
            Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend, false), (post.Kind, post.Stance, post.ByPlayer));
            Assert.True(CommandOrders.IsCommandable(sim, member));
        }

        EntityId other = Villagers(sim).First(v => !militia.Contains(v));
        Assert.False(CommandOrders.IsCommandable(sim, other));
        Assert.NotEqual(ResidentState.Defending, world.Residents.Get(other).State);

        // The player moves one member; the posting does not take the order back.
        EntityId moved = militia.Members[0];
        (int x, int y) = CombatTestWorld.PassableAt(sim, CombatTestWorld.TileOf(sim, moved).X, CombatTestWorld.TileOf(sim, moved).Y, 3);
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([moved]), x, y));
        sim.Step(3);
        Assert.True(world.CombatOrders.Get(moved).ByPlayer);

        // Dismissed: back to work, no orders, not orderable.
        sim.Enqueue(new CallMilitiaCommand(false));
        sim.Step();
        Assert.Null(world.Combat.Militia);
        Assert.All(militia.Members, m => Assert.False(world.CombatOrders.Has(m)));
        Assert.All(militia.Members, m => Assert.NotEqual(ResidentState.Defending, world.Residents.Get(m).State));
        Assert.All(militia.Members, m => Assert.False(CommandOrders.IsCommandable(sim, m)));
        CombatEvent off = world.CombatEvents.Last(e => e.Kind == CombatEventKind.MilitiaChanged);
        Assert.Equal(("off", "player", militia.Called, militia.Called), (off.Name, off.Reason, off.X, off.Y));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-NPC-10")]
    public void TheAlarmSheltersTheOthersButNotTheMilitiaAndItsEndSendsTheMilitiaHome()
    {
        (Simulation sim, _) = NewTown(villagers: 10, guards: 1);
        GameWorld world = sim.World!;
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        MilitiaState militia = Militia(sim);
        EntityId other = Villagers(sim).First(v => !militia.Contains(v));
        CombatTestWorld.StepUntil(sim, () => world.Residents.Get(other).State == ResidentState.Sheltered, 3000);
        Assert.All(militia.Members, m => Assert.Equal(ResidentState.Defending, world.Residents.Get(m).State));
        Assert.All(militia.Members, m => Assert.Equal(CombatantConditions.None, world.Combatants.Get(m).Flags & CombatantConditions.Sheltered));
        Assert.All(militia.Members, m => Assert.Equal(CombatStance.Defend, world.CombatOrders.Get(m).Stance));

        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.Null(world.Combat.Militia);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.MilitiaChanged && e.Name == "off" && e.Reason == "alarm_off");
        Assert.All(militia.Members, m => Assert.Equal(ResidentState.Idle, world.Residents.Get(m).State));
        Assert.All(militia.Members, m => Assert.False(world.CombatOrders.Has(m)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void TheCallEndsOnItsTimer()
    {
        (Simulation sim, _) = NewTown(villagers: 10);
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        long until = Militia(sim).UntilTick;
        sim.Step((int)(until - sim.Tick - 1));
        Assert.NotNull(sim.World!.Combat.Militia);
        sim.Step(2);
        Assert.Null(sim.World.Combat.Militia);
        Assert.Contains(sim.World.CombatEvents, e => e.Kind == CombatEventKind.MilitiaChanged && e.Name == "off" && e.Reason == "timer");
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AWoundedMemberWithdrawsToTheShelterAndTheLastOneEndsTheCall()
    {
        (Simulation sim, _) = NewTown(villagers: 7);
        GameWorld world = sim.World!;
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        MilitiaState militia = Militia(sim);
        Assert.Equal(2, militia.Members.Count);
        EntityId hurt = militia.Members[0];
        int max = Combatants.MaxHp(sim, hurt);
        CombatRules.Damage(sim, hurt, max - (max * Rules.WithdrawHpPermille / 1000), EntityId.None);
        sim.Step();
        Assert.False(AlarmRules.IsMilitia(world, hurt));
        Assert.Equal(2, Militia(sim).Called);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.MilitiaChanged && e.Name == "withdrew" && e.Subject == hurt);
        CombatTestWorld.StepUntil(sim, () => world.Residents.Get(hurt).State == ResidentState.Sheltered, 3000);

        EntityId last = Militia(sim).Members[0];
        CombatRules.Damage(sim, last, Combatants.MaxHp(sim, last), EntityId.None);
        sim.Step(2);
        Assert.Null(world.Combat.Militia);
        CombatEvent off = world.CombatEvents.Last(e => e.Kind == CombatEventKind.MilitiaChanged);
        Assert.Equal(("off", "none_left", 0, 2), (off.Name, off.Reason, off.X, off.Y));
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void AMemberFightsWithWhatComesToHand()
    {
        (Simulation sim, _) = NewTown(villagers: 10);
        EntityId villager = Villagers(sim)[0];
        FighterStats before = WeaponTiers.StatsOf(sim, villager, sim.World!.Combatants.Get(villager), 0);
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        EntityId member = Militia(sim).Members[0];
        FighterStats plain = before;
        if (member != villager)
        {
            plain = WeaponTiers.StatsOf(sim, villager, sim.World.Combatants.Get(villager), 0);
            Assert.Equal(before, plain);
        }

        FighterStats armed = WeaponTiers.StatsOf(sim, member, sim.World.Combatants.Get(member), 0);
        Resident r = sim.World.Residents.Get(member);
        int skill = WeaponTiers.SkillOf(r, ranged: false) / sim.Content.Combat.SkillDivisor;
        UnitDef unit = sim.Content.Get<UnitDef>(sim.World.Combatants.Get(member).Unit);
        Assert.Equal(unit.Attack + skill + Rules.AttackBonus, armed.Attack);
        Assert.Equal(unit.Defense + Rules.DefenseBonus, armed.Defense);
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWithACalledMilitiaLoadsAndGoesOnLikeTheRun()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 10, guards: 2);
        JobTestWorld.Fill(sim, storage, "wood", 120);
        ForceRaid(sim, 150);
        StepUntil(sim, PartyState.Marching);
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step(20);
        Assert.NotNull(sim.World!.Combat.Militia);

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(sim.World.Combat.Militia, copy.World!.Combat.Militia);
        for (int i = 0; i < 1500; i++)
        {
            sim.Step();
            copy.Step();
            SubsystemHashes a = sim.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load.");
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWithoutAMilitiaHasNoMilitiaFieldAndAMilitiaOfAStrangerIsRefused()
    {
        (Simulation sim, _) = NewTown(villagers: 10);
        sim.Step();
        var indented = new SaveWriteOptions(Indented: true);
        string json = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented));
        Assert.DoesNotContain("\"militia\"", json, StringComparison.Ordinal);

        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        json = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented)).Replace(" ", string.Empty, StringComparison.Ordinal);
        Assert.Contains("\"militia\":{", json, StringComparison.Ordinal);

        // A member that is no resident (the hero) makes the save invalid.
        MilitiaState militia = Militia(sim);
        sim.World!.Combat.Militia = militia with { Members = [.. militia.Members.Append(sim.World.HeroEntity).OrderBy(e => e.Index)] };
        SaveLoadResult broken = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.False(broken.Succeeded);
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TwoRunsWithAMilitiaGiveTheSameHashes()
    {
        Simulation a = Run();
        Simulation b = Run();
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
        Assert.Contains(a.World!.CombatEvents, e => e.Kind == CombatEventKind.MilitiaChanged);

        static Simulation Run()
        {
            (Simulation sim, _) = NewTown(villagers: 10, guards: 2);
            ForceRaid(sim, 150);
            sim.Enqueue(new CallMilitiaCommand(true));
            sim.Step(4000);
            return sim;
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-09")]
    public void AMemberFollowsTheHeroButNeverJoinsTheOwnRaid()
    {
        (Simulation sim, _) = NewTown(villagers: 10);
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        EntityId member = Militia(sim).Members[0];
        sim.Enqueue(new CommandFollowCommand(new UnitSelection([member])));
        sim.Step();
        Assert.Equal(CombatOrderKind.Follow, sim.World!.CombatOrders.Get(member).Kind);
        Assert.Equal(0, PlayerRaidRules.CountFollowers(sim, sim.World));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void ThePriceCountsTheAnnouncedRaidAndItsWayHere()
    {
        (Simulation sim, _) = NewTown(villagers: 10, guards: 2);
        PartyRecord party = ForceRaid(sim, 150);
        StepUntil(sim, PartyState.Marching);
        CombatTestWorld.StepUntil(sim, () => sim.Tick >= Party(sim).WarnTick, 20_000);
        MilitiaQuote quote = AlarmRules.QuoteMilitia(sim);
        party = Party(sim);
        long expected = Math.Min(Rules.DurationTicks, party.ArriveTick - sim.Tick + Rules.FightTicks + sim.Content.Combat.AlarmQuietTicks);
        Assert.Equal(expected, quote.ReturnTicks);
        Assert.Equal(party.Composition.Sum(c => c.Count), quote.Raiders);
    }
}
