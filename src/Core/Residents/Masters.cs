using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Sim;

namespace Core.Residents;

/// <summary>What the card of a school building shows (step 2 wave 2.4б, <see cref="Masters.SchoolOf"/>).</summary>
/// <param name="Profession">The specialist profession the building teaches.</param>
/// <param name="HasMaster">True when the building has its master (there are at least as many masters as schools up to this one).</param>
/// <param name="Apprentice">The resident who learns here now, or <see cref="EntityId.None"/> (with a master, or nobody to learn).</param>
/// <param name="Day">The apprentice's day of learning, from 1 (0 without an apprentice).</param>
/// <param name="LearnDays">Days it takes (<see cref="ProfessionDef.LearnDays"/>).</param>
public sealed record SchoolView(string Profession, bool HasMaster, EntityId Apprentice, int Day, int LearnDays);

/// <summary>
/// The specialists learn in their building (step 2 wave 2.4б, CUT-13, row 11 of the step 2 plan; FR-NPC-05, FR-NPC-14; P-268): the
/// blacksmith at the forge, the healer at the barracks (its infirmary). There is no other way to a specialist: no hire, no poaching.
/// </summary>
/// <remarks>
/// <para>Once a game day, at its first tick (after the meal, the tax and the wages, <see cref="Economy.EconomyRules"/>), for every
/// specialist profession <c>P</c> with a <see cref="ProfessionDef.School"/> <c>B</c>, in data order: the schools are the finished
/// (<see cref="BuildingState.Active"/>) buildings of <c>B</c> of the player, the masters the residents of <c>P</c> that are not
/// leaving. While there are fewer masters than schools, one apprentice per missing master learns one more day.</para>
/// <para>The apprentice is first a member of a school's work crew who is not of <c>P</c> and could go on working there as one (the
/// forge's craftsman: the smith works at the forge, <see cref="WorkCrews.IsSmithAt"/>), else a free laborer (<see cref="Wants.IsLaborer"/>).
/// Among them: the one that has learned the most days, then the best at <c>P</c>'s skill, then the lower entity. Nobody leaving or away
/// (<see cref="ResidentState.Leaving"/>, <see cref="ResidentState.Travelling"/>) learns, and nobody learns two trades on one day.</para>
/// <para>The days learned are the resident's <see cref="Resident.TrainCycles"/> (once a soldier's drill cycles too, until the drill went in
/// step 4 wave 4.6). At <see cref="ProfessionDef.LearnDays"/> it becomes <c>P</c> (<see cref="ProfessionChange.Learned"/>; the change of
/// profession sets the counter back to 0, so does every other change of trade): a crew member keeps its place when it can work there
/// as <c>P</c>, anybody else leaves its assignment. No random numbers; the state is the residents' (saved and hashed with them).</para>
/// </remarks>
public static class Masters
{
    /// <summary>Runs the day's learning (see the class remarks). Called at the first tick of every game day but tick 0.</summary>
    internal static void RunDay(Simulation sim, GameWorld world)
    {
        var taken = new HashSet<EntityId>();
        foreach (ProfessionDef profession in sim.Content.Professions)
        {
            if (!IsTaught(sim.Content, profession, out DefId id, out DefId school))
            {
                continue;
            }

            List<EntityId> schools = SchoolsOf(world, school);
            int missing = schools.Count - CountMasters(world, id);
            if (missing <= 0)
            {
                continue;
            }

            foreach (EntityId apprentice in Apprentices(sim, world, profession, id, schools, missing, taken))
            {
                taken.Add(apprentice);
                ref Resident resident = ref world.Residents.Get(apprentice);
                int days = resident.TrainCycles + 1;
                if (days >= profession.LearnDays!.Value)
                {
                    JobRules.Learn(sim, world, apprentice, profession);
                }
                else
                {
                    resident = resident with { TrainCycles = days };
                }
            }
        }
    }

