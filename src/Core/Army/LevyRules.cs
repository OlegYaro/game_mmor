using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Army;

/// <summary>
/// What the countryside sends a week (<see cref="LevyRules.WeeklyGain"/>): read-only numbers for the barracks' card and the tests.
/// </summary>
/// <param name="Hall">The level of the town hall (0: a campfire or no center).</param>
/// <param name="FromHall">Recruits for the hall (<see cref="LevyDef.WeeklyByHall"/>).</param>
/// <param name="TakenCamps">Camps the player holds.</param>
/// <param name="FromCamps">Recruits for them.</param>
/// <param name="AllyVillages">Villages of the good side in alliance with the player.</param>
/// <param name="FromVillages">Recruits for them.</param>
public readonly record struct LevyGain(int Hall, int FromHall, int TakenCamps, int FromCamps, int AllyVillages, int FromVillages)
{
    /// <summary>Recruits a week in all.</summary>
    public int Total => FromHall + FromCamps + FromVillages;
}

/// <summary>
/// The levy of the countryside (concept rework step 4, wave 4.5, A3-22, owner's decision Р1 «армия через рекрутский набор»; ADR 0043;
/// <c>combat.json levy</c>). The army grows out of the levy, not out of the town: the town stays at its hundred residents, the army grows to the
/// campaign's ceiling (Р12).
/// </summary>
/// <remarks>
/// <para><b>The pool.</b> On Monday at the morning hour (<see cref="TimeBalanceDef.MorningHour"/>) the countryside sends
/// <see cref="WeeklyGain"/> recruits into the pool, up to <see cref="PoolMax"/>; nothing without the section or a town hall.</para>
/// <para><b>The training.</b> <see cref="RecruitSoldierCommand"/> without a resident takes a recruit of the pool into a barracks
/// (<see cref="Jobs.JobRules.LevyCheck"/>): its place there is kept and a guard's sword or an archer's bow is taken at once; the levy's own spearman
/// (<see cref="LevyDef.Profession"/>) needs none. <see cref="LevyDef.TrainDays"/> days later it comes out as a serviceman.</para>
/// <para><b>The serviceman</b> is a soldier like a resident soldier — the same entity, crew, jobs, posts, campaign, squads and healing — but no
/// resident of the town (<see cref="LevyState"/>): it takes no house, pays no tax and counts neither in the residents' limit nor in the era's
/// population and the arrivals (<see cref="Construction.SettlementPopulation"/>); it eats from the storages and draws a soldier's pay. Its name
/// and skills are a hash of the seed and its number (no stream is drawn).</para>
/// <para><b>Disbanding</b> (<see cref="Combat.UnitOrder.Disband"/>): a serviceman goes home into the pool, a resident soldier back to its trade;
/// the weapon goes back to the storage. Never in the alarm, never on a campaign.</para>
/// </remarks>
public static class LevyRules
{
    /// <summary>Log category of the levy.</summary>
    public const string LogCategory = "levy";

    // The serviceman's name and skills (a new odd salt: no stream is drawn).
    private const ulong ServicemanSalt = 0x4C45_5659_5345_5257UL;

    /// <summary>True when the data has a levy (<see cref="CombatBalanceDef.Levy"/>).</summary>
    public static bool IsOn(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Combat.Levy is not null && sim.World is not null;
    }

    /// <summary>Recruits waiting in the pool now (0 without a world).</summary>
    public static int Pool(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Levy.Pool ?? 0;
    }

