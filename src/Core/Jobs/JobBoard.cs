using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// Read-only rules of the job board for the game and the console (FR-NPC-06, ADR 0009): how a resident picks a job,
/// how fast it works. The rules that change the state are in <see cref="JobRules"/>.
/// </summary>
/// <remarks>
/// <para>Choice (dual utility): the resident goes through its priority tiers 1 to 4 strictly; inside a tier through the
/// job types in <see cref="JobKinds.TierOrder"/>; for one type the candidates are ranked by site priority (every site has
/// <see cref="DefaultSitePriority"/> until the player can change it), then by <see cref="Weight"/> (distance and skill),
/// then by id (tile index or entity index). The first type of the first tier that has a candidate whose targets can all be
/// reserved wins.</para>
/// <para>Game notes: a resident's job and load are its <see cref="ResidentJob"/> in <see cref="GameWorld.Jobs"/>, its
/// priorities <see cref="Resident.Priorities"/> (its profession's, step 2 wave 2.3в: no order changes them); the held targets
/// are <see cref="GameWorld.Reservations"/>.</para>
/// </remarks>
public static class JobBoard
{
    /// <summary>Site priority of every building and node (ADR 0009: 1–9, default 5); no order sets another one yet.</summary>
    public const int DefaultSitePriority = 5;

    /// <summary>Base work speed in thousandths: 1000 is the speed of the data's tick numbers.</summary>
    public const int BaseSpeedPermille = 1000;

