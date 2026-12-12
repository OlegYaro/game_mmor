using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The fight (slice C2, ADR 0014 b): the damage formula, weapon tiers, melee and shooting, death of residents and enemies,
/// the downed hero, healing, garrisons, determinism and saves in the middle of a fight.
/// </summary>
public sealed class CombatTests
{
    private static CombatBalanceDef Balance => SimTestData.Real.Combat;

    [Theory]
    [Trait("Req", "FR-WAR-01")]
    [InlineData(0, 0, 1000)]
    [InlineData(5, 3, 1100)]
    [InlineData(3, 5, 900)]
    [InlineData(10, 0, 1500)]
    [InlineData(0, 14, 300)] // 1000 - 700: exactly the floor
    [InlineData(0, 13, 350)]
    [InlineData(0, 30, 300)] // clamped
    [InlineData(40, 0, 3000)] // 1000 + 2000: exactly the ceiling
    [InlineData(39, 0, 2950)]
    [InlineData(100, 0, 3000)] // clamped
    public void TheMultiplierIsFiftyThousandthsPerPointBetween300And3000(int attack, int defense, int permille) =>
        Assert.Equal(permille, DamageFormula.MultiplierPermille(Balance, attack, defense));

    [Theory]
    [Trait("Req", "FR-WAR-01")]
    [InlineData(10, 0, 0, 10)]
    [InlineData(5, 1, 0, 5)] // 5 × 1050 / 1000 = 5.25 → 5
    [InlineData(7, 3, 0, 8)] // 7 × 1150 = 8.05 → 8
    [InlineData(9, 0, 1, 8)] // 9 × 950 = 8.55 → 8 (the fraction is dropped, not rounded)
    [InlineData(3, 0, 20, 1)] // 3 × 300 = 0.9 → at least 1
    [InlineData(1, 0, 50, 1)]
    [InlineData(0, 0, 0, 1)]
    [InlineData(10, 0, 20, 3)]
    [InlineData(10, 50, 0, 30)]
    public void DamageDropsTheFractionAndIsAtLeastOne(int roll, int attack, int defense, int damage) =>
        Assert.Equal(damage, DamageFormula.Damage(Balance, roll, attack, defense));

    [Fact]
    [Trait("Req", "NFR-04")]
    public void ARollStaysInItsRangeAndAlwaysDrawsOnce()
    {
        var rng = new Xoshiro256StarStar(7);
        var twin = new Xoshiro256StarStar(7);
        var seen = new HashSet<int>();
        for (int i = 0; i < 500; i++)
        {
            int roll = DamageFormula.Roll(rng, 5, 9);
            Assert.InRange(roll, 5, 9);
            seen.Add(roll);
            twin.NextUInt64();
        }

        Assert.Equal([5, 6, 7, 8, 9], seen.Order());
        Assert.Equal(4, DamageFormula.Roll(rng, 4, 4));
        twin.NextUInt64();
        Assert.Equal(twin.GetState(), rng.GetState());
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-NPC-09")]
    public void TheBestFinishedForgeGivesTheWeaponTier()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        EntityId guard = Soldier(sim, "guard", 1, 1);
        Assert.Equal(0, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));

