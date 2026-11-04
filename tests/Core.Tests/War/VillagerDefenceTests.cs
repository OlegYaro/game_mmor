using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Everyone fights, but only soldiers fight well (24.10.2026): villagers strike with a club what comes within reach and never
/// chase, the alarm still hides them unless everyone is called to arms; wounds heal within hours, twice as fast at rest.
/// </summary>
public sealed class VillagerDefenceTests
{
    private static CombatBalanceDef Balance => SimTestData.Real.Combat;

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-01")]
    public void AVillagerFightsWithAClubWithoutAForgeBonusAndIsWeakerThanAGuard()
    {
        Simulation sim = NewSettlement();
        EntityId villager = Soldier(sim, "farmer", 1, 1);
        EntityId guard = Soldier(sim, "guard", 2, 1);
        Resident v = sim.World!.Residents.Get(villager);
        Resident g = sim.World.Residents.Get(guard);
        WeaponDef club = sim.Content.Get<WeaponDef>(Id(sim, "weapon_club"));
        UnitDef orc = sim.Content.Get<UnitDef>(Id(sim, "orc_warrior"));
        for (int forge = 0; forge <= WeaponTiers.MaxTier; forge++)
        {
            FighterStats stats = WeaponTiers.StatsOf(sim, villager, CombatantOf(sim, villager), forge);
            Assert.Equal((club.Tiers[0].DamageMin, club.Tiers[0].DamageMax, 1), (stats.DamageMin, stats.DamageMax, stats.Range)); // no forge bonus, no bow
            Assert.Equal(0 + (WeaponTiers.SkillOf(v, ranged: false) / Balance.SkillDivisor), stats.Attack);
            FighterStats guardStats = WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), forge);