    /// <summary>
    /// What <paramref name="building"/> shows as a school: its profession, whether it has its master, and otherwise who learns there
    /// and on which day; null for anything but a finished school building of the player (or without a world).
    /// </summary>
    public static SchoolView? SchoolOf(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b) || b.State != BuildingState.Active
            || b.Settlement != Building.PlayerSettlement)
        {
            return null;
        }

        var taken = new HashSet<EntityId>();
        foreach (ProfessionDef profession in sim.Content.Professions)
        {
            if (!IsTaught(sim.Content, profession, out DefId id, out DefId school))
            {
                continue;
            }

            List<EntityId> schools = SchoolsOf(world, school);
            int masters = CountMasters(world, id);
            int missing = schools.Count - masters;
            List<EntityId> apprentices = missing > 0 ? Apprentices(sim, world, profession, id, schools, missing, taken) : [];
            taken.UnionWith(apprentices);
            int index = schools.IndexOf(building);
            if (index < 0)
            {
                continue;
            }

            int learnDays = profession.LearnDays!.Value;
            int slot = index - masters;
            if (slot < 0)
            {
                return new SchoolView(profession.Id, true, EntityId.None, 0, learnDays);
            }

            if (slot >= apprentices.Count)
            {
                return new SchoolView(profession.Id, false, EntityId.None, 0, learnDays);
            }

            EntityId apprentice = apprentices[slot];
            int day = Math.Min(learnDays, world.Residents.Get(apprentice).TrainCycles + 1);
            return new SchoolView(profession.Id, false, apprentice, day, learnDays);
        }

        return null;
    }

    // A specialist profession with a school building in the content.
    private static bool IsTaught(ContentCatalog content, ProfessionDef profession, out DefId id, out DefId school)
    {
        school = default;
        return content.TryGetId(profession.Id, out id) && profession is { Kind: "specialist", School: { } building, LearnDays: > 0 }
            && content.TryGetId(building, out school);
    }

    // The player's finished buildings of `school`, in entity order.
    private static List<EntityId> SchoolsOf(GameWorld world, DefId school)
    {
        var schools = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Def == school && b.State == BuildingState.Active && b.Settlement == Building.PlayerSettlement)
            {
                schools.Add(owners[i]);
            }
        }

        schools.Sort(CompareEntities);
        return schools;
    }

    // The residents of `profession` that are not leaving.
    private static int CountMasters(GameWorld world, DefId profession)
    {
        int count = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            if (resident.Profession == profession && resident.State != ResidentState.Leaving)
            {
                count++;
            }
        }

        return count;
    }

    // Up to `count` apprentices of `profession`: the schools' crew members first, then the free laborers (see the class remarks).
    private static List<EntityId> Apprentices(Simulation sim, GameWorld world, ProfessionDef profession, DefId id, List<EntityId> schools, int count,
        HashSet<EntityId> taken)
    {
        int skill = SkillIndex(profession.Skill);
        var crew = new List<EntityId>();
        foreach (EntityId school in schools)
        {
            Building building = world.Buildings.Get(school);
            if (!WorkCrews.TryGetWork(sim.Content, building, out JobKind kind, out _)
                || !WorkCrews.CanWork(sim.Content, id, Construction.DefOf(sim.Content, building), kind))
            {
                continue;
            }

            foreach (EntityId worker in WorkCrews.Of(world, school))
            {
                if (world.Residents.TryGet(worker, out Resident resident) && resident.Profession != id && MayLearn(resident) && !taken.Contains(worker))
                {
                    crew.Add(worker);
                }
            }
        }

        var laborers = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            if (Wants.IsLaborer(sim.Content, resident.Profession) && MayLearn(resident) && !taken.Contains(owners[i]) && !crew.Contains(owners[i]))
            {
                laborers.Add(owners[i]);
            }
        }

        Comparison<EntityId> order = (a, b) => CompareApprentices(world, skill, a, b);
        crew.Sort(order);
        laborers.Sort(order);
        return [.. crew.Concat(laborers).Take(count)];
    }

    // Nobody leaving or away learns.
    private static bool MayLearn(Resident resident) => resident.State is not (ResidentState.Leaving or ResidentState.Travelling);

    // More days learned first, then the better skill, then the lower entity.
    private static int CompareApprentices(GameWorld world, int skill, EntityId a, EntityId b)
    {
        Resident ra = world.Residents.Get(a);
        Resident rb = world.Residents.Get(b);
        int byDays = rb.TrainCycles.CompareTo(ra.TrainCycles);
        if (byDays != 0)
        {
            return byDays;
        }

        int bySkill = skill < 0 ? 0 : rb.Skills.Get(skill).CompareTo(ra.Skills.Get(skill));
        return bySkill != 0 ? bySkill : CompareEntities(a, b);
    }

    private static int CompareEntities(EntityId a, EntityId b)
    {
        int byIndex = a.Index.CompareTo(b.Index);
        return byIndex != 0 ? byIndex : a.Generation.CompareTo(b.Generation);
    }

    // The index of `skill` in SkillNames.All, -1 when unknown.
    private static int SkillIndex(string skill)
    {
        for (int i = 0; i < SkillNames.All.Count; i++)
        {
            if (string.Equals(SkillNames.All[i], skill, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
