using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The residents the player assigned to a building where residents work (a field, a mine, a workshop; FR-NPC-06,
/// ADR 0009) with <see cref="AssignWorkerCommand"/>, in the order they were assigned. An assigned resident looks for work
/// at its building first, as if that building's job had priority 1 there, and takes other work by its own priorities when
/// its building has none, so it does not stand idle. Assigned while it works elsewhere, it drops that work in the tick of
/// the order (a load is delivered first; decision of 22.10.2026). The building keeps the slots of its crew: other residents take a work
/// slot only while the slots exceed the crew members that do not hold one. Only a building with at least one assigned
/// resident has the component; it goes with the building (demolition, cancelled construction) and is kept over upgrades
/// and moves (the entity stays the same).
/// </summary>
/// <remarks>
/// Every member is a living resident of the settlement that is not leaving, at most one building has it, its profession
/// can do the building's work (<see cref="WorkCrews.CanWork"/>), its priority for that job is above 0, and the crew is not
/// larger than the slots of the building's level. The job system drops members that break a rule (from the last assigned
/// on for too many members) in every tick (<see cref="JobRules"/>), and loading rejects a save that breaks one.
/// </remarks>
public readonly struct WorkCrew : IComponent, IEquatable<WorkCrew>
{
    /// <summary>Creates a crew of <paramref name="workers"/> (copied), in assignment order.</summary>
    public WorkCrew(IEnumerable<EntityId> workers)
    {
        ArgumentNullException.ThrowIfNull(workers);
        Workers = [.. workers];
    }

    /// <summary>The assigned residents, the first assigned first; never empty in a store.</summary>
    public IReadOnlyList<EntityId> Workers { get; }

    private IReadOnlyList<EntityId> Members => Workers ?? [];

    /// <summary>Equality by content (member by member, in order).</summary>
    public static bool operator ==(WorkCrew left, WorkCrew right) => left.Equals(right);

    /// <summary>Inequality by content.</summary>
    public static bool operator !=(WorkCrew left, WorkCrew right) => !left.Equals(right);

    /// <summary>True when <paramref name="resident"/> is a member.</summary>
    public bool Contains(EntityId resident)
    {
        foreach (EntityId member in Members)
        {
            if (member == resident)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes the number of members, then each member in order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Members.Count);
        foreach (EntityId member in Members)
        {
            member.WriteState(writer);
        }
    }

    /// <inheritdoc />
    public bool Equals(WorkCrew other) => Members.SequenceEqual(other.Members);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is WorkCrew other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        int hash = Members.Count;
        foreach (EntityId member in Members)
        {
            hash = (hash * 31) + member.GetHashCode();
        }

        return hash;
    }
}

/// <summary>
/// Read-only questions about the crews of the buildings (<see cref="WorkCrew"/>), for the game's windows ("Building":
/// workers and slots; "Residents": where a resident is assigned) and the job board.
/// </summary>
public static class WorkCrews
{
    /// <summary>The residents assigned to <paramref name="building"/>, the first assigned first; empty without a crew.</summary>
    public static IReadOnlyList<EntityId> Of(GameWorld world, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Crews.TryGet(building, out WorkCrew crew) ? crew.Workers : [];
    }

    /// <summary>The building <paramref name="resident"/> is assigned to, or <see cref="EntityId.None"/>.</summary>
    public static EntityId WorkplaceOf(GameWorld world, EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(world);
        ReadOnlySpan<EntityId> owners = world.Crews.Entities;
        Span<WorkCrew> crews = world.Crews.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (crews[i].Contains(resident))
            {
                return owners[i];
            }
        }

