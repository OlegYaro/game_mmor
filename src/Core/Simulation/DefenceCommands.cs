using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// Sets how many soldiers a garrison building (barracks, tower) should hold and whether free residents join it by
/// themselves (24.10.2026, save format v11, <see cref="Jobs.GarrisonOrder"/>). <paramref name="Target"/> is clamped to
/// 0..the places of the building's level. Soldiers are never disbanded (25.10.2026): a target below the crew is refused with
/// <see cref="Buildings.BuildResult.NoDisband"/>. With <paramref name="AutoRecruit"/> the job system fills the crew up to the
/// target with free residents for the garrison's first profession (the order of <see cref="AssignWorkerCommand"/> +1); the
/// game recruits by choice (<see cref="RecruitSoldierCommand"/>) and leaves this to the console and the bot. The outcome is
/// a <see cref="Buildings.BuildingEvent"/> of this kind; a building without a garrison is refused with
/// <see cref="Buildings.BuildResult.NotAWorkplace"/>.
/// </summary>
/// <param name="Building">The garrison building.</param>
/// <param name="Target">How many soldiers it should hold.</param>
/// <param name="AutoRecruit">True to recruit free residents by themselves until the crew reaches the target.</param>
public sealed record SetGarrisonCommand(EntityId Building, int Target, bool AutoRecruit) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_garrison";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Jobs.JobRules.OrderSetGarrison(sim, Building, Target, AutoRecruit);
    }

    /// <summary>Writes the building, the target and the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteInt32(Target);
        writer.WriteBool(AutoRecruit);
    }
}

/// <summary>
/// Recruits <paramref name="Resident"/>, chosen by the player, into the garrison of <paramref name="Building"/> as a soldier of
/// <paramref name="Profession"/> (25.10.2026, owner's decision «найм по выбору»: «Мечник» is <c>guard</c> with a sword,
/// «Лучник» <c>archer</c> with a bow, <see cref="Content.SoldierRulesDef.Recruits"/>). An ordinary resident (no specialist,
/// no soldier, not arriving or leaving, in no garrison; one assigned to a field, a mine or a workshop leaves that crew) is
/// given the role's weapon out of the storage nearest to the building, never given back; a free soldier of that profession
/// (in no garrison) joins without one. It cannot be undone: soldiers are never disbanded. The outcome is a
/// <see cref="Buildings.BuildingEvent"/> of this kind: <see cref="Buildings.BuildResult.NoWeapon"/> (no sword),
/// <see cref="Buildings.BuildResult.NoBow"/> (no bow), <see cref="Buildings.BuildResult.SlotsFull"/>,
/// <see cref="Buildings.BuildResult.NotRecruitable"/> (that resident cannot be recruited),
/// <see cref="Buildings.BuildResult.NotAWorkplace"/> (no garrison, or it does not take that profession).
/// </summary>
/// <param name="Building">The garrison building (barracks, outpost, tower).</param>
/// <param name="Resident">The resident to recruit.</param>
/// <param name="Profession">The role's profession: <c>guard</c> or <c>archer</c> with today's data.</param>
public sealed record RecruitSoldierCommand(EntityId Building, EntityId Resident, string Profession) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "recruit_soldier";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Jobs.JobRules.OrderRecruitSoldier(sim, Building, Resident, Profession);
    }

    /// <summary>Writes the building, the resident and the profession.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        Resident.WriteState(writer);
        writer.WriteString(Profession);
    }
}

/// <summary>
/// The console's test raid (<c>raidtest [n] [side] [ram]</c>, 24.10.2026, P-68): the first faction that raids sends
/// <paramref name="Count"/> fighters (warriors and archers by <see cref="Content.TestRaidDef.ArcherPermille"/>, a ram with
/// <paramref name="Ram"/>) that appear <see cref="Content.TestRaidDef.DistanceTiles"/> from the settlement center on
/// <paramref name="Side"/> (<c>n</c>, <c>e</c>, <c>s</c>, <c>w</c>, or <c>auto</c>: towards the faction's nearest
/// settlement, north without one) and storm it like a raid that arrived (<see cref="Raids.RaidTactics"/>): the warning and the alarm
/// come at once, the fighters <see cref="Content.TestRaidDef.WarningTicks"/> later (25.10.2026, P-91; no gathering or march). The faction's garrison is not touched; past the grace period,
/// the anger and "one raid at a time". A debug command; refusals are <see cref="Combat.CombatEventKind.CommandRejected"/>.
/// </summary>
/// <param name="Count">Fighters, 1 or more (the ram not counted).</param>
/// <param name="Side">Where they come from: n, e, s, w or auto.</param>
/// <param name="Ram">True to add a ram.</param>
/// <param name="Habit">
/// Wave 2b: the habit the raid comes with (<c>direct</c>, <c>weak_wall</c>; empty: none, as before), so the sentinel's hint and the
/// ladders can be tried at will. Written to the hash and the save only when given.
/// </param>
/// <param name="Catapults">Catapults added to the raid (0: none, as before). Written to the hash and the save only when above 0.</param>
public sealed record DevTestRaidCommand(int Count, string Side, bool Ram, string Habit = "", int Catapults = 0) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_test_raid";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Raids.RaidRules.DevTestRaid(sim, Count, Side, Ram, Habit ?? string.Empty, Catapults);
    }

    /// <summary>Writes the count, the side and the flag; the habit only when one is given (older replays hash as before).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Count);
        writer.WriteString(Side);
        writer.WriteBool(Ram);
        if (!string.IsNullOrEmpty(Habit) || Catapults > 0)
        {
            writer.WriteString(Habit ?? string.Empty);
        }

        if (Catapults > 0)
        {
            writer.WriteInt32(Catapults);
        }
    }
}