            // The mean damage of a blow against an orc warrior: the guard's is higher at every forge level.
            int villagerMean = MeanDamage(stats, orc.Defense);
            int guardMean = MeanDamage(guardStats, orc.Defense);
            Assert.True(guardMean > villagerMean, $"forge {forge}: guard {guardMean} vs villager {villagerMean}");
        }

        Assert.Equal(2 + (WeaponTiers.SkillOf(g, ranged: false) / Balance.SkillDivisor), WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0).Attack);
        Assert.Equal((2, 3), (club.Tiers[0].DamageMin, club.Tiers[0].DamageMax));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void AVillagerStrikesWhatComesWithinReachButNeverChases()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        (int mx, int my) = MeetingTile(sim);
        EntityId villager = JobTestWorld.SpawnIdle(sim, "farmer");
        Put(sim, villager, mx, my);

        // An orc archer shoots it from afar: it is hit, but it does not go after the archer.
        (int ax, int ay) = PassableAt(sim, mx, my, 6);
        EntityId archer = Spawn(sim, "orc_archer", Orc, ax, ay);
        int hp = CombatantOf(sim, villager).Hp;
        StepUntil(sim, () => CombatantOf(sim, villager).Hp < hp, 300);
        for (int i = 0; i < 60; i++)
        {
            sim.Step();
            Assert.Equal((mx, my), TileOf(sim, villager));
            Assert.Equal(EntityId.None, CombatantOf(sim, villager).Target);
        }

        CombatRules.Damage(sim, archer, CombatantOf(sim, archer).Hp, EntityId.None);
        sim.Step();

        // An orc warrior next to it: it strikes back with its club.
        (int wx, int wy) = PassableAt(sim, mx, my, 1);
        EntityId warrior = Spawn(sim, "orc_warrior", Orc, wx, wy);
        int full = CombatantOf(sim, warrior).Hp;
        StepUntil(sim, () => !CombatRules.IsAlive(sim, villager) || CombatantOf(sim, warrior).Hp < full, 200);
        Assert.True(CombatantOf(sim, warrior).Hp < full);
    }

    [Fact]
    [Trait("Req", "FR-NPC-10")]
    [Trait("Req", "FR-WAR-02")]
    public void TheAlarmHidesVillagersButEveryoneToTheDefenceKeepsThemFighting()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        sim.Step(20);
        Assert.False(CommandOrders.IsCommandable(sim, farmer)); // a villager takes no orders in peace
        Assert.True(CommandOrders.IsCommandable(sim, guard));

        // The bell: the farmer hides, the guard defends.
        sim.Enqueue(new SetAlarmCommand(true));
        StepUntil(sim, () => world.Residents.Get(farmer).State == ResidentState.Sheltered, 2000);
        Assert.Equal(ResidentState.Defending, world.Residents.Get(guard).State);

        // Everyone to the defence: the farmer leaves the shelter for a post and takes orders.
        sim.Enqueue(new CallToArmsCommand(true));
        sim.Step();
        Assert.True(AlarmRules.IsCallToArms(sim));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CallToArmsChanged && e.Name == "on");
        StepUntil(sim, () => world.Residents.Get(farmer).State == ResidentState.Defending, 50);
        Assert.Equal(CombatantConditions.None, CombatantOf(sim, farmer).Flags & CombatantConditions.Sheltered);
        Assert.True(world.CombatOrders.TryGet(farmer, out CombatOrder post));
        Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend), (post.Kind, post.Stance));
        Assert.True(CommandOrders.IsCommandable(sim, farmer));

        // Back to the shelters while the alarm goes on.
        sim.Enqueue(new CallToArmsCommand(false));
        StepUntil(sim, () => world.Residents.Get(farmer).State == ResidentState.Sheltered, 2000);
        Assert.True(AlarmRules.IsOn(sim));
        Assert.False(world.CombatOrders.Has(farmer));

        // Called to arms again, then the bell calls the alarm off: everyone to the defence ends with it.
        sim.Enqueue(new CallToArmsCommand(true));
        sim.Step(5);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.False(AlarmRules.IsCallToArms(sim));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CallToArmsChanged && e.Name == "off" && e.Reason == "alarm_off");
        Assert.NotEqual(ResidentState.Defending, world.Residents.Get(farmer).State);

        // With the alarm off, a call to arms raises it.
        sim.Enqueue(new CallToArmsCommand(true));
        sim.Step();
        Assert.True(AlarmRules.IsOn(sim) && AlarmRules.IsCallToArms(sim));
        Assert.Equal(AlarmReason.Manual, world.Combat.Alarm.Reason);
    }

    [Fact]
    [Trait("Req", "FR-NPC-10")]
    [Trait("Req", "FR-WAR-02")]
    public void AVillagerOrderedDuringACallToArmsIsReleasedWhenTheAlarmEnds()
    {
        // Correctness audit C-3: a villager the player ordered while everyone was called to arms kept the order for ever.
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        sim.Step(20);
        sim.Enqueue(new CallToArmsCommand(true));
        StepUntil(sim, () => world.Residents.Get(farmer).State == ResidentState.Defending, 200);

        // The player's own order to both (ByPlayer).
        sim.Enqueue(new CommandHoldCommand(new UnitSelection([farmer, guard])));
        sim.Step();
        Assert.True(world.CombatOrders.TryGet(farmer, out CombatOrder order) && order.ByPlayer);
        Assert.True(world.CombatOrders.TryGet(guard, out CombatOrder guardOrder) && guardOrder.ByPlayer);

        // While the alarm lasts, release works for the villager (it takes an alarm post again, not the player's order).
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([farmer])));
        sim.Step();
        Assert.False(world.CombatOrders.TryGet(farmer, out CombatOrder released) && released.ByPlayer);
        sim.Enqueue(new CommandHoldCommand(new UnitSelection([farmer])));
        sim.Step();
        Assert.True(world.CombatOrders.TryGet(farmer, out CombatOrder again) && again.ByPlayer);

        // The bell ends the alarm: the villager loses the order and goes back to work; the soldier's post stays (P-81).
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.False(world.CombatOrders.Has(farmer));
        Assert.True(world.CombatOrders.Has(guard));
        StepUntil(sim, () => world.Residents.Get(farmer).State is not (ResidentState.Idle or ResidentState.Defending), 2000);
    }

    [Fact]
    [Trait("Req", "FR-NPC-10")]
    public void AVillagerStuckWithAnOrderFromAnOldSaveCanBeReleased()
    {
        // A save written before the fix may hold a villager with the player's order after the alarm: release must take it.
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        sim.Step(20);
        Position p = sim.Positions.Get(farmer);
        CombatRules.SetOrder(sim, farmer, new CombatOrder(CombatOrderKind.Hold, (p.TileY * world.Size) + p.TileX, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true));
        Assert.False(AlarmRules.IsOn(sim));
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([farmer])));
        sim.Step();
        Assert.False(world.CombatOrders.Has(farmer));
        Assert.False(CommandOrders.IsCommandable(sim, farmer)); // still takes no new orders in peace
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-NPC-09")]
    public void AWoundedVillagerHealsWithinHoursAndTwiceAsFastInAShelter()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        int hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        Assert.True(Balance.RestHealPermille == 2000 && Balance.HealDelayTicks < hour);

        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        int max = UnitHp(sim, "unit_villager");
        int plain = max * Balance.HealPermillePerHour / 1000;
        Assert.Equal((40, 4), (max, plain)); // wave 4: an eighth an hour (120 ‰): from 10 to full in about four hours of rest — a healer speeds it up

        // In the shelter: twice as fast.
        sim.Enqueue(new SetAlarmCommand(true));
        StepUntil(sim, () => world.Residents.Get(farmer).State == ResidentState.Sheltered, 2000);
        Assert.True(CombatRules.IsResting(sim, farmer, CombatantOf(sim, farmer)));
        CombatRules.Damage(sim, farmer, 30, EntityId.None);
        long hurt = sim.Tick;
        long healAt = ((hurt + Balance.HealDelayTicks + hour - 1) / hour) * hour;
        Residents.ResidentTestWorld.StepTo(sim, healAt - 1);
        Assert.Equal(10, CombatantOf(sim, farmer).Hp);
        sim.Step();
        Assert.Equal(10 + (2 * plain), CombatantOf(sim, farmer).Hp);
        Assert.Equal(2 * plain, CombatRules.HealPerHour(sim, farmer, CombatantOf(sim, farmer), max));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void AResidentRestsNearItsHomeOrItsBarracksAndNowhereElse()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        EntityId house = Buildings.BuildingTestWorld.Build(sim, "house");
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(house, world.Residents.Get(farmer).Home);
        Core.Buildings.Building home = world.Buildings.Get(house);

        Put(sim, farmer, home.X - Balance.RestRadiusTiles, home.Y);
        Assert.True(CombatRules.IsResting(sim, farmer, CombatantOf(sim, farmer)));
        Put(sim, farmer, home.X - Balance.RestRadiusTiles - 1, home.Y);
        Assert.False(CombatRules.IsResting(sim, farmer, CombatantOf(sim, farmer)));
        int max = UnitHp(sim, "unit_villager");
        Assert.Equal(max * Balance.HealPermillePerHour / 1000, CombatRules.HealPerHour(sim, farmer, CombatantOf(sim, farmer), max));

        // An enemy never rests (it has no home); the hero only in its shelter.
        EntityId orc = Spawn(sim, "orc_warrior", Orc, home.X - 1, home.Y);
        Assert.False(CombatRules.IsResting(sim, orc, CombatantOf(sim, orc)));
        Assert.False(CombatRules.IsResting(sim, world.HeroEntity, CombatantOf(sim, world.HeroEntity)));
    }

    // The mean of the integer damage over every roll of the weapon (no randomness: each roll counted once).
    private static int MeanDamage(FighterStats stats, int defense)
    {
        int total = 0;
        for (int roll = stats.DamageMin; roll <= stats.DamageMax; roll++)
        {
            total += DamageFormula.Damage(SimTestData.Real.Combat, roll, stats.Attack, defense) * 100;
        }

        return total / (stats.DamageMax - stats.DamageMin + 1);
    }
}
