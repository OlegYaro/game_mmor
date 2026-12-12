using Core.Army;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The levy of the countryside (concept rework step 4, wave 4.5, A3-22, owner's decision Р1 «армия через рекрутский набор», ADR 0043): Monday's
/// recruits by the hall, the camps and the allied villages, the pool's most, the training in the barracks (a place kept, the weapon taken), the
/// serviceman who is no resident (no house, no tax, outside the population), disbanding (Р1), the hash and the save.
/// </summary>
public sealed class LevyTests
{
    private static LevyDef Levy => SimTestData.Real.Combat.Levy!;

    private static string Sword => SimTestData.Real.Combat.SoldierRules.WeaponFor("guard")!;

    [Fact]
    [Trait("Req", "A3-22")]
    public void TheHallSendsItsRecruitsAWeekUpToThePoolsMost()
    {
        (Simulation sim, _) = Barracks();
        GameWorld world = sim.World!;
        int population = Construction.SettlementPopulation(sim);

        // The town hall I: its week's recruits, three weeks at most; nothing came yet.
        Assert.Equal(1, LevyRules.HallLevel(sim));
        LevyGain gain = LevyRules.WeeklyGain(sim);
        Assert.Equal((Levy.WeeklyByHall[0], 0, 0), (gain.FromHall, gain.FromCamps, gain.FromVillages));
        Assert.Equal(gain.Total * Levy.PoolMaxWeeks, LevyRules.PoolMax(sim));
        Assert.Equal(0, LevyRules.Pool(sim));
        Assert.True(world.Levy.IsDefault);

        // Every Monday: + a week, never above the most.
        for (int week = 1; week <= Levy.PoolMaxWeeks + 1; week++)
        {
            LevyRules.Intake(sim, world);
            Assert.Equal(Math.Min(week, Levy.PoolMaxWeeks) * gain.Total, LevyRules.Pool(sim));
        }

        Assert.Equal(Levy.PoolMaxWeeks * gain.Total, world.Levy.Arrived);
        Assert.Equal(population, Construction.SettlementPopulation(sim)); // recruits in the pool are nobody in the town

        // The next intake is a Monday at the morning hour, ahead.
        long next = LevyRules.NextIntakeTick(sim);
        Assert.True(next > sim.Tick);
        long day = sim.Calendar.At(next).Day;
        Assert.Equal(0, sim.Calendar.At(next).DayOfWeek);
        Assert.Equal(sim.Calendar.FirstTickOf(day, sim.Content.Time.MorningHour), next);
    }

    [Fact]
    [Trait("Req", "A3-22")]
    public void ACampfireSendsNobodyAndTheMondayTickFillsThePool()
    {
        // Without a town hall (a campfire) the countryside sends nobody.
        (Simulation camp, _) = JobTestWorld.NewSettlement();
        Assert.Equal((0, 0, 0), (LevyRules.HallLevel(camp), LevyRules.WeeklyGain(camp).Total, LevyRules.PoolMax(camp)));
        LevyRules.Intake(camp, camp.World!);
        Assert.True(camp.World!.Levy.IsDefault);

        // With a town hall the update fills the pool in the step that reaches Monday's morning tick, not before.
        (Simulation sim, _) = Barracks();
        long next = LevyRules.NextIntakeTick(sim);
        Residents.ResidentTestWorld.StepTo(sim, next - 1);
        Assert.Equal(0, LevyRules.Pool(sim));
        sim.Step();
        Assert.Equal(LevyRules.WeeklyGain(sim).Total, LevyRules.Pool(sim));
        Assert.True(LevyRules.NextIntakeTick(sim) > next);
    }

    [Fact]
    [Trait("Req", "A3-22")]
    public void TakenCampsAndAlliedVillagesSendMore()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 4);
        Buildings.BuildingTestWorld.Build(sim, "town_hall", minDistance: 4);
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        int village = RaidTestWorld.AddCamp(sim, RaidTestWorld.Human);
        Assert.Equal((0, 0), (LevyRules.WeeklyGain(sim).TakenCamps, LevyRules.WeeklyGain(sim).AllyVillages));

        // A subjugated camp: + its share.
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int at = settlements.FindIndex(s => s.Id == camp);
        settlements[at] = settlements[at] with { State = SettlementState.Subjugated, SubjugatedSinceTick = sim.Tick };
        Assert.Equal((1, Levy.PerTakenCamp), (LevyRules.WeeklyGain(sim).TakenCamps, LevyRules.WeeklyGain(sim).FromCamps));

        // The human village in alliance: + its share; below the alliance, nothing.
        int lift = sim.Content.Factions.AllianceMin - RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Human);
        sim.Enqueue(new DevRelationCommand("human", lift - 1));
        sim.Step();
        Assert.Equal(0, LevyRules.WeeklyGain(sim).AllyVillages);
        sim.Enqueue(new DevRelationCommand("human", 1));
        sim.Step();
        LevyGain gain = LevyRules.WeeklyGain(sim);
        Assert.Equal((1, Levy.PerAllyVillage), (gain.AllyVillages, gain.FromVillages));
        Assert.Equal(Levy.WeeklyByHall[0] + Levy.PerTakenCamp + Levy.PerAllyVillage, gain.Total);

        // A burnt village sends nobody.
        int v = settlements.FindIndex(s => s.Id == village);
        settlements[v] = settlements[v] with { State = SettlementState.Destroyed };
        Assert.Equal(0, LevyRules.WeeklyGain(sim).AllyVillages);
    }

    [Fact]
    [Trait("Req", "A3-22")]
    public void ARecruitTrainsInTheBarracksAndComesOutAServicemanWhoIsNoResident()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        int population = Construction.SettlementPopulation(sim);
        int homeless = Housing.CountHomeless(world);
        int residents = world.Residents.Count;

        // An empty pool refuses; an archer without a bow and a guard without a sword too.
        Assert.Equal(BuildResult.NoLevy, LevyRules.Check(sim, barracks, Levy.Profession));
        Assert.Equal(BuildResult.NoLevy, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, Levy.Profession)).Result);
        LevyRules.Intake(sim, world);
        Assert.Equal(BuildResult.NoWeapon, LevyRules.Check(sim, barracks, "guard"));
        Assert.Equal(BuildResult.NoBow, LevyRules.Check(sim, barracks, "archer"));
        Assert.Equal(BuildResult.NotAWorkplace, LevyRules.Check(sim, barracks, "farmer"));
        Assert.Equal(BuildResult.NotAWorkplace, LevyRules.Check(sim, world.HeroEntity, Levy.Profession));

        // A spearman needs no weapon; a guard takes the storage's sword at once. Both keep a place in the barracks.
        Arm(sim, 1);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, Levy.Profession)).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, "guard")).Result);
        Assert.Equal(0, JobTestWorld.StoredEverywhere(sim, Sword));
        Assert.Equal((LevyRules.WeeklyGain(sim).Total - 2, 2, 2), (LevyRules.Pool(sim), LevyRules.TrainingAt(sim, barracks), JobBoard.GarrisonCount(sim, barracks)));
        Assert.Equal(residents, world.Residents.Count);

        // A day later both come out: soldiers of the barracks' crew, no residents of the town.
        int ticks = JobTestWorld.StepUntil(sim, () => world.Levy.Trainees.Count == 0, (Levy.TrainDays * sim.Calendar.TicksPerDay) + 10);
        Assert.InRange(ticks, (Levy.TrainDays * sim.Calendar.TicksPerDay) - 10, (Levy.TrainDays * sim.Calendar.TicksPerDay) + 5);
        Assert.Equal((2, 2), (LevyRules.Servicemen(sim), world.Levy.Trained));
        EntityId[] servicemen = [.. world.Levy.Servicemen];
        Assert.All(servicemen, s => Assert.True(LevyRules.IsServiceman(sim, s)));
        Assert.Equal(new[] { Levy.Profession, "guard" }.Order(StringComparer.Ordinal), servicemen.Select(s => sim.Content.Get(world.Residents.Get(s).Profession).Id).Order(StringComparer.Ordinal));
        Assert.Contains(servicemen, s => CombatantOf(sim, s).Unit == Id(sim, "unit_levy"));
        Assert.All(servicemen, s => Assert.Contains(s, WorkCrews.Of(world, barracks)));
        Assert.All(servicemen, s => Assert.Equal((EntityId.None, barracks), (world.Residents.Get(s).Home, world.Residents.Get(s).HomeBarracks)));
        Assert.Equal(residents + 2, world.Residents.Count);
        Assert.Equal(population, Construction.SettlementPopulation(sim));
        Assert.Equal(homeless, Housing.CountHomeless(world));
        Assert.Equal(population, ResourceOverview.Capture(sim).Residents.Count);
        Assert.Equal(2, FoodSupply.Servicemen(world));
        Assert.True(FoodSupply.Soldiers(sim) >= 2); // they eat and are paid as soldiers
        Assert.All(servicemen, s => Assert.Contains(s, Core.Raids.CampaignRules.DefaultFighters(sim))); // and march on a campaign
        Assert.Contains(world.ResidentEvents, e => e.Kind == ResidentEventKind.Levied);

        // A few days on they still take no house and stay in the crew.
        sim.Step(2000);
        Assert.All(servicemen, s => Assert.Equal(EntityId.None, world.Residents.Get(s).Home));
        Assert.Equal(population, Construction.SettlementPopulation(sim));
    }

    [Fact]
    [Trait("Req", "A3-22")]
    public void ThePlacesOfTheBarracksAndTheAlarmBoundTheTraining()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        int slots = Construction.LevelOf(sim.Content, world.Buildings.Get(barracks)).Garrison!.Slots;
        world.Levy.Pool = slots + 5;
        for (int i = 0; i < slots; i++)
        {
            sim.Enqueue(new RecruitSoldierCommand(barracks, EntityId.None, Levy.Profession));
        }

        sim.Step();
        Assert.Equal(slots, LevyRules.TrainingAt(sim, barracks));
        Assert.Equal(BuildResult.SlotsFull, LevyRules.Check(sim, barracks, Levy.Profession));

        // The alarm stops the training orders.
        (Simulation other, EntityId second) = Barracks();
        other.World!.Levy.Pool = 3;
        other.Enqueue(new SetAlarmCommand(true));
        other.Step();
        Assert.Equal(BuildResult.RecruitInAlarm, Buildings.BuildingTestWorld.Order(other, new RecruitSoldierCommand(second, EntityId.None, Levy.Profession)).Result);
        Assert.Equal(3, LevyRules.Pool(other));
    }

    [Fact]
    [Trait("Req", "A3-22")]
    public void ARecruitWhoseBarracksIsGoneGoesBackIntoThePoolWithItsSword()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        LevyRules.Intake(sim, world);
        Arm(sim, 1);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, "guard")).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new DemolishBuildingCommand(barracks)).Result);
        JobTestWorld.StepUntil(sim, () => world.Levy.Trainees.Count == 0, (Levy.TrainDays * sim.Calendar.TicksPerDay) + 10);
        Assert.Equal((world.Levy.Arrived, 0, 0), (LevyRules.Pool(sim), LevyRules.Servicemen(sim), world.Levy.Trained)); // every recruit back in the pool
        Assert.Equal(1, JobTestWorld.StoredEverywhere(sim, Sword));
    }

    [Fact]
    [Trait("Req", "A3-22")]
    [Trait("Req", "FR-WAR-05")]
    public void DisbandingSendsAServicemanHomeAndAResidentBackToWork()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        LevyRules.Intake(sim, world);
        Arm(sim, 2);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, "guard")).Result);
        JobTestWorld.StepUntil(sim, () => world.Levy.Trainees.Count == 0, (Levy.TrainDays * sim.Calendar.TicksPerDay) + 10);
        EntityId serviceman = Assert.Single(world.Levy.Servicemen);
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, farmer, "guard")).Result);
        Assert.Equal(0, JobTestWorld.StoredEverywhere(sim, Sword));
        int pool = LevyRules.Pool(sim);

        // In the alarm the order is turned down whole.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        sim.Enqueue(UnitOrderCommand.Disband(new UnitSelection([serviceman, farmer])));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == CommandOrders.DisbandInAlarm);
        Assert.True(world.Residents.Has(serviceman));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();

        // The hero is no soldier; a fighter on the campaign stays.
        world.PartyMembers.Set(farmer, new PartyMember(FactionTable.FirstPartyId, PartyRole.Fighter));
        sim.Enqueue(UnitOrderCommand.Disband(new UnitSelection([world.HeroEntity, farmer])));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Reason == CommandOrders.NotASoldier && e.Subject == world.HeroEntity);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Reason == CommandOrders.InCampaign && e.Subject == farmer);
        Assert.Equal(Id(sim, "guard"), world.Residents.Get(farmer).Profession);
        world.PartyMembers.Remove(farmer);

        // Now both leave: the serviceman into the pool, the farmer back to the fields; both swords back to the storage.
        sim.Enqueue(UnitOrderCommand.Disband(new UnitSelection([serviceman, farmer])));
        sim.Step();
        Assert.False(sim.Entities.IsAlive(serviceman));
        Assert.Equal((pool + 1, 0, 2), (LevyRules.Pool(sim), LevyRules.Servicemen(sim), world.Levy.Disbanded));
        Resident back = world.Residents.Get(farmer);
        Assert.Equal((Id(sim, "farmer"), default, EntityId.None), (back.Profession, back.FormerProfession, back.HomeBarracks));
        Assert.DoesNotContain(farmer, WorkCrews.Of(world, barracks));
        Assert.Equal(2, JobTestWorld.StoredEverywhere(sim, Sword));
        Assert.Equal(2, world.ResidentEvents.Count(e => e.Kind == ResidentEventKind.Disbanded));
        sim.Step(5);
        Assert.Equal(Id(sim, "unit_villager"), CombatantOf(sim, farmer).Unit);
    }

    [Fact]
    [Trait("Req", "A3-22")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheLevyIsHashedAndSavedAndAResumedGameGoesOnAlike()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        Core.Determinism.SubsystemHashes before = sim.ComputeHashes();
        Assert.Null(world.Levy.Write(sim.Content, world.Residents));
        LevyRules.Intake(sim, world);
        Assert.NotEqual(before.Entries, sim.ComputeHashes().Entries);

        // One out of training, one still in it: the save keeps the pool, the trainee and the serviceman.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, Levy.Profession)).Result);
        JobTestWorld.StepUntil(sim, () => world.Levy.Trainees.Count == 0, (Levy.TrainDays * sim.Calendar.TicksPerDay) + 10);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, Levy.Profession)).Result);
        sim.Step(100);
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        LevyState saved = twin.World!.Levy;
        Assert.Equal((world.Levy.Pool, world.Levy.Arrived, world.Levy.Trained, 1, 1), (saved.Pool, saved.Arrived, saved.Trained, saved.Trainees.Count, saved.Servicemen.Count));
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
        sim.Step(sim.Calendar.TicksPerDay);
        twin.Step(sim.Calendar.TicksPerDay);
        Assert.Equal(2, LevyRules.Servicemen(twin));
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenLevyBlockIsRefused()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId farmer = world.Residents.Entities[0];
        EntityId hero = world.HeroEntity;
        Assert.Null(LevyState.Read(sim, null));
        Assert.NotNull(LevyState.Read(sim, new LevyDto(-1, 0, 0, 0, [], [])));
        Assert.NotNull(LevyState.Read(sim, new LevyDto(0, 0, 0, 0, [new LevyTraineeDto(barracks.Index, barracks.Generation, "farmer", 5)], [])));
        Assert.NotNull(LevyState.Read(sim, new LevyDto(0, 0, 0, 0, [new LevyTraineeDto(barracks.Index, barracks.Generation, Levy.Profession, -1)], [])));
        Assert.NotNull(LevyState.Read(sim, new LevyDto(0, 0, 0, 0, [], [[farmer.Index]])));
        Assert.NotNull(LevyState.Read(sim, new LevyDto(0, 0, 0, 0, [], [[farmer.Index, farmer.Generation]]))); // a farmer is no soldier
        Assert.NotNull(LevyState.Read(sim, new LevyDto(0, 0, 0, 0, [], [[hero.Index, hero.Generation]])));
        Assert.True(world.Levy.IsDefault);
        Assert.Null(LevyState.Read(sim, new LevyDto(4, 4, 0, 0, [new LevyTraineeDto(barracks.Index, barracks.Generation, Levy.Profession, 5)], [])));
        Assert.Equal((4, 1), (world.Levy.Pool, world.Levy.Trainees.Count));
    }

    [Fact]
    [Trait("Req", "A3-22")]
    public void TheLevyDataIsChecked()
    {
        Assert.Empty(Levy.CheckConsistency());
        Assert.NotEmpty((Levy with { WeeklyByHall = [] }).CheckConsistency());
        Assert.NotEmpty((Levy with { WeeklyByHall = [12, 6] }).CheckConsistency());
        Assert.NotEmpty((Levy with { WeeklyByHall = [-1] }).CheckConsistency());
        Assert.Equal("levy", Levy.Profession);
        Assert.Null(SimTestData.Real.Combat.SoldierRules.WeaponFor(Levy.Profession));
        Assert.Equal(Levy.Profession, SimTestData.Real.UnitOfProfession(Levy.Profession)!.Profession);
        Assert.All(SimTestData.Real.Buildings.Single(b => b.Id == "barracks").Levels, l => Assert.True(l.Garrison!.Takes(Levy.Profession)));
        Assert.Equal("no_levy", Construction.NameOf(BuildResult.NoLevy));
    }

    // A village with food for days and a finished barracks.
    private static (Simulation Sim, EntityId Barracks) Barracks()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        Village(sim);
        return (sim, Buildings.BuildingTestWorld.Build(sim, "barracks"));
    }
}
