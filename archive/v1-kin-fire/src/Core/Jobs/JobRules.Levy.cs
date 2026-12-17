using Core.Army;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The barracks' side of the levy (concept rework step 4, wave 4.5, A3-22, <see cref="LevyRules"/>): a recruit of the pool is trained in a barracks
/// (its place kept, its weapon taken at once) and comes out as a serviceman of the barracks' crew; a soldier is disbanded (owner's decision Р1:
/// the hire is reversible).
/// </summary>
internal static partial class JobRules
{
    /// <summary>
    /// Whether a recruit of the levy may start its training in barracks <paramref name="entity"/> as <paramref name="profession"/> now
    /// (<see cref="Sim.RecruitSoldierCommand"/> without a resident): <see cref="BuildResult.Ok"/>, or <see cref="BuildResult.NotAWorkplace"/> (no
    /// finished barracks of the player, no levy in the data, or the role is neither the levy's spearman nor a role of the storage's weapon),
    /// <see cref="BuildResult.SlotsFull"/> (its places, the recruits in training included), <see cref="BuildResult.RecruitInAlarm"/>,
    /// <see cref="BuildResult.NoLevy"/> (the pool is empty), <see cref="BuildResult.NoWeapon"/> or <see cref="BuildResult.NoBow"/>.
    /// </summary>
    internal static BuildResult LevyCheck(Simulation sim, GameWorld world, EntityId entity, string profession)
    {
        if (sim.Content.Combat.Levy is not { } levy || !world.Buildings.TryGet(entity, out Building building) || building.State == BuildingState.Constructing
            || !IsBarracks(sim, building) || Construction.LevelOf(sim.Content, building).Garrison is not { } garrison || !garrison.Takes(profession)
            || !sim.Content.TryGetId(profession, out DefId role)
            || (!string.Equals(profession, levy.Profession, StringComparison.Ordinal) && sim.Content.Combat.SoldierRules.WeaponFor(profession) is null))
        {
            return BuildResult.NotAWorkplace;
        }

        if (GarrisonCount(sim, world, entity, building) >= garrison.Slots)
        {
            return BuildResult.SlotsFull;
        }

        if (world.Combat.Alarm.On)
        {
            return BuildResult.RecruitInAlarm; // wave 2, BUG-2: nobody walks out of the barracks into the fight
        }

        if (world.Levy.Pool <= 0)
        {
            return BuildResult.NoLevy;
        }

        return string.Equals(profession, levy.Profession, StringComparison.Ordinal) || HasWeapon(sim, building, profession) ? BuildResult.Ok : NoWeaponFor(sim.Content, role);
    }

    /// <summary>
    /// A recruit of the pool starts its training in barracks <paramref name="entity"/> as <paramref name="profession"/> (the caller checked
    /// <see cref="LevyCheck"/>): a guard's sword or an archer's bow is taken out of the storage nearest to the barracks now; the recruit comes out
    /// <see cref="LevyDef.TrainDays"/> days later (<see cref="CompleteTraining"/>).
    /// </summary>
    internal static void StartTraining(Simulation sim, GameWorld world, EntityId entity, string profession)
    {
        LevyDef levy = sim.Content.Combat.Levy!;
        Building building = world.Buildings.Get(entity);
        sim.Content.TryGetId(profession, out DefId role);
        if (sim.Content.Combat.SoldierRules.WeaponFor(profession) is { } weaponId)
        {
            DefId weapon = ItemId(sim.Content, weaponId);
            EntityId store = Storages.FindNearestHolding(sim, building.X, building.Y, weapon, EntityId.None, StorageScope.Main, out _);
            int taken = Storages.Withdraw(sim, store, weapon, 1);
            world.Ledger.Add(LedgerFlow.Spent, weapon, taken);
        }

        world.Levy.Pool--;
        long ready = sim.Tick + ((long)levy.TrainDays * sim.Calendar.TicksPerDay);
        world.Levy.AddTrainee(new LevyTrainee(entity, role, ready));
        Log(sim, LogLevel.Info, $"A recruit of the levy trains in barracks {entity} as a {profession} until tick {ready}; {world.Levy.Pool} left in the pool");
    }

