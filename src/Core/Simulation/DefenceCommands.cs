using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// Sets how many soldiers a garrison building (barracks, tower) should hold and whether free residents join it by
/// themselves (24.10.2026, save format v11, <see cref="Jobs.GarrisonOrder"/>). <paramref name="Target"/> is clamped to
/// 0..the places of the building's level. A target below the crew takes the last assigned soldiers off at once, each
/// getting its former profession back (<see cref="Residents.Resident.FormerProfession"/>). With
/// <paramref name="AutoRecruit"/> the job system fills the crew up to the target with free ordinary residents (the order of
/// <see cref="AssignWorkerCommand"/> +1). The outcome is a <see cref="Buildings.BuildingEvent"/> of this kind; a building
/// without a garrison is refused with <see cref="Buildings.BuildResult.NotAWorkplace"/>.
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