        EntityId forge = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "forge");
        Building built = world.Buildings.Get(forge);

        // Wave 4 (ECO-039): above the base tier only with the smith at the forge.
        world.Buildings.Get(forge) = built with { Level = 3 };
        Assert.Equal(1, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        EntityId smith = JobTestWorld.SpawnIdle(sim, "blacksmith");
        Assert.Equal(BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new AssignResidentCommand(forge, smith)).Result);
        WeaponDef sword = sim.Content.Get<WeaponDef>(Id(sim, "weapon_sword"));
        UnitDef guardUnit = sim.Content.Get<UnitDef>(Id(sim, "unit_guard"));
        Resident resident = world.Residents.Get(guard);
        int skill = WeaponTiers.SkillOf(resident, ranged: false) / Balance.SkillDivisor;
        for (int level = 1; level <= 3; level++)
        {
            world.Buildings.Get(forge) = built with { Level = level };
            Assert.Equal(level, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
            FighterStats stats = WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), level);
            Assert.Equal((sword.Tiers[level].DamageMin, sword.Tiers[level].DamageMax), (stats.DamageMin, stats.DamageMax));
            Assert.Equal(guardUnit.Attack + sword.Tiers[level].AttackBonus + skill, stats.Attack);
            Assert.Equal(guardUnit.Defense, stats.Defense);
        }

        // An upgrade in progress counts with the level the forge had; one under construction or of another settlement not at all.
        world.Buildings.Get(forge) = built with { Level = 3, State = BuildingState.Upgrading };
        Assert.Equal(2, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        world.Buildings.Get(forge) = built with { State = BuildingState.Constructing };
        Assert.Equal(0, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        world.Buildings.Get(forge) = built with { Settlement = 2 };
        Assert.Equal(0, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        Assert.Equal(1, WeaponTiers.ForgeLevel(sim, 2));

        // Tier 0 without a forge; the hero's sword is always its own tier; the orcs fight at tier 0.
        FighterStats bare = WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0);
        Assert.Equal((sword.Tiers[0].DamageMin, sword.Tiers[0].DamageMax), (bare.DamageMin, bare.DamageMax));
        UnitDef heroUnit = sim.Content.Get<UnitDef>(Id(sim, "unit_hero"));
        Assert.Equal(heroUnit.WeaponTier, WeaponTiers.TierOf(heroUnit, FactionIds.Player, 3));
        Assert.Equal(0, WeaponTiers.TierOf(guardUnit, Orc, 3));
        FighterStats hero = WeaponTiers.StatsOf(sim, world.HeroEntity, CombatantOf(sim, world.HeroEntity), 3);
        Hero h = world.Heroes.Get(world.HeroEntity);
        Assert.Equal((heroUnit.Attack + h.Attack + sword.Tiers[1].AttackBonus, heroUnit.Defense + h.Defense), (hero.Attack, hero.Defense));
        Assert.Equal(sword.Tiers[1].DamageMin, hero.DamageMin);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void TheFightingSkillAddsToTheAttackByItsDivisor()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        EntityId guard = Soldier(sim, "guard", 1, 1);
        EntityId archer = Soldier(sim, "archer", 2, 1);
        int[] skills = new int[SkillSet.Count];
        skills[SkillNames.All.ToList().IndexOf("melee")] = 14;
        skills[SkillNames.All.ToList().IndexOf("shooting")] = 9;
        world.Residents.Get(guard) = world.Residents.Get(guard) with { Skills = SkillSet.From(skills) };
        world.Residents.Get(archer) = world.Residents.Get(archer) with { Skills = SkillSet.From(skills) };

        int divisor = sim.Content.Combat.SkillDivisor; // 25.10.2026: 1, a point of skill is a point of Attack
        Assert.Equal(UnitAttack(sim, "unit_guard") + 0 + (14 / divisor), WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0).Attack);
        Assert.Equal(UnitAttack(sim, "unit_archer") + 0 + (9 / divisor), WeaponTiers.StatsOf(sim, archer, CombatantOf(sim, archer), 0).Attack);
        Assert.Equal(10, WeaponTiers.StatsOf(sim, archer, CombatantOf(sim, archer), 0).Range);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-NPC-09")]
    public void AMeleeDuelGoesOnUntilOneOfThemDies()
    {
        (Simulation sim, EntityId guard, EntityId orc) = Duel();
        GameWorld world = sim.World!;
        int guardHp = CombatantOf(sim, guard).Hp;
        int orcHp = CombatantOf(sim, orc).Hp;
        var blows = new List<long>();
        StepUntil(sim, () =>
        {
            if (world.Combatants.TryGet(orc, out Combatant o) && o.Hp < orcHp)
            {
                blows.Add(sim.Tick);
                orcHp = o.Hp;
            }

            return !CombatRules.IsAlive(sim, guard) || !CombatRules.IsAlive(sim, orc);
        }, 3000);
        sim.Step(); // the dead are removed after the system

        bool guardDied = !sim.Entities.IsAlive(guard);
        Assert.NotEqual(guardDied, !sim.Entities.IsAlive(orc));
        CombatEvent death = world.CombatEvents.Single(e => e.Kind is CombatEventKind.ResidentKilled or CombatEventKind.EnemyKilled);
        Assert.Equal(guardDied ? (guard, orc) : (orc, guard), (death.Subject, death.Other));
        Assert.True(blows.Count >= 2);
        Assert.All(blows.Zip(blows.Skip(1)), pair => Assert.True(pair.Second - pair.First >= sim.Content.Get<UnitDef>(Id(sim, "unit_guard")).CooldownTicks));
        Assert.True(guardDied || CombatantOf(sim, guard).Hp < guardHp);
        if (guardDied)
        {
            Assert.False(world.Residents.Has(guard));
            Assert.Contains(world.ResidentEvents, e => e.Kind == ResidentEventKind.Killed && e.Resident == guard);
        }
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TwoDuelsOfTheSameSeedEndTheSame()
    {
        (Simulation a, _, _) = Duel();
        (Simulation b, _, _) = Duel();
        a.Step(600);
        b.Step(600);
        Assert.Equal(a.ComputeHashes().Entries, b.ComputeHashes().Entries);
        Assert.NotEqual(new RngStreams(a.Seed).GetStates()[(int)RngStreamId.Combat], a.Rng.GetStates()[(int)RngStreamId.Combat]);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void AnArrowFliesOneTickPerTileAndHitsOnArrival()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        (int gx, int gy) = PassableAt(sim, x, y, 2);
        EntityId guard = Soldier(sim, "guard", gx, gy);
        (int ax, int ay) = PassableAt(sim, gx, gy, 6);
        EntityId archer = Spawn(sim, "orc_archer", Orc, ax, ay);
        StepUntil(sim, () => world.Combat.Projectiles.Count > 0, 50);
        Projectile arrow = world.Combat.Projectiles[0];
        int distance = AgentMovement.Distance(gx, gy, ax, ay);
        (int sx, int sy) = TileOf(sim, archer);
        (int tx, int ty) = TileOf(sim, guard);
        Assert.Equal(sim.Tick + AgentMovement.Distance(sx, sy, tx, ty), arrow.ImpactTick);
        Assert.Equal((archer, guard), (arrow.Shooter, arrow.Target));
        Assert.True(distance <= 6);

        int hp = CombatantOf(sim, guard).Hp;
        sim.Step((int)(arrow.ImpactTick - sim.Tick - 1));
        Assert.Equal(hp, CombatantOf(sim, guard).Hp);
        Assert.Contains(world.Combat.Projectiles, p => p.Id == arrow.Id);
        sim.Step();
        Assert.DoesNotContain(world.Combat.Projectiles, p => p.Id == arrow.Id);
        Assert.True(CombatantOf(sim, guard).Hp < hp);
        Assert.Equal(sim.Tick, CombatantOf(sim, guard).LastDamageTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void AnArrowWhoseTargetDiedInFlightFallsWithoutARoll()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        (int gx, int gy) = PassableAt(sim, x, y, 2);
        EntityId guard = Soldier(sim, "guard", gx, gy);
        (int ax, int ay) = PassableAt(sim, gx, gy, 8);
        Spawn(sim, "orc_archer", Orc, ax, ay);
        StepUntil(sim, () => world.Combat.Projectiles.Count > 0, 50);
        Projectile arrow = world.Combat.Projectiles[0];
        Assert.True(arrow.ImpactTick > sim.Tick + 1);

        Assert.Equal(UnitHp(sim, "unit_guard"), CombatRules.Damage(sim, guard, 1000, EntityId.None));
        Xoshiro256State before = sim.Rng[RngStreamId.Combat].GetState();
        sim.Step((int)(arrow.ImpactTick - sim.Tick));
        Assert.DoesNotContain(world.Combat.Projectiles, p => p.Id == arrow.Id);
        Assert.Equal(before, sim.Rng[RngStreamId.Combat].GetState());
        Assert.False(sim.Entities.IsAlive(guard));
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "NFR-02")]
    public void NoMoreThan256ProjectilesFlyAndAShooterWaitsForRoom()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        (int gx, int gy) = PassableAt(sim, x, y, 2);
        EntityId guard = Soldier(sim, "guard", gx, gy);
        (int ax, int ay) = PassableAt(sim, gx, gy, 5);
        EntityId archer = Spawn(sim, "orc_archer", Orc, ax, ay);
        int max = Balance.MaxProjectiles;
        Assert.Equal(256, max);
        for (int i = 0; i < max; i++)
        {
            world.Combat.ProjectilesList.Add(new Projectile(i + 1, archer, guard, 0, sim.Tick + 10_000, 0, 1, 1));
        }

        world.Combat.NextProjectileId = max + 1;
        sim.Step(20);
        Assert.Equal(max, world.Combat.Projectiles.Count);
        Assert.Equal(0, CombatantOf(sim, archer).Cooldown); // ready, waiting for room
        Assert.Equal(guard, CombatantOf(sim, archer).Target);

        world.Combat.ProjectilesList.RemoveAt(max - 1);
        sim.Step();
        Assert.Equal(max, world.Combat.Projectiles.Count);
        Assert.Equal(max + 1, world.Combat.Projectiles[^1].Id);
        Assert.Equal(sim.Content.Get<UnitDef>(Id(sim, "orc_archer")).CooldownTicks, CombatantOf(sim, archer).Cooldown);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-01")]
    public void ADeadResidentFreesItsHomeItsCrewItsReservationsAndItsJob()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        EntityId house = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "house");
        EntityId worker = JobTestWorld.Spawn(sim, "lumberjack");
        EntityId[] others = [JobTestWorld.SpawnIdle(sim, "farmer"), JobTestWorld.SpawnIdle(sim, "farmer"), JobTestWorld.SpawnIdle(sim, "farmer")];
        Village(sim);
        EntityId barracks = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "barracks");
        CombatTestWorld.Arm(sim, 10); // a guard is recruited with a sword (24.10.2026)
        Assert.Equal(BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        EntityId soldier = WorkCrews.Of(world, barracks)[0];
        StepUntil(sim, () => world.Jobs.Get(worker).Kind != JobKind.None && world.Reservations.HeldBy(worker).Any(), 2000);
        Assert.Equal(house, world.Residents.Get(worker).Home);

        sim.Enqueue(new DevKillCommand(worker));
        sim.Enqueue(new DevKillCommand(soldier));
        sim.Step();
        Assert.False(sim.Entities.IsAlive(worker));
        Assert.False(sim.Entities.IsAlive(soldier));
        Assert.Empty(world.Reservations.HeldBy(worker));
        Assert.Empty(WorkCrews.Of(world, barracks));
        Assert.Equal(Housing.CountOccupants(world, house), others.Count(o => world.Residents.TryGet(o, out Resident r) && r.Home == house));
        Assert.Equal(2, world.CombatEvents.Count(e => e.Kind == CombatEventKind.ResidentKilled));
        Assert.Equal(others.Length + 1 - (others.Contains(soldier) ? 1 : 0), world.Residents.Count + 1);

        // The free place goes to a homeless resident.
        sim.Step(2);
        Assert.Equal(Math.Min(world.Residents.Count, Housing.CapacityOf(sim.Content, world.Buildings.Get(house))), Housing.CountOccupants(world, house));
    }

    [Fact]
    [Trait("Req", "FR-HERO-09")]
    public void TheDownedHeroLosesHalfItsStacksAndRisesAtTheCenterAfterSixHours()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        Inventory empty = Inventory.Create(sim.Content.Hero);
        world.Inventories.Get(hero) = empty;
        foreach ((string item, int count) in new[] { ("wood", 5), ("stone", 5), ("berries", 3), ("lumber", 2), ("ingot", 1) })
        {
            sim.Enqueue(new GiveItemCommand(item, count));
        }

        sim.Step();
        ItemSlot[] before = [.. world.Inventories.Get(hero).Backpack.Where(s => !s.IsEmpty)];
        Assert.Equal(5, before.Length);
        sim.Enqueue(new DevKillCommand(hero));
        sim.Step();
        long downTick = sim.Tick;

        Assert.Equal(HeroActivity.Downed, world.Heroes.Get(hero).Activity);
        Assert.False(CombatRules.IsAlive(sim, hero));
        Assert.Equal(CombatantConditions.Downed, CombatantOf(sim, hero).Flags & CombatantConditions.Downed);
        Assert.Equal(before.Take(3), world.Inventories.Get(hero).Backpack.Where(s => !s.IsEmpty));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.HeroDowned);

        // No orders while down; still there one tick before the time is up.
        (int hx, int hy) = TileOf(sim, hero);
        sim.Enqueue(new MoveHeroCommand(hx + 3, hy, false));
        sim.Step();
        Assert.False(world.Movers.Get(hero).IsMoving);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, downTick + Balance.HeroDownedTicks - 1);
        Assert.Equal(HeroActivity.Downed, world.Heroes.Get(hero).Activity);

        sim.Step();
        Assert.Equal(HeroActivity.Idle, world.Heroes.Get(hero).Activity);
        Assert.Equal(world.Heroes.Get(hero).Health, CombatantOf(sim, hero).Hp);
        Assert.True(CombatRules.IsAlive(sim, hero));
        int meeting = Arrivals.MeetingTiles(sim)[0];
        Assert.Equal((meeting % world.Size, meeting / world.Size), TileOf(sim, hero));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.HeroRevived);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void AFighterHealsAShareAnHourOnceTheHealDelayIsOver()
    {
        // A fighter of the player that is no resident (it never rests at a home or a barracks), hurt shortly before an hour.
        Simulation sim = NewSettlement();
        EntityId guard = Spawn(sim, "unit_guard", Core.Factions.FactionIds.Player, 1, 1);
        int hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        Assert.True(Balance.HealDelayTicks > 10 && Balance.HealDelayTicks < hour);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, (((sim.Tick / hour) + 2) * hour) - 10);
        Assert.Equal(20, CombatRules.Damage(sim, guard, 20, EntityId.None));
        long hurt = sim.Tick;
        int max = UnitHp(sim, "unit_guard");
        int perHour = max * Balance.HealPermillePerHour / 1000;
        Assert.False(CombatRules.IsResting(sim, guard, CombatantOf(sim, guard)));

        // The next hour comes before the heal delay is over: no healing yet.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, ((hurt / hour) + 1) * hour);
        Assert.Equal(max - 20, CombatantOf(sim, guard).Hp);
        long first = ((hurt + Balance.HealDelayTicks + hour - 1) / hour) * hour;
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, first - 1);
        Assert.Equal(max - 20, CombatantOf(sim, guard).Hp);
        sim.Step();
        Assert.Equal(max - 20 + perHour, CombatantOf(sim, guard).Hp);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, first + (hour * 10));
        Assert.Equal(max, CombatantOf(sim, guard).Hp);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-BUILD-04")]
    public void TheBarracksTakesSixSoldiersAndMakesThemGuards()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        List<EntityId> residents = [.. Enumerable.Range(0, 8).Select(_ => JobTestWorld.SpawnIdle(sim, "farmer"))];
        Village(sim);
        EntityId barracks = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "barracks");
        Assert.True(WorkCrews.TryGetGarrison(sim.Content, world.Buildings.Get(barracks), out DefId guard, out int slots));
        Assert.Equal((Id(sim, "guard"), 24), (guard, slots)); // 6 until step 4, wave 4.5 (A3-22, P-333)
        while (residents.Count < slots + 2)
        {
            residents.Add(JobTestWorld.SpawnIdle(sim, "farmer"));
        }

        int swords = slots + 4;
        CombatTestWorld.Arm(sim, swords); // a guard is recruited with a sword (24.10.2026)

        for (int i = 0; i < slots; i++)
        {
            BuildingEvent assigned = Core.Tests.Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1));
            Assert.Equal(BuildResult.Ok, assigned.Result);
        }

        Assert.Equal(BuildResult.SlotsFull, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, barracks);
        Assert.Equal(slots, crew.Count);
        Assert.All(crew, s => Assert.Equal(guard, world.Residents.Get(s).Profession));
        Assert.All(crew, s => Assert.Equal(Id(sim, "unit_guard"), CombatantOf(sim, s).Unit));
        Assert.All(residents.Except(crew), r => Assert.Equal(Id(sim, "unit_villager"), CombatantOf(sim, r).Unit));

        // The share of health is kept when the unit changes: a farmer at half health becomes a guard at half health. (A
        // guard is made only by recruiting, 24.10.2026; the profession is set straight here.)
        EntityId hurt = residents.Except(crew).First();
        CombatRules.Damage(sim, hurt, 20, EntityId.None);
        sim.Step();
        Assert.Equal(Id(sim, "farmer"), world.Residents.Get(hurt).Profession);
        ref Core.Residents.Resident made = ref world.Residents.Get(hurt);
        made = made with { Profession = guard };
        sim.Step();
        Assert.Equal(swords - slots, JobTestWorld.StoredEverywhere(sim, sim.Content.Combat.SoldierRules.WeaponFor("guard")!)); // one sword each, none back
        int share = (UnitHp(sim, "unit_villager") - 20) * UnitHp(sim, "unit_guard") / UnitHp(sim, "unit_villager");
        Assert.Equal((Id(sim, "unit_guard"), share), (CombatantOf(sim, hurt).Unit, CombatantOf(sim, hurt).Hp));

        // Each remembers that it was a farmer (24.10.2026). -1 is refused: soldiers are never disbanded (25.10.2026). The
        // crew survives a save.
        Assert.All(crew, s => Assert.Equal(Id(sim, "farmer"), world.Residents.Get(s).FormerProfession));
        Assert.Equal(BuildResult.NoDisband, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        Assert.Equal(slots, WorkCrews.Of(world, barracks).Count);
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(slots, WorkCrews.Of(loaded.Simulation!.World!, barracks).Count);
        sim.Step();
        Assert.Equal(slots, WorkCrews.Of(world, barracks).Count);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-NPC-09")]
    public void GuardsOfTheBarracksKillAnOrcAndVillagersFightOnlyWithinReach()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        EntityId[] villagers = [.. Enumerable.Range(0, 3).Select(_ => JobTestWorld.Spawn(sim, "farmer"))];
        _ = JobTestWorld.Spawn(sim, "lumberjack");
        Village(sim);
        EntityId barracks = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "barracks");
        CombatTestWorld.Arm(sim, 10); // a guard is recruited with a sword (24.10.2026)
        EntityId[] guards = [.. Enumerable.Range(0, 3).Select(_ => JobTestWorld.Spawn(sim, "farmer"))];
        for (int i = 0; i < guards.Length; i++)
        {
            Assert.Equal(BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        }

        (int mx, int my) = MeetingTile(sim);
        (int ox, int oy) = PassableAt(sim, mx, my, 7);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        IReadOnlyList<EntityId> garrison = WorkCrews.Of(world, barracks);
        StepUntil(sim, () =>
        {
            // 24.10.2026: a villager strikes with its club what stands next to it, it never goes after an enemy.
            foreach (EntityId v in villagers.Where(v => world.Combatants.Has(v) && sim.Positions.Has(CombatantOf(sim, v).Target)))
            {
                (int vx, int vy) = TileOf(sim, v);
                (int tx, int ty) = TileOf(sim, CombatantOf(sim, v).Target);
                Assert.True(Math.Max(Math.Abs(vx - tx), Math.Abs(vy - ty)) <= 1);
            }

            return !CombatRules.IsAlive(sim, orc);
        }, 3000);

        CombatEvent killed = world.CombatEvents.Single(e => e.Kind == CombatEventKind.EnemyKilled);
        Assert.Equal(orc, killed.Subject);
        Assert.Contains(killed.Other, garrison.Concat(villagers));
        Assert.Equal("orc_warrior", killed.Name);
        sim.Step();
        Assert.False(sim.Entities.IsAlive(orc));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfAFightContinuesLikeTheUninterruptedRun()
    {
        Simulation sim = Battle();
        Simulation twin = Battle();
        GameWorld world = sim.World!;
        StepUntil(sim, () => world.Combat.Projectiles.Count > 0 && world.Combatants.Values.ToArray().Any(c => c.Hp > 0 && c.Target != EntityId.None), 300);
        twin.Step((int)(sim.Tick - twin.Tick));
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(sim.ComputeHashes().Entries, copy.ComputeHashes().Entries);
        for (int i = 0; i < 400; i++)
        {
            twin.Step();
            copy.Step();
            Assert.Equal(twin.ComputeHashes().Entries, copy.ComputeHashes().Entries);
        }

        Assert.Contains(twin.World!.CombatEvents, e => e.Kind is CombatEventKind.EnemyKilled or CombatEventKind.ResidentKilled);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void APeacefulSettlementDrawsNothingFromTheCombatStream()
    {
        Simulation sim = NewSettlement();
        JobTestWorld.Spawn(sim, "guard");
        JobTestWorld.Spawn(sim, "farmer");
        Spawn(sim, "human_militia", FactionIds.TryOfRace(sim.Content, "human", out byte human) ? human : (byte)0, 2, 2);
        Xoshiro256State before = sim.Rng[RngStreamId.Combat].GetState();
        sim.Step(1000);
        Assert.Equal(before, sim.Rng[RngStreamId.Combat].GetState());
        Assert.All(sim.World!.Combatants.Values.ToArray(), c => Assert.Equal(EntityId.None, c.Target));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void OrdersMoveAndHoldAndAnAttackOrderTurnsIntoHoldWhenTheTargetDies()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        (int gx, int gy) = PassableAt(sim, x, y, 2);
        EntityId guard = Soldier(sim, "guard", gx, gy);
        (int mx, int my) = PassableAt(sim, gx, gy, 4);
        int goal = (my * world.Size) + mx;

        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Move, goal, EntityId.None, CombatStance.Hold, sim.Tick)));
        Assert.True(world.Movers.Get(guard).IsMoving);
        StepUntil(sim, () => !world.Movers.Get(guard).IsMoving, 200);
        sim.Step();
        Assert.Equal((mx, my), TileOf(sim, guard));
        Assert.Equal(CombatOrderKind.Hold, world.CombatOrders.Get(guard).Kind);
        sim.Step(30);
        Assert.Equal((mx, my), TileOf(sim, guard)); // the job board leaves it alone

        // Attack an orc far away: it walks there; once the orc is gone it holds where it stands.
        (int ox, int oy) = PassableAt(sim, mx, my, 9);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Attack, -1, orc, CombatStance.Aggressive, sim.Tick)));
        Assert.Equal(orc, CombatantOf(sim, guard).Target);
        sim.Step(3);
        CombatRules.Damage(sim, orc, 1000, guard);
        sim.Step(2);
        Assert.Equal(CombatOrderKind.Hold, world.CombatOrders.Get(guard).Kind);
        Assert.True(CombatRules.ClearOrder(sim, guard));
        Assert.False(CombatRules.ClearOrder(sim, guard));
        Assert.False(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, -1, EntityId.None, CombatStance.Hold, sim.Tick)));
        Assert.False(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Move, world.Size * world.Size, EntityId.None, CombatStance.Hold, sim.Tick)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-14")]
    public void ADefenderFightsWithinTheLeashOfItsPostAndWalksBack()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        (int px, int py) = PassableAt(sim, x, y, 2);
        EntityId guard = Soldier(sim, "guard", px, py);
        int post = (py * world.Size) + px;
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, post, EntityId.None, CombatStance.Defend, sim.Tick)));

        // A ram beyond the leash (but within the guard's sight) is left alone; it only breaks structures and never moves.
        int leash = Balance.LeashTiles;
        (int fx, int fy) = PassableAt(sim, px, py, leash + 3);
        EntityId ram = Spawn(sim, "orc_ram", Orc, fx, fy);
        Assert.True(leash + 3 <= WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0).SightTiles);
        sim.Step(20);
        Assert.Equal(EntityId.None, CombatantOf(sim, guard).Target);
        Assert.Equal(EntityId.None, CombatantOf(sim, ram).Target);
        Assert.Equal((fx, fy), TileOf(sim, ram));
        CombatRules.ClearOrder(sim, guard);
        sim.Step(10);
        Assert.Equal(ram, CombatantOf(sim, guard).Target); // without the order it chases what it sees
        CombatRules.Damage(sim, ram, 1000, EntityId.None);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, post, EntityId.None, CombatStance.Defend, sim.Tick)));
        sim.Step();

        // One within the leash is fought; after it the defender walks back to its post.
        (int nx, int ny) = PassableAt(sim, px, py, 4);
        EntityId near = Spawn(sim, "orc_warrior", Orc, nx, ny);
        world.Combatants.Get(near) = CombatantOf(sim, near) with { Hp = 3 };
        StepUntil(sim, () => !CombatRules.IsAlive(sim, near), 300);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EnemyKilled && e.Subject == near && e.Other == guard);
        StepUntil(sim, () => TileOf(sim, guard) == (px, py) && !world.Movers.Get(guard).IsMoving, 300);

        // A retreat order never picks a fight; an objective walks to its tile.
        (int ox, int oy) = PassableAt(sim, px, py, 3);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Retreat, (oy * world.Size) + ox, EntityId.None, CombatStance.Hold, sim.Tick)));
        EntityId third = Spawn(sim, "orc_warrior", Orc, nx, ny);
        sim.Step(5);
        Assert.Equal(EntityId.None, CombatantOf(sim, guard).Target);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick)));
        sim.Step(10);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Objective, post, EntityId.None, CombatStance.Aggressive, sim.Tick)));
        StepUntil(sim, () => !CombatRules.IsAlive(sim, third) || !CombatRules.IsAlive(sim, guard), 2000);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void SpawnChecksTheUnitTheFactionAndTheTile()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        Assert.Equal(EntityId.None, CombatRules.Spawn(sim, Id(sim, "unit_hero"), Orc, 0));
        Assert.Equal(EntityId.None, CombatRules.Spawn(sim, Id(sim, "wood"), Orc, 0));
        Assert.Equal(EntityId.None, CombatRules.Spawn(sim, Id(sim, "orc_warrior"), 9, 0));
        Assert.Equal(EntityId.None, CombatRules.Spawn(sim, Id(sim, "orc_warrior"), Orc, world.Size * world.Size));

        EntityId orc = CombatRules.Spawn(sim, Id(sim, "wolf_rider"), Orc, (3 * world.Size) + 4);
        Assert.Equal(Combatant.Fresh(Id(sim, "wolf_rider"), Orc, 90), CombatantOf(sim, orc));
        Assert.Equal((4, 3), TileOf(sim, orc));
        Assert.Equal(Mover.Idle, world.Movers.Get(orc));
        Assert.False(world.Revealers.Has(orc));
        Assert.Equal(Core.Pathfinding.PathSide.Ai, AgentMovement.SideOf(world, orc));
        Assert.Equal(sim.Content.Get<UnitDef>(Id(sim, "wolf_rider")).StepTicks, AgentMovement.StepTicksOf(sim, world, orc, 99));

        // The command picks the race that fields the unit and a passable tile nearby.
        Assert.Equal(Orc, CombatRules.DefaultFaction(sim.Content, "orc_archer"));
        Assert.Equal(FactionIds.Player, CombatRules.DefaultFaction(sim.Content, "unit_guard"));
        (int wx, int wy) = Core.Tests.Buildings.BuildingTestWorld.FindTile(sim, (x, y) => !world.Pathfinder.Grid.IsPassable(x, y)
            && world.Pathfinder.Grid.IsPassable(Math.Min(x + 1, world.Size - 1), y));
        int before = world.Combatants.Count;
        sim.Enqueue(new DevSpawnUnitCommand("orc_archer", string.Empty, wx, wy));
        sim.Enqueue(new DevSpawnUnitCommand("orc_archer", "elves", wx, wy));
        sim.Enqueue(new DevSpawnUnitCommand("unit_hero", "orc", wx, wy));
        sim.Step();
        Assert.Equal(before + 1, world.Combatants.Count);
        EntityId archer = world.Combatants.Entities[^1];
        Assert.Equal(Orc, CombatantOf(sim, archer).Faction);
        Assert.True(world.Pathfinder.Grid.IsPassable(TileOf(sim, archer).X, TileOf(sim, archer).Y));
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-02")]
    public void AnArcherAtItsPostShootsBeyondTheLeashWithinItsReach()
    {
        // M4 balance: the post's leash (6 tiles) must not shorten the bow (10), command-mode.md "в пределах дальности".
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        EntityId archer = Soldier(sim, "archer", x, y);
        Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Hold, (y * world.Size) + x, EntityId.None, CombatStance.Defend, sim.Tick)));
        int distance = Balance.LeashTiles + 2;
        Assert.InRange(distance, Balance.LeashTiles + 1, sim.Content.Get<UnitDef>(Id(sim, "unit_archer")).Range);
        (int ox, int oy) = PassableAt(sim, x, y, distance);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, (oy * world.Size) + ox, EntityId.None, CombatStance.Hold, sim.Tick)));

        StepUntil(sim, () => world.Combat.Projectiles.Any(p => p.Shooter == archer), 30);
        Assert.Equal((x, y), TileOf(sim, archer));
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-06")]
    public void AnArcherShootsAFighterInItsReachBeforeARamUnderItsRoof()
    {
        // Wave 5-F1 (М12): the wall's archers spent the siege on the ram at the gate, whose roof stops most arrows, while the raid's
        // archers shot them down. A ram is shot only when nothing else stands in reach.
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        EntityId archer = Soldier(sim, "archer", x, y);
        Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Hold, (y * world.Size) + x, EntityId.None, CombatStance.Hold, sim.Tick)));
        (int rx, int ry) = PassableAt(sim, x, y, 2);
        EntityId ram = Spawn(sim, "orc_ram", Orc, rx, ry);
        Assert.True(sim.Content.Get<UnitDef>(Id(sim, "orc_ram")).ArrowCoverPermille > 0);
        int distance = sim.Content.Get<UnitDef>(Id(sim, "unit_archer")).Range - 1;
        (int ox, int oy) = PassableAt(sim, x, y, distance);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, (oy * world.Size) + ox, EntityId.None, CombatStance.Hold, sim.Tick)));

        StepUntil(sim, () => world.Combat.Projectiles.Any(p => p.Shooter == archer), 30);
        Assert.All(world.Combat.Projectiles.Where(p => p.Shooter == archer), p => Assert.Equal(orc, p.Target));
        Assert.Equal(orc, CombatantOf(sim, archer).Target);

        // With the warrior gone the ram is what is left in reach: the archer shoots it.
        CombatRules.Damage(sim, orc, 1000, EntityId.None);
        StepUntil(sim, () => world.Combat.Projectiles.Any(p => p.Shooter == archer && p.Target == ram), 60);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-05")]
    public void ARaiderShooterOnItsWayShootsBeyondTheContactWithinItsReach()
    {
        // M4 balance: the objective's contact (4 tiles) must not shorten an orc bow (9): orc archers never shot at a wall.
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        EntityId dummy = SiegeTestWorld.Dummy(sim, x, y);
        int distance = Balance.ContactTiles + 3;
        Assert.InRange(distance, Balance.ContactTiles + 1, sim.Content.Get<UnitDef>(Id(sim, "orc_archer")).Range);
        (int ox, int oy) = PassableAt(sim, x, y, distance);
        EntityId orc = Spawn(sim, "orc_archer", Orc, ox, oy);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Objective, (oy * world.Size) + ox, EntityId.None, CombatStance.Aggressive, sim.Tick)));

        StepUntil(sim, () => world.Combat.Projectiles.Any(p => p.Shooter == orc && p.Target == dummy), 30);
    }

    // A guard and an orc warrior three tiles apart next to the center.
    private static (Simulation Sim, EntityId Guard, EntityId Orc) Duel()
    {
        Simulation sim = NewSettlement();
        (int x, int y) = MeetingTile(sim);
        (int gx, int gy) = PassableAt(sim, x, y, 2);
        EntityId guard = Soldier(sim, "guard", gx, gy);
        (int ox, int oy) = PassableAt(sim, gx, gy, 3);
        return (sim, guard, Spawn(sim, "orc_warrior", Orc, ox, oy));
    }

    // Two guards and an archer against two orc warriors and an orc archer.
    private static Simulation Battle()
    {
        Simulation sim = NewSettlement();
        (int x, int y) = MeetingTile(sim);
        (int gx, int gy) = PassableAt(sim, x, y, 2);
        Soldier(sim, "guard", gx, gy);
        Soldier(sim, "guard", gx, gy);
        Soldier(sim, "archer", gx, gy);
        (int ox, int oy) = PassableAt(sim, gx, gy, 6);
        Spawn(sim, "orc_warrior", Orc, ox, oy);
        Spawn(sim, "orc_warrior", Orc, ox, oy);
        Spawn(sim, "orc_archer", Orc, ox, oy);
        return sim;
    }
}