        return EntityId.None;
    }

    /// <summary>
    /// The job residents can be assigned to at <paramref name="building"/> (<see cref="JobKind.Farm"/>, <see cref="JobKind.Mine"/>
    /// or <see cref="JobKind.Craft"/>, the work of its current level) and that level's work slots; false (<see cref="JobKind.None"/>,
    /// 0) for a building without such work.
    /// </summary>
    public static bool TryGetWork(ContentCatalog content, Building building, out JobKind kind, out int slots)
    {
        ArgumentNullException.ThrowIfNull(content);
        kind = JobKind.None;
        slots = 0;
        if (Construction.LevelOf(content, building).Work is not { } work || !JobKinds.TryParseWorkType(work.Job, out JobKind job)
            || job is not (JobKind.Farm or JobKind.Mine or JobKind.Craft))
        {
            return false;
        }

        (kind, slots) = (job, work.Slots);
        return true;
    }

    /// <summary>
    /// The soldiers' profession of a garrison building (M4: barracks, tower; <see cref="BuildingLevelDef.Garrison"/> of its
    /// current level) and that level's places; false (default, 0) for a building without a garrison. Soldiers are assigned
    /// with <see cref="AssignWorkerCommand"/> like workers (P-49): the command gives the resident the garrison's profession,
    /// and the crew of such a building holds residents of that profession that are not leaving.
    /// </summary>
    public static bool TryGetGarrison(ContentCatalog content, Building building, out DefId profession, out int slots)
    {
        ArgumentNullException.ThrowIfNull(content);
        profession = default;
        slots = 0;
        if (Construction.LevelOf(content, building).Garrison is not { } garrison || !content.TryGetId(garrison.Profession, out DefId id))
        {
            return false;
        }

        (profession, slots) = (id, garrison.Slots);
        return true;
    }

    /// <summary>
    /// The specialist profession the recipe of a workshop of <paramref name="def"/> needs (<see cref="RecipeDef.Specialist"/>),
    /// or default when anybody whose profession lists the job may work there.
    /// </summary>
    public static DefId SpecialistOf(ContentCatalog content, BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(def);
        return Economy.WorkshopRules.RecipeOf(content, def) is { Specialist: { } specialist } && content.TryGetId(specialist, out DefId id) ? id : default;
    }

    /// <summary>
    /// True when a resident of <paramref name="profession"/> can do the work <paramref name="kind"/> of a building of
    /// <paramref name="def"/>: the recipe's specialist when it needs one, otherwise a profession whose
    /// <see cref="ProfessionDef.JobTypes"/> list the job.
    /// </summary>
    public static bool CanWork(ContentCatalog content, DefId profession, BuildingDef def, JobKind kind)
    {
        ArgumentNullException.ThrowIfNull(content);
        DefId specialist = SpecialistOf(content, def);
        if (specialist != default)
        {
            return profession == specialist;
        }

        return content.Get(profession) is ProfessionDef own && (Lists(own, kind) || IsSmithAt(content, own, def));
    }

    /// <summary>
    /// True when <paramref name="profession"/> is the smith (<see cref="SpecialistWorkDef.Smith"/>, wave 4, ECO-039) and
    /// <paramref name="def"/> the forge (<see cref="CombatBalanceDef.ForgeBuilding"/>): the smith works at the forge like its
    /// craftsman, and while it does the forge's level raises the weapon tier (<see cref="Combat.WeaponTiers.ForgeLevel"/>).
    /// </summary>
    public static bool IsSmithAt(ContentCatalog content, ProfessionDef profession, BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(profession);
        ArgumentNullException.ThrowIfNull(def);
        return content.Combat.Specialists is { } work && string.Equals(profession.Id, work.Smith, StringComparison.Ordinal)
            && string.Equals(def.Id, content.Combat.ForgeBuilding, StringComparison.Ordinal);
    }

    /// <summary>
    /// The profession an ordinary resident gets when it is assigned to work <paramref name="kind"/>: the first ordinary
    /// profession of the data whose <see cref="ProfessionDef.JobTypes"/> list the job (craft: craftsman, mine: miner,
    /// farm: farmer with today's data); false when none does.
    /// </summary>
    public static bool TryGetProfessionFor(ContentCatalog content, JobKind kind, out DefId profession)
    {
        ArgumentNullException.ThrowIfNull(content);
        foreach (ProfessionDef def in content.Professions)
        {
            if (string.Equals(def.Kind, "ordinary", StringComparison.Ordinal) && Lists(def, kind) && content.TryGetId(def.Id, out profession))
            {
                return true;
            }
        }

        profession = default;
        return false;
    }

    // True when the profession's job types list `kind` (checked every tick for every crew member: no allocation).
    private static bool Lists(ProfessionDef profession, JobKind kind)
    {
        string job = JobKinds.NameOf(kind);
        foreach (string listed in profession.JobTypes)
        {
            if (string.Equals(listed, job, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
