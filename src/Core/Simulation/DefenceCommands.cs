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
public sealed record DevTestRaidCommand(int Count, string Side, bool Ram, string Habit = "") : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_test_raid";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Raids.RaidRules.DevTestRaid(sim, Count, Side, Ram, Habit ?? string.Empty);
    }

    /// <summary>Writes the count, the side and the flag; the habit only when one is given (older replays hash as before).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Count);
        writer.WriteString(Side);
        writer.WriteBool(Ram);
        if (!string.IsNullOrEmpty(Habit))
        {
            writer.WriteString(Habit);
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