    /// <summary>
    /// <paramref name="trainee"/> (taken out of the training list) comes out of its barracks as a serviceman: on the nearest free ground next to
    /// the barracks, in its crew, the barracks its home. A barracks that is gone, unfinished or full (a lower level) sends the recruit back into
    /// the pool and its weapon back to the storage. Returns the serviceman, or <see cref="EntityId.None"/> when it went back.
    /// </summary>
    internal static EntityId CompleteTraining(Simulation sim, GameWorld world, LevyTrainee trainee, ulong roll)
    {
        EntityId barracks = trainee.Barracks;
        string profession = sim.Content.Get(trainee.Profession).Id;
        int tile = -1;
        if (world.Buildings.TryGet(barracks, out Building building) && building.State != BuildingState.Constructing && IsBarracks(sim, building)
            && Construction.LevelOf(sim.Content, building).Garrison is { } garrison && garrison.Takes(profession) && RosterCount(world, barracks) < garrison.Slots)
        {
            tile = Siege.SiegeWorks.GroundTileNear(sim, world, building);
        }

        if (tile < 0)
        {
            world.Levy.Pool++;
            ReturnWeapon(sim, world, profession, building.X, building.Y);
            Log(sim, LogLevel.Warning, $"A recruit of the levy finds no place at barracks {barracks} and goes back into the pool");
            return EntityId.None;
        }

        EntityId serviceman = ResidentRules.SpawnServiceman(sim, world, tile, trainee.Profession, roll);
        world.Levy.AddServiceman(serviceman);
        world.Levy.Trained++;
        ref Resident homed = ref world.Residents.Get(serviceman);
        homed = homed with { HomeBarracks = barracks };
        SetCrew(world, barracks, WorkCrews.Of(world, barracks).Append(serviceman));
        Wake(sim, world, serviceman);
        Log(sim, LogLevel.Info, $"{serviceman} comes out of barracks {barracks} as a serviceman ({profession})");
        return serviceman;
    }

    /// <summary>
    /// Disbands soldier <paramref name="entity"/> (<see cref="Combat.UnitOrder.Disband"/>, owner's decision Р1): its weapon goes back to the storage
    /// nearest to it (a spearman of the levy has none of the storage), it steps off a tower and leaves its garrison. A serviceman of the levy goes
    /// home into the pool (the entity is removed); a resident takes its former trade again (a newcomer's trade when it had none) and goes back
    /// to work.
    /// </summary>
    internal static void Disband(Simulation sim, GameWorld world, EntityId entity)
    {
        Resident resident = world.Residents.Get(entity);
        string profession = sim.Content.Get(resident.Profession).Id;
        Position at = sim.Positions.Get(entity);
        StepOffTower(sim, world, entity);
        ReturnWeapon(sim, world, profession, at.TileX, at.TileY);
        world.Levy.Disbanded++;
        if (world.Levy.IsServiceman(entity))
        {
            world.Levy.Pool++;
            ResidentRules.Dismiss(sim, world, entity);
            Log(sim, LogLevel.Info, $"Serviceman {entity} ({profession}) is disbanded and goes home into the levy's pool");
            return;
        }

        Unassign(sim, world, entity, "it is disbanded");
        DefId former = resident.FormerProfession != default ? resident.FormerProfession : Wants.ProfessionForNewcomer(sim);
        ChangeProfession(sim, world, entity, sim.Content.Get<ProfessionDef>(former));
        ref Resident changed = ref world.Residents.Get(entity);
        changed = changed with { HomeBarracks = EntityId.None };
        Wake(sim, world, entity);
        ResidentRules.ReportDisbanded(sim, world, entity);
        Log(sim, LogLevel.Info, $"Soldier {entity} ({profession}) is disbanded and goes back to work as a {sim.Content.Get(former).Id}");
    }

    /// <summary>
    /// Step 4, wave 4.17 (A3-29, <see cref="WoundedRules"/>): soldier <paramref name="soldier"/>, risen from its wounds, takes its place in its garrison
    /// <paramref name="barracks"/> again (the garrison kept it while it lay wounded): in the crew, the building its home barracks. True then; false
    /// when the building is gone, unfinished, takes no soldier of its trade any more or is full — it is a free soldier then, waiting at the center
    /// for a barracks to take it in again. Either way it wakes up for work.
    /// </summary>
    internal static bool Rejoin(Simulation sim, GameWorld world, EntityId soldier, EntityId barracks)
    {
        string profession = sim.Content.Get(world.Residents.Get(soldier).Profession).Id;
        bool joins = barracks != EntityId.None && world.Buildings.TryGet(barracks, out Building building) && building.State != BuildingState.Constructing
            && Construction.LevelOf(sim.Content, building).Garrison is { } garrison && garrison.Takes(profession)
            && GarrisonCount(sim, world, barracks, building) < garrison.Slots;
        if (joins)
        {
            ref Resident homed = ref world.Residents.Get(soldier);
            homed = homed with { HomeBarracks = barracks };
            SetCrew(world, barracks, WorkCrews.Of(world, barracks).Append(soldier));
        }

        Wake(sim, world, soldier);
        return joins;
    }

    // The weapon of `profession` (none for a role without one) goes into the main storage with room nearest to (x, y); without room it is lost.
    private static void ReturnWeapon(Simulation sim, GameWorld world, string profession, int x, int y)
    {
        if (sim.Content.Combat.SoldierRules.WeaponFor(profession) is not { } weaponId)
        {
            return;
        }

        DefId weapon = ItemId(sim.Content, weaponId);
        EntityId store = Storages.FindNearest(sim, x, y, weapon, EntityId.None, StorageScope.Main, out _);
        int put = store == EntityId.None ? 0 : Storages.Deposit(sim, store, weapon, 1);
        world.Ledger.Add(LedgerFlow.Refunded, weapon, put);
        world.Ledger.Add(LedgerFlow.Lost, weapon, 1 - put);
    }
}