    /// <summary>The living servicemen (soldiers of the levy, no residents) now.</summary>
    public static int Servicemen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? world.Levy.CountLiving(world.Residents) : 0;
    }

    /// <summary>True when <paramref name="entity"/> is a living serviceman of the levy.</summary>
    public static bool IsServiceman(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Levy.IsServiceman(entity) && world.Residents.Has(entity);
    }

    /// <summary>The level of the town hall: the order of the center's era after the first era (0: a campfire, no center, or one being built).</summary>
    public static int HallLevel(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Math.Max(0, Construction.CenterEra(sim).Order - sim.Content.Eras[0].Order);
    }

    /// <summary>
    /// What the countryside sends next Monday (<see cref="LevyDef"/>): for the hall, for every camp the player holds (subjugated, standing) and for
    /// every village of the good side whose faction is in alliance with the player. All 0 without a levy.
    /// </summary>
    public static LevyGain WeeklyGain(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Combat.Levy is not { } levy || sim.World is not { } world)
        {
            return default;
        }

        int hall = HallLevel(sim);
        int fromHall = hall <= 0 || levy.WeeklyByHall.Count == 0 ? 0 : levy.WeeklyByHall[Math.Min(hall, levy.WeeklyByHall.Count) - 1];
        int camps = 0;
        int villages = 0;
        FactionBalanceDef balance = sim.Content.Factions;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.IsStand || s.State == SettlementState.Destroyed)
            {
                continue;
            }

            if (s.IsSubjugated)
            {
                camps++;
            }
            else if (string.Equals(FactionIds.RaceOf(sim.Content, s.Faction).Side, "good", StringComparison.Ordinal)
                && !FactionRules.IsHostile(sim, FactionIds.Player, s.Faction) && RelationRules.Get(sim, FactionIds.Player, s.Faction) >= balance.AllianceMin)
            {
                villages++;
            }
        }

        return new LevyGain(hall, fromHall, camps, camps * levy.PerTakenCamp, villages, villages * levy.PerAllyVillage);
    }

    /// <summary>The most the pool holds now: <see cref="LevyDef.PoolMaxWeeks"/> weeks of <see cref="WeeklyGain"/>.</summary>
    public static int PoolMax(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Combat.Levy is { } levy ? WeeklyGain(sim).Total * levy.PoolMaxWeeks : 0;
    }

    /// <summary>The tick of the next intake (Monday at the morning hour, today's if it is still ahead).</summary>
    public static long NextIntakeTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int week = sim.Content.Time.DaysPerWeek;
        long day = sim.Now.Day;
        long monday = day - sim.Now.DayOfWeek;
        long tick = sim.Calendar.FirstTickOf(monday, sim.Content.Time.MorningHour);
        return tick > sim.Tick ? tick : sim.Calendar.FirstTickOf(monday + week, sim.Content.Time.MorningHour);
    }

    /// <summary>
    /// Whether a recruit of the pool may start its training in barracks <paramref name="barracks"/> as <paramref name="profession"/> now
    /// (see <see cref="Jobs.JobRules.LevyCheck"/>); <see cref="BuildResult.NoWorld"/> without a world.
    /// </summary>
    public static BuildResult Check(Simulation sim, EntityId barracks, string profession)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(profession);
        return sim.World is { } world ? Jobs.JobRules.LevyCheck(sim, world, barracks, profession) : BuildResult.NoWorld;
    }

    /// <summary>
    /// Why <paramref name="unit"/> may not leave the army now (<see cref="Combat.UnitOrder.Disband"/>), or null: it is no soldier of the player
    /// (<see cref="Combat.CommandOrders.NotASoldier"/>: the hero, an engine, a militia villager, an ordinary resident) or it marches with the
    /// campaign or is mustered for it (<see cref="Combat.CommandOrders.InCampaign"/>). The alarm is the order's own check.
    /// </summary>
    public static string? WhyNotDisband(Simulation sim, EntityId unit)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Residents.TryGet(unit, out Residents.Resident resident)
            || !Jobs.WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) || Raids.AlarmRules.IsMilitia(world, unit))
        {
            return Combat.CommandOrders.NotASoldier;
        }

        return world.PartyMembers.Has(unit) || resident.State == Residents.ResidentState.Travelling ? Combat.CommandOrders.InCampaign : null;
    }

    /// <summary>Soldier <paramref name="unit"/> leaves the army (the caller checked <see cref="WhyNotDisband"/>; see <see cref="Jobs.JobRules.Disband"/>).</summary>
    internal static void Disband(Simulation sim, EntityId unit) => Jobs.JobRules.Disband(sim, sim.World!, unit);

    /// <summary>The recruits in training at <paramref name="barracks"/>.</summary>
    public static int TrainingAt(Simulation sim, EntityId barracks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Levy.TrainingAt(barracks) ?? 0;
    }

    /// <summary>
    /// Every tick after the residents: stale servicemen are dropped; on Monday's morning tick the countryside sends its recruits; the trainees
    /// ready now come out of their barracks, in the order they were taken.
    /// </summary>
    internal static void Update(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return;
        }

        if (world.Levy.Servicemen.Count > 0)
        {
            world.Levy.Prune(world.Residents);
        }

        if (sim.Content.Combat.Levy is null)
        {
            return;
        }

        if (sim.Now.DayOfWeek == 0 && sim.Tick == sim.Calendar.FirstTickOf(sim.Now.Day, sim.Content.Time.MorningHour))
        {
            Intake(sim, world);
        }

        if (world.Levy.Trainees.Count == 0)
        {
            return;
        }

        foreach (LevyTrainee trainee in world.Levy.TakeReady(sim.Tick))
        {
            Jobs.JobRules.CompleteTraining(sim, world, trainee, Roll(sim, world.Levy.Trained + world.Levy.Disbanded, trainee));
        }
    }

    /// <summary>Monday's recruits into the pool, up to its most (internal for the tests: the week is 63 000 ticks).</summary>
    internal static void Intake(Simulation sim, GameWorld world)
    {
        LevyGain gain = WeeklyGain(sim);
        int most = gain.Total * sim.Content.Combat.Levy!.PoolMaxWeeks;
        int added = Math.Max(0, Math.Min(gain.Total, most - world.Levy.Pool));
        if (added == 0)
        {
            return;
        }

        world.Levy.Pool += added;
        world.Levy.Arrived += added;
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{added} recruits came (hall {hall}: {fromHall}, camps {camps}, villages {villages}); the pool holds {pool} of {most}",
            LogField.Of("added", added), LogField.Of("hall", gain.Hall), LogField.Of("fromHall", gain.FromHall), LogField.Of("camps", gain.FromCamps),
            LogField.Of("villages", gain.FromVillages), LogField.Of("pool", world.Levy.Pool), LogField.Of("most", most));
    }

    // The serviceman's name and skills: a hash of the seed, the salt, its number among the levy's and the tick it is ready.
    private static ulong Roll(Simulation sim, int number, LevyTrainee trainee) =>
        SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(ServicemanSalt ^ ((ulong)(uint)number * SplitMix64.Gamma) ^ (ulong)trainee.ReadyTick));
}
