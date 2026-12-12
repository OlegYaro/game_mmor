using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Army;

/// <summary>
/// The wounded and the infirmary (concept rework step 4, wave 4.17, A3-29; <see cref="WoundedDef"/>, <see cref="WoundedState"/>): a part of the
/// player's fallen fighters rises again, so a campaign no longer eats the town.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Who.</b> A fighter of the player — a soldier (a resident or a serviceman of the levy), a villager called to arms, a member of a campaign
/// out — who falls in a battle of the player (an open theatre writes its fall, <see cref="Battle.BattleRules.InTheatre"/>). The hero only goes down,
/// as before; a fighter falling outside a battle dies, as before.</item>
/// <item><b>The roll.</b> A hash of the seed, the fighter's entity and the tick (no stream of random numbers): <see cref="WoundedDef.ShareOfFallenPermille"/>
/// are carried off; the days of care, <see cref="WoundedDef.MinDays"/> to <see cref="WoundedDef.MaxDays"/>, and whether it would die of its wounds at
/// home (<see cref="WoundedDef.HomeDeathPermille"/>) are rolled with it.</item>
/// <item><b>Where.</b> A member of a campaign out lies in its wagon train, <see cref="WoundedDef.PlacesPerWagon"/> a wagon; a campaign without
/// room (or without a train) leaves its fallen to die, as before. At home the wounded takes a free bed of an infirmary (<see cref="BuildingLevelDef.Beds"/>),
/// else lies at home. The wagons bring theirs home when the campaign ends; a wounded at home takes a bed that frees up; one whose infirmary is
/// gone lies at home.</item>
/// <item><b>Care.</b> Once an hour every wounded has an hour of care; in a bed while a healer is at work in the town it counts
/// <see cref="WoundedDef.HealerSpeedPermille"/> (twice as much). In a bed (or the wagon) it needs its rolled days; at home
/// <see cref="WoundedDef.HomeDays"/>, and then it dies of its wounds if the roll said so. Healed in a wagon, it rises when the campaign is home.</item>
/// <item><b>Rising.</b> The same person comes back as a new entity next to its bed, house or barracks: its name, trade, skills and house; a
/// serviceman serves the levy again; a soldier takes its place in its barracks (kept for it) and so its regiment, a worker goes back to work.
/// While wounded it neither fights nor works, eats nor pays, and is no resident of the population; its house and barracks keep its place.</item>
/// </list>
/// </remarks>
public static class WoundedRules
{
    /// <summary>Log category of the wounded.</summary>
    public const string LogCategory = "wounded";

    private const int Permille = 1000;
    private const ulong WoundSalt = 0x574F_554E_4445_4453UL; // "WOUNDEDS"

    /// <summary>True when the data has wounded (<see cref="CombatBalanceDef.Wounded"/>) and the simulation a world.</summary>
    public static bool IsOn(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Combat.Wounded is not null && sim.World is not null;
    }

    /// <summary>The wounded now.</summary>
    public static int Count(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Wounded.Count ?? 0;
    }