    /// <summary>
    /// Work speed of <paramref name="resident"/> at <paramref name="kind"/> in thousandths: 1000 plus
    /// <see cref="EconomyBalanceDef.SkillSpeedPermillePerPoint"/> per point of the job's skill (<see cref="JobKinds.SkillOf"/>),
    /// times <see cref="EconomyBalanceDef.ShortageSlowdownPermille"/> / 1000 while the settlement is short of food. At
    /// least 1.
    /// </summary>
    public static int WorkSpeedPermille(Simulation sim, Resident resident, JobKind kind)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return SkillSpeedPermille(sim, resident, JobKinds.SkillOf(sim.Content, kind));
    }

    /// <summary>
    /// Work speed of <paramref name="resident"/> at work sped up by <paramref name="skill"/> (index in
    /// <see cref="SkillNames.All"/>, -1 for none), as <see cref="WorkSpeedPermille"/> computes it. A workshop cycle uses
    /// its recipe's skill (<see cref="RecipeDef.Skill"/>), not the craft profession's.
    /// </summary>
    public static int SkillSpeedPermille(Simulation sim, Resident resident, int skill)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EconomyBalanceDef economy = sim.Content.Economy;
        int speed = BaseSpeedPermille + (skill < 0 ? 0 : resident.Skills.Get(skill) * economy.SkillSpeedPermillePerPoint);
        if (sim.World is { DaysWithoutFood: > 0 })
        {
            speed = (int)((long)speed * economy.ShortageSlowdownPermille / BaseSpeedPermille);
        }

        // Wave 3 (К15): cold houses (no firewood in a firewood season) slow the work down too.
        int cold = Economy.Seasons.WorkPermille(sim);
        if (cold != BaseSpeedPermille)
        {
            speed = (int)((long)speed * cold / BaseSpeedPermille);
        }

        return Math.Max(1, speed);
    }

    /// <summary>
    /// The weight of a candidate inside its tier, type and site priority (lower is better): the ticks a resident needs to
    /// walk <paramref name="distance"/> tiles and do <paramref name="workTicks"/> of work at its speed (for a gathering
    /// job the hero's ticks per action: a resident swings as often as the hero). For one resident and one job type the
    /// work part is the same for every candidate, so the nearest wins; the skill enters through the speed.
    /// </summary>
    public static long Weight(Simulation sim, Resident resident, JobKind kind, int distance, int workTicks) =>
        Weight(sim, WorkSpeedPermille(sim, resident, kind), distance, workTicks);

    /// <summary>The weight of <see cref="Weight(Simulation, Resident, JobKind, int, int)"/> at a given work speed (thousandths, at least 1).</summary>
    public static long Weight(Simulation sim, int speedPermille, int distance, int workTicks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long walk = (long)distance * sim.Content.Economy.ResidentStepTicks * BaseSpeedPermille;
        long work = (long)workTicks * BaseSpeedPermille * BaseSpeedPermille / Math.Max(1, speedPermille);
        return walk + work;
    }

    /// <summary>
    /// Items one resident gathering action takes when the hero's rule yields <paramref name="heroYield"/>: the hero's
    /// yield times <see cref="EconomyBalanceDef.ResidentGatherYieldPermille"/> / 1000, rounded down, at least 1. The action
    /// takes the hero's ticks (at the resident's work speed), so residents swing like the hero but bring less.
    /// </summary>
    public static int ResidentGatherYield(Simulation sim, int heroYield)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Math.Max(1, (int)((long)heroYield * sim.Content.Economy.ResidentGatherYieldPermille / BaseSpeedPermille));
    }

    /// <summary>
    /// Ticks of one resident gathering action of <paramref name="def"/> at base speed (wave 3, ECO-018): the hero's ticks
    /// scaled so that the resident's rate is exactly the hero's × <see cref="EconomyBalanceDef.ResidentGatherYieldPermille"/>:
    /// where the yield rounds up to one item (berries: 1 × 200‰ = 0.2), the action takes five times the hero's; where it rounds
    /// down (5 × 250‰ = 1.25 → 1), a little less. Never below one tick.
    /// </summary>
    public static int ResidentGatherTicks(Simulation sim, GatherDef def)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        long scaled = (long)def.YieldPerAction * sim.Content.Economy.ResidentGatherYieldPermille;
        if (scaled <= 0)
        {
            return def.TicksPerAction;
        }

        long ticks = (long)def.TicksPerAction * ResidentGatherYield(sim, def.YieldPerAction) * BaseSpeedPermille / scaled;
        return (int)Math.Clamp(ticks, 1, int.MaxValue);
    }

    /// <summary>
    /// Why <paramref name="resident"/> stands idle (wave 1a, UI-016: the residents window, the resident's card and the <c>jobs</c>
    /// console command say it in words instead of "waiting for work"). With a load in hand: no storage it delivers to has room
    /// (<see cref="IdleCause.StoragesFull"/>; on an outpost's land <see cref="IdleCause.OutpostFull"/>, it waits for the haulers).
    /// With empty hands: a laborer without hands work, the stock limit of its trade reached, no room for what its work yields
    /// (step 2 wave 2.3г: the storages hold their capacity in units, so "no room" is the one storage reason left), no field, mine
    /// or workshop of its work, or every one full. <see cref="IdleCause.None"/> otherwise (gathering work, it has a job or a place,
    /// it arrives or leaves, it is no resident). Read-only.
    /// </summary>
    public static IdleReason IdleReasonOf(Simulation sim, Entities.EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Residents.TryGet(resident, out Resident who) || !world.Jobs.TryGet(resident, out ResidentJob job)
            || job.Kind != JobKind.None)
        {
            return default;
        }

        if (job.IsCarrying)
        {
            return JobRules.LoadReasonOf(sim, world, resident, who, job);
        }

        return who.State is ResidentState.Idle or ResidentState.Walking ? JobRules.IdleReasonOf(sim, world, resident, who) : default;
    }

    /// <summary>
    /// The resident "+" at <paramref name="building"/> would take now (wave 1b: a free laborer or a free resident of the
    /// building's own trade, never another trade's), or <see cref="Entities.EntityId.None"/> when "+" would be refused. Read-only.
    /// </summary>
    public static Entities.EntityId FreeWorkerFor(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return JobRules.FreeWorkerFor(sim, building);
    }

    /// <summary>
    /// The cycles of <paramref name="recipe"/> the hold of its product still wants (step 2 wave 2.3в: a workshop's only order): 0
    /// once the stock, the loads on their way counted, reached the hold ("hold 0" switches the workshop off); <see cref="int.MaxValue"/>
    /// for "no limit". Read-only.
    /// </summary>
    public static int CyclesWanted(Simulation sim, RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return WorkshopRules.CyclesWanted(sim, recipe);
    }

    /// <summary>
    /// The residents the player may pick for <paramref name="building"/> when no laborer is free (wave 1b, CTRL-026,
    /// <see cref="AssignResidentCommand"/>): trades that fit, then laborers, then trades that would change; idle before busy,
    /// outside a crew before inside one, the best at the work's skill (a workshop's recipe skill), the nearest, then by id.
    /// Read-only.
    /// </summary>
    public static IReadOnlyList<WorkerCandidate> Candidates(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return JobRules.Candidates(sim, building);
    }

    /// <summary>The job of <paramref name="resident"/>, or an idle job when it is not a resident.</summary>
    public static ResidentJob JobOf(GameWorld world, Entities.EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Jobs.TryGet(resident, out ResidentJob job) ? job : ResidentJob.Idle(0);
    }

    /// <summary>
    /// What soldier <paramref name="resident"/> does now (24.10.2026, for the residents window): drill, patrol, a post on a
    /// tower, the defence in an alarm, or nothing; <see cref="SoldierDuty.None"/> for anybody who is no soldier.
    /// </summary>
    public static SoldierDuty DutyOf(Simulation sim, Entities.EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? JobRules.DutyOf(sim, world, resident) : SoldierDuty.None;
    }

    /// <summary>
    /// Whether "+" without a choice (<see cref="Sim.AssignWorkerCommand"/> +1: a tower, the console) on garrison building
    /// <paramref name="building"/> would take somebody now: <see cref="Buildings.BuildResult.Ok"/>, or why not —
    /// <see cref="Buildings.BuildResult.NoWeapon"/> ("a sword is needed"), <see cref="Buildings.BuildResult.NoArcher"/> (a
    /// tower: no free archer and none in a barracks), <see cref="Buildings.BuildResult.NoFreeResident"/>,
    /// <see cref="Buildings.BuildResult.SlotsFull"/>, or <see cref="Buildings.BuildResult.NotAWorkplace"/> for a building
    /// without a garrison. Read-only (24.10.2026, P-64).
    /// </summary>
    public static Buildings.BuildResult RecruitCheck(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? JobRules.RecruitCheck(sim, world, building) : Buildings.BuildResult.NoWorld;
    }

    /// <summary>
    /// Whether <see cref="Sim.RecruitSoldierCommand"/> would recruit <paramref name="resident"/> as <paramref name="profession"/>
    /// into <paramref name="building"/> now (<see cref="Entities.EntityId.None"/>: only the building and the role — the
    /// slots and the weapon): <see cref="Buildings.BuildResult.Ok"/>, or <see cref="Buildings.BuildResult.NoWeapon"/> (no
    /// sword), <see cref="Buildings.BuildResult.NoBow"/>, <see cref="Buildings.BuildResult.SlotsFull"/>,
    /// <see cref="Buildings.BuildResult.NotRecruitable"/>, <see cref="Buildings.BuildResult.NotAWorkplace"/> (the garrison
    /// does not take that profession). Read-only (25.10.2026), for the recruit picker.
    /// </summary>
    public static Buildings.BuildResult RecruitCheck(Simulation sim, Entities.EntityId building, Entities.EntityId resident, string profession)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? JobRules.RecruitCheck(sim, world, building, resident, profession) : Buildings.BuildResult.NoWorld;
    }

    /// <summary>
    /// The residents the player may recruit into garrison <paramref name="building"/> (25.10.2026, the recruit picker of "+"):
    /// free soldiers of a profession it takes first, then ordinary residents not arriving or leaving and in no garrison (one
    /// assigned to a field, a mine or a workshop leaves that crew); idle before busy, then the nearest, then the lower id. The
    /// same rules as <see cref="Sim.RecruitSoldierCommand"/>. Read-only; empty for anything but the player's garrison.
    /// </summary>
    public static IReadOnlyList<RecruitCandidate> RecruitCandidates(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? JobRules.RecruitCandidates(sim, world, building) : [];
    }

    /// <summary>
    /// True for a post (27.10.2026, «казарма держит место»): a garrison building whose soldiers come out of a barracks and keep
    /// their place there, an outpost or a tower. Its picker lists soldiers, not residents; "−" sends the last one home.
    /// </summary>
    public static bool IsPostGarrison(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(building, out Buildings.Building b) && JobRules.IsPostGarrison(sim, b);
    }

    /// <summary>
    /// True for a barracks that recruits soldiers (not a post; its garrison takes a profession with a weapon).
    /// </summary>
    public static bool IsRecruitBarracks(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(building, out Buildings.Building b) && JobRules.IsRecruitBarracks(sim, b);
    }

    /// <summary>
    /// The soldiers garrison <paramref name="building"/> counts against its places (27.10.2026): a barracks its crew and its
    /// soldiers away on a post (<see cref="SoldiersAway"/>), a post its crew. 0 for anything else.
    /// </summary>
    public static int GarrisonCount(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(building, out Buildings.Building b) && b.Settlement == Buildings.Building.PlayerSettlement
            && Buildings.Construction.LevelOf(sim.Content, b).Garrison is not null
            ? JobRules.GarrisonCount(sim, world, building, b)
            : 0;
    }

    /// <summary>The soldiers of barracks <paramref name="barracks"/> that stand on a tower or at an outpost (its roster less its crew), in entity order.</summary>
    public static IReadOnlyList<Entities.EntityId> SoldiersAway(Simulation sim, Entities.EntityId barracks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? JobRules.SoldiersAway(world, barracks) : [];
    }

    /// <summary>
    /// The roles a resident may be recruited for into <paramref name="building"/> (25.10.2026): the professions of
    /// <see cref="Content.SoldierRulesDef.Recruits"/> its garrison takes, in the data's order (a barracks and an outpost: guard,
    /// archer; a tower: archer). Empty for a building without a garrison.
    /// </summary>
    public static IReadOnlyList<Content.RecruitDef> RolesOf(Simulation sim, Entities.EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Buildings.Building b)
            || Buildings.Construction.LevelOf(sim.Content, b).Garrison is not { } garrison)
        {
            return [];
        }

        return [.. sim.Content.Combat.SoldierRules.Recruits.Where(r => garrison.Takes(r.Profession))];
    }
}

/// <summary>What a soldier does now (<see cref="JobBoard.DutyOf"/>, 24.10.2026). Presentation only, not saved.</summary>
public enum SoldierDuty : byte
{
    /// <summary>Not a soldier.</summary>
    None = 0,

    /// <summary>A soldier with nothing to do: no garrison, or between two jobs.</summary>
    Idle = 1,

    /// <summary>Training next to its barracks or outpost.</summary>
    Drill = 2,

    /// <summary>Walking the patrol route around the territory, the gates, the towers and the outposts.</summary>
    Patrol = 3,

    /// <summary>An archer at its post on top of its tower, or a soldier at a post the player gave (25.10.2026: it stays there).</summary>
    Post = 4,

    /// <summary>At its post or fighting in an alarm.</summary>
    Defend = 5,

    /// <summary>Carrying an outpost's stock to the main storages (<see cref="JobKind.Haul"/>, 27.10.2026).</summary>
    Haul = 6,
}