/// <summary>
/// "Everyone to the defence" (24.10.2026, save format v11, <see cref="Raids.AlarmRules.CallToArms"/>): on raises the alarm
/// when it is off and keeps the villagers out of the shelters, at the posts with the soldiers, while the alarm lasts; off
/// sends them back to the shelters (the alarm stays on). The alarm's end turns it off.
/// </summary>
/// <param name="On">True to call everyone to arms, false to send the villagers back to the shelters.</param>
public sealed record CallToArmsCommand(bool On) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "call_to_arms";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Raids.AlarmRules.CallToArms(sim, On);
    }

    /// <summary>Writes the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBool(On);
    }
}

/// <summary>«К обороне» (iteration 2, Б21, <see cref="Battle.BattleRules.Prepare"/>): the city's defence in its threat deploys now.</summary>
public sealed record PrepareBattleCommand : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = Battle.BattleRules.PrepareKind;

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Battle.BattleRules.Prepare(sim);
    }

    /// <summary>Writes nothing: the command has no fields.</summary>
    public void WriteState(StateWriter writer) => ArgumentNullException.ThrowIfNull(writer);
}

/// <summary>
/// «Созвать ополчение» (wave 2b, owner's V5 = A, <see cref="Raids.AlarmRules.CallMilitia"/>): on calls villagers — never a
/// soldier — up to <see cref="Content.MilitiaDef.SharePermille"/> of the residents to the defenders' posts for a while; off sends
/// them back (to work, or to the shelters while the alarm lasts). The call ends by itself with the alarm or after
/// <see cref="Content.MilitiaDef.DurationTicks"/>. The game shows its price before the call
/// (<see cref="Raids.AlarmRules.QuoteMilitia"/>). «Все к оружию» (<see cref="CallToArmsCommand"/>) stays for the replays only.
/// </summary>
/// <param name="On">True to call the militia, false to dismiss it.</param>
public sealed record CallMilitiaCommand(bool On) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "call_militia";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Raids.AlarmRules.CallMilitia(sim, On);
    }

    /// <summary>Writes the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBool(On);
    }
}

/// <summary>
/// «Набрать отряд» (iteration 2, Б12, 06_plan Р1, вопрос 2 (б)): the residents the window proposes for a squad of one role in a barracks — the
/// recruit picker's order (free soldiers of the role, then idle ordinary residents before busy ones, farmers last, the nearest first), only
/// those that may be recruited now, at most the free places. The player swaps any of them for another candidate and confirms once; the game
/// then sends one <see cref="RecruitSoldierCommand"/> per resident (each is refused on its own, e.g. when the swords run out). Read only.
/// </summary>
public static class SquadRecruit
{
    /// <summary>
    /// Up to <paramref name="count"/> residents to recruit as <paramref name="profession"/> into barracks <paramref name="building"/> now, in
    /// the order above; fewer when fewer may be recruited or the barracks has fewer free places; empty for anything but the player's garrison.
    /// </summary>
    public static IReadOnlyList<EntityId> Suggest(Simulation sim, EntityId building, string profession, int count)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(profession);
        int room = Math.Min(count, FreePlaces(sim, building));
        var picked = new List<EntityId>();
        foreach (Jobs.RecruitCandidate candidate in Jobs.JobBoard.RecruitCandidates(sim, building))
        {
            if (picked.Count >= room)
            {
                break;
            }

            if (Jobs.JobBoard.RecruitCheck(sim, building, candidate.Resident, profession) == Buildings.BuildResult.Ok)
            {
                picked.Add(candidate.Resident);
            }
        }

        return picked;
    }

    /// <summary>
    /// The candidates the player may swap into the squad instead of one of <paramref name="chosen"/>: those that may be recruited as
    /// <paramref name="profession"/> now and are not chosen yet, in the picker's order.
    /// </summary>
    public static IReadOnlyList<EntityId> Alternatives(Simulation sim, EntityId building, string profession, IReadOnlyCollection<EntityId> chosen)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(profession);
        ArgumentNullException.ThrowIfNull(chosen);
        return [.. Jobs.JobBoard.RecruitCandidates(sim, building)
            .Where(c => !chosen.Contains(c.Resident) && Jobs.JobBoard.RecruitCheck(sim, building, c.Resident, profession) == Buildings.BuildResult.Ok)
            .Select(c => c.Resident)];
    }

    /// <summary>
    /// The barracks the squad window recruits into: the first active recruiting barracks of the player
    /// (<see cref="Jobs.JobBoard.IsRecruitBarracks"/>, never the riders' stable) with free places, else the first one;
    /// <see cref="EntityId.None"/> without one.
    /// </summary>
    public static EntityId RecruitBarracks(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return EntityId.None;
        }

        EntityId first = EntityId.None;
        foreach (EntityId entity in world.Buildings.Entities)
        {
            if (world.Buildings.Get(entity).State != Buildings.BuildingState.Active || !Jobs.JobBoard.IsRecruitBarracks(sim, entity))
            {
                continue;
            }

            if (FreePlaces(sim, entity) > 0)
            {
                return entity;
            }

            first = first == EntityId.None ? entity : first;
        }

        return first;
    }

    /// <summary>Free places of the player's garrison <paramref name="building"/> (a barracks: its roster); 0 for anything else.</summary>
    public static int FreePlaces(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Buildings.Building b) || b.Settlement != Buildings.Building.PlayerSettlement
            || Buildings.Construction.LevelOf(sim.Content, b).Garrison is not { } garrison)
        {
            return 0;
        }

        return Math.Max(0, garrison.Slots - Jobs.JobRules.GarrisonCount(sim, world, building, b));
    }
}