    /// <summary>The wounded lying at <paramref name="place"/> now.</summary>
    public static int CountAt(Simulation sim, WoundedPlace place)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Wounded.CountAt(place) ?? 0;
    }

    /// <summary>True when <paramref name="building"/> is an infirmary of the player that takes the wounded (not under construction, a level with beds).</summary>
    public static bool IsInfirmary(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return BedsOf(sim, building) > 0;
    }

    /// <summary>The beds of <paramref name="building"/> now: its level's, 0 for anything but a finished infirmary of the player.</summary>
    public static int BedsOf(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(building, out Building b) && b.Settlement == Building.PlayerSettlement
            && b.State != BuildingState.Constructing
            ? Construction.LevelOf(sim.Content, b).Beds
            : 0;
    }

    /// <summary>The beds of <paramref name="infirmary"/> taken by the wounded.</summary>
    public static int BedsTaken(Simulation sim, EntityId infirmary)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Wounded.CountBeds(infirmary) ?? 0;
    }

    /// <summary>The beds of all the infirmaries of the town and how many are taken.</summary>
    public static (int Taken, int Beds) BedsInTown(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return (0, 0);
        }

        int beds = 0;
        int taken = 0;
        foreach (EntityId building in world.Buildings.Entities)
        {
            int here = BedsOf(sim, building);
            if (here > 0)
            {
                beds += here;
                taken += world.Wounded.CountBeds(building);
            }
        }

        return (taken, beds);
    }

    /// <summary>The wounded the wagons of the player's campaign <paramref name="party"/> may carry: its wagons times <see cref="WoundedDef.PlacesPerWagon"/>.</summary>
    public static int WagonPlaces(Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && sim.Content.Combat.Wounded is { } rules ? Raids.CampaignRules.WagonsOf(world, party) * rules.PlacesPerWagon : 0;
    }

    /// <summary>The wounded the wagons of the player's campaign <paramref name="party"/> carry now.</summary>
    public static int InWagon(Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Wounded.CountWagon(party) ?? 0;
    }

    /// <summary>
    /// The hours <paramref name="record"/> still needs at its pace now (a bed with a healer at work counts more); 0 once it is due. In a wagon, the
    /// hours of a bed (it rises once the campaign is home).
    /// </summary>
    public static int HoursLeft(Simulation sim, WoundedRecord record)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Combat.Wounded is not { } rules)
        {
            return 0;
        }

        int pace = PaceOf(sim, rules, record);
        return (int)Math.Max(0, (Need(rules, record) - (long)record.Care + pace - 1) / pace);
    }

    /// <summary>
    /// True when <paramref name="entity"/>, whose health just reached 0, is carried off wounded instead of dying (see the class remarks); reads only.
    /// <see cref="CarryOff"/> then makes it so.
    /// </summary>
    internal static bool WillCarry(Simulation sim, GameWorld world, EntityId entity)
    {
        if (sim.Content.Combat.Wounded is not { ShareOfFallenPermille: > 0 } rules || !world.Residents.TryGet(entity, out Resident resident)
            || !world.Combatants.TryGet(entity, out Combatant c) || c.Faction != FactionIds.Player)
        {
            return false;
        }

        bool fighter = WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) || resident.State == ResidentState.Defending
            || world.PartyMembers.Has(entity);
        if (!fighter || !Battle.BattleRules.InTheatre(sim, entity) || (int)(Roll(sim, entity, 0) % Permille) >= rules.ShareOfFallenPermille)
        {
            return false;
        }

        int party = Raids.CampaignRules.OutPartyOf(world, entity);
        return party < 0 || world.Wounded.CountWagon(party) < Raids.CampaignRules.WagonsOf(world, party) * rules.PlacesPerWagon;
    }

    /// <summary>
    /// <paramref name="entity"/> (<see cref="WillCarry"/> said so), struck down by <paramref name="killer"/>, is carried off: its record joins the
    /// wounded, in its campaign's wagons or at home (a free bed first), <see cref="CombatEventKind.ResidentWounded"/> tells it and the entity leaves
    /// like a killed one (<see cref="ResidentRules.CarryOff"/>). Returns where it lies.
    /// </summary>
    internal static WoundedPlace CarryOff(Simulation sim, GameWorld world, EntityId entity, EntityId killer)
    {
        WoundedDef rules = sim.Content.Combat.Wounded!;
        Resident r = world.Residents.Get(entity);
        int days = rules.MinDays + (int)(Roll(sim, entity, 1) % (ulong)(rules.MaxDays - rules.MinDays + 1));
        bool dies = (int)(Roll(sim, entity, 2) % Permille) < rules.HomeDeathPermille;
        int party = Raids.CampaignRules.OutPartyOf(world, entity);
        var record = new WoundedRecord(r.Name, r.Profession, r.Skills, r.Home, r.HomeBarracks, r.FormerProfession, r.TrainCycles, world.Levy.IsServiceman(entity),
            party >= 0 ? WoundedPlace.Wagon : WoundedPlace.Home, party, EntityId.None, days, 0, dies, sim.Tick);
        if (party < 0)
        {
            record = Bed(sim, world, record);
        }

        world.Wounded.Add(record);
        world.Wounded.Carried++;
        string name = ResidentRules.NameOf(sim.Content, r);
        string place = WoundedState.PlaceNames[(int)record.Place];
        bool placed = sim.Positions.TryGet(entity, out Position at);
        world.AddCombatEvent(sim.Tick, CombatEventKind.ResidentWounded, entity, killer, name, place, placed ? at.TileX : -1, placed ? at.TileY : -1);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{name} ({entity}) is carried off wounded to the {place} for {days} days",
            LogField.Of("name", name), LogField.Of("entity", entity.ToString()), LogField.Of("place", place), LogField.Of("days", days));
        ResidentRules.CarryOff(sim, entity);
        return record.Place;
    }

    /// <summary>
    /// The wounded system (from <see cref="ResidentRules.Update"/>), once an hour: the wagons of a campaign that is home hand theirs over, a wounded
    /// whose infirmary is gone lies at home, one at home takes a bed that is free; every wounded has its hour of care; who is due rises again (or
    /// dies of its wounds at home).
    /// </summary>
    internal static void Update(Simulation sim)
    {
        if (sim.World is not { } world || world.Wounded.Count == 0 || sim.Content.Combat.Wounded is not { } rules
            || sim.Tick % Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay) != 0)
        {
            return;
        }

        WoundedState state = world.Wounded;
        for (int i = 0; i < state.Count; i++)
        {
            WoundedRecord r = state.Records[i];
            if (r.Place == WoundedPlace.Wagon && !Raids.CampaignRules.IsOutParty(world, r.Party))
            {
                r = Bed(sim, world, r with { Place = WoundedPlace.Home, Party = -1 });
            }
            else if (r.Place == WoundedPlace.Infirmary && !IsInfirmary(sim, r.Bed))
            {
                r = Bed(sim, world, r with { Place = WoundedPlace.Home, Bed = EntityId.None });
            }
            else if (r.Place == WoundedPlace.Home)
            {
                r = Bed(sim, world, r);
            }

            r = r with { Care = (int)Math.Min(MostNeed(rules), (long)r.Care + PaceOf(sim, rules, r)) };
            state.Set(i, r);
            if (r.Place != WoundedPlace.Wagon && r.Care >= Need(rules, r) && Finish(sim, world, i, r))
            {
                i--;
            }
        }
    }

    // The wounded at home takes the first free bed of an infirmary (in entity order); unchanged without one.
    private static WoundedRecord Bed(Simulation sim, GameWorld world, WoundedRecord record)
    {
        foreach (EntityId building in world.Buildings.Entities)
        {
            int beds = BedsOf(sim, building);
            if (beds > 0 && world.Wounded.CountBeds(building) < beds)
            {
                return record with { Place = WoundedPlace.Infirmary, Bed = building };
            }
        }

        return record;
    }

    // The record at `index` is due: it dies of its wounds at home, or rises again (false while it has nowhere to stand: it waits an hour).
    private static bool Finish(Simulation sim, GameWorld world, int index, WoundedRecord r)
    {
        var resident = new Resident(r.Name, r.Profession, r.Skills, world.Buildings.Has(r.Home) ? r.Home : EntityId.None, ResidentState.Idle,
            WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(r.Profession)))
        {
            FormerProfession = r.FormerProfession,
            TrainCycles = r.TrainCycles,
        };
        if (r.Place == WoundedPlace.Home && r.DiesAtHome)
        {
            world.Wounded.RemoveAt(index);
            world.Wounded.Died++;
            ResidentRules.ReportDiedOfWounds(sim, world, resident);
            return true;
        }

        int tile = RiseTile(sim, world, r);
        if (tile < 0)
        {
            return false;
        }

        world.Wounded.RemoveAt(index);
        world.Wounded.Risen++;
        EntityId entity = ResidentRules.Rise(sim, world, tile, resident);
        if (r.Serviceman)
        {
            world.Levy.AddServiceman(entity);
        }

        bool rejoined = WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(r.Profession)) && JobRules.Rejoin(sim, world, entity, r.Barracks);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{name} ({entity}) rose from the wounds{back}", LogField.Of("name", ResidentRules.NameOf(sim.Content, resident)),
            LogField.Of("entity", entity.ToString()), LogField.Of("back", rejoined ? " and is back in the barracks" : string.Empty));
        return true;
    }

    // Where a risen wounded stands: by its infirmary, its house or its barracks, else by the town's center; -1 when there is no such ground.
    private static int RiseTile(Simulation sim, GameWorld world, WoundedRecord r)
    {
        ReadOnlySpan<EntityId> places = [r.Place == WoundedPlace.Infirmary ? r.Bed : EntityId.None, r.Home, r.Barracks];
        foreach (EntityId place in places)
        {
            if (place != EntityId.None && world.Buildings.TryGet(place, out Building building))
            {
                int tile = Siege.SiegeWorks.GroundTileNear(sim, world, building);
                if (tile >= 0)
                {
                    return tile;
                }
            }
        }

        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        return meeting.Count > 0 ? meeting[0] : -1;
    }

    // The care an hour is worth to `record` now, in thousandths: more in a bed while a healer is at work.
    private static int PaceOf(Simulation sim, WoundedDef rules, WoundedRecord record) =>
        record.Place == WoundedPlace.Infirmary && Healing.Healers(sim).Count > 0 ? rules.HealerSpeedPermille : Permille;

    // The care `record` needs where it lies, in thousandths of an hour: its rolled days in a bed or a wagon, the home's days at home.
    private static long Need(WoundedDef rules, WoundedRecord record) =>
        (long)(record.Place == WoundedPlace.Home ? rules.HomeDays : record.Days) * Calendar.HoursPerDay * Permille;

    // The most care anybody may need (the cap of the count).
    private static long MostNeed(WoundedDef rules) => (long)Math.Max(rules.HomeDays, rules.MaxDays) * Calendar.HoursPerDay * Permille;

    // The hash roll `k` of `entity` at this tick: 0 whether it is carried off, 1 its days, 2 whether it dies at home.
    internal static ulong Roll(Simulation sim, EntityId entity, int k) =>
        SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(WoundSalt ^ ((ulong)(uint)entity.Index * SplitMix64.Gamma) ^ ((ulong)sim.Tick << 4) ^ (ulong)(uint)k));
}
