using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>
/// The residents a raid carries off (concept rework step 3b, wave 3б.11, A2-19; <see cref="AbductionDef"/>, <c>raids.json abduction</c>). A carried-off
/// resident is a <see cref="CaptiveRecord"/> with <see cref="CaptiveRecord.Resident"/> set, held by the raid's faction at the raid's source (a camp or a
/// stand); the resident himself stays an entity of the world, off the map in the travelling state (<see cref="TravelRules.TakeOff"/>).
/// </summary>
/// <remarks>
/// <para><b>Seized</b> (<see cref="Seize"/>, every tick of a retreating raid from <see cref="RaidTactics"/>, by the pattern of the loot, MOT-021): a
/// raid of an AI faction on the player's town that is not on the step of the theft (its objective <c>edge</c>), not yet broken (its fallen below the
/// line at which it counts as repelled) and — with <see cref="AbductionDef.FirstRaidSafe"/> — not the first raid on the player (no raid has ended
/// yet), that seized fewer than <see cref="AbductionDef.AbductPerRaid"/> (<see cref="PartyRecord.Seized"/>, the ones taken back count too): its first fighter (entity order) on the map, no engine and carrying
/// nobody, within <see cref="AbductionDef.AbductReachTiles"/> (Chebyshev) of a resident on the map who is no soldier, not in a shelter, not in a
/// campaign's militia, not leaving and not away, seizes the first such resident (entity order; a militiaman on the field may be seized, and the
/// militia lets him go: <see cref="AlarmRules"/> counts only those on the map). No random
/// numbers. The resident leaves the map; the event <see cref="FactionEventKind.ResidentAbducted"/> with <see cref="Seized"/>.</para>
/// <para><b>Dropped</b> (<see cref="OnCarrierKilled"/>): the carrier killed on the map drops him — he stands on the free tiles around the carrier's,
/// the record goes; <see cref="FactionEventKind.ResidentFreed"/> with <see cref="Rescued"/>. The carrier walking off the map
/// (<see cref="OnCarrierLeft"/>) keeps him.</para>
/// <para><b>Taken away</b> (<see cref="OnRaidEnd"/>, from <see cref="RaidTactics.Finish"/>): a raid that leaves on its own (not repelled) with
/// survivors walking home takes him to its source (<see cref="FactionEventKind.ResidentAbducted"/> with <see cref="TakenAway"/>, the letter «Они
/// увели …»); its way back shows rags (<see cref="TrailMarkKind.Cloth"/>, <see cref="AbductionDef.ClothBonus"/> stronger). A repelled raid, or one
/// with nobody walking home, leaves him at the town's centre (<see cref="Rescued"/>).</para>
/// <para><b>Waiting</b>: without a term (the owner's decision of 09.12.2026). He eats nothing and pays nothing (<see cref="Economy.FoodSupply.Eaters"/>),
/// works nowhere and learns nothing (the travelling state), keeps his house and his place in it, and the newcomers' count of the residents leaves him
/// out (<see cref="Arrivals.ComputeOdds"/>); the population of the era (<see cref="Construction.SettlementPopulation"/>) and of the raids' points still
/// counts him — he is the town's.</para>
/// <para><b>Back</b>: his holder plundered, destroyed (burnt) or subjugated by the player (<see cref="OnHolderTaken"/>) — he comes home and stands at
/// the town's centre, <see cref="Returned"/>. A stand its clan leaves (<see cref="OnStandLeft"/>) hands him on to its camp; a stand left because its
/// camp is gone lets him go home. The hourly pass (<see cref="Hour"/>) catches a holder gone by any other way.</para>
/// </remarks>
public static class AbductionRules
{
    /// <summary><see cref="FactionEvent.Reason"/> of <see cref="FactionEventKind.ResidentAbducted"/>: a raider seized him on the map.</summary>
    public const string Seized = "seized";

    /// <summary><see cref="FactionEvent.Reason"/> of <see cref="FactionEventKind.ResidentAbducted"/>: the raid left with him.</summary>
    public const string TakenAway = "taken";

    /// <summary><see cref="FactionEvent.Reason"/> of <see cref="FactionEventKind.ResidentFreed"/>: his carrier was killed, or the raid was broken.</summary>
    public const string Rescued = "rescued";

    /// <summary><see cref="FactionEvent.Reason"/> of <see cref="FactionEventKind.ResidentFreed"/>: the player took the place that held him.</summary>
    public const string Returned = "returned";

    /// <summary>The residents carried off (on the map in a raider's hands or held), in number order.</summary>
    public static IEnumerable<CaptiveRecord> All(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Factions.Captives.Where(c => c.IsAbducted);
    }

    /// <summary>How many residents are carried off now (in a raider's hands or held); they eat nothing and the newcomers do not count them.</summary>
    public static int Count(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (CaptiveRecord c in world.Factions.CaptivesList)
        {
            count += c.IsAbducted && world.Residents.Has(c.Resident) ? 1 : 0;
        }

        return count;
    }

    /// <summary>True when <paramref name="resident"/> is carried off now.</summary>
    public static bool IsAbducted(GameWorld world, EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(world);
        return resident != EntityId.None && world.Factions.CaptivesList.Exists(c => c.Resident == resident);
    }

    /// <summary>The residents held at settlement <paramref name="settlement"/> (their raid is over), in number order.</summary>
    public static IReadOnlyList<CaptiveRecord> HeldAt(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        return [.. world.Factions.Captives.Where(c => c.IsAbducted && c.Settlement == settlement && !OnMap(world, c.Party))];
    }

    /// <summary>How many residents are held by a camp or a stand now (their raid is over; one still in a raider's hands on the map is not counted).</summary>
    public static int HeldCount(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (CaptiveRecord c in world.Factions.CaptivesList)
        {
            count += c.IsAbducted && world.Residents.Has(c.Resident) && !OnMap(world, c.Party) ? 1 : 0;
        }

        return count;
    }

    /// <summary>True when the raid <paramref name="party"/> carried a resident off (its record stands, held or still in its hands).</summary>
    public static bool Carries(GameWorld world, int party)
    {
        ArgumentNullException.ThrowIfNull(world);
        return party > 0 && world.Factions.CaptivesList.Exists(c => c.IsAbducted && c.Party == party);
    }

    /// <summary>The name index of the carried-off resident of <paramref name="record"/>, or −1 when he is no resident any more.</summary>
    public static int NameOf(GameWorld world, CaptiveRecord record)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Residents.TryGet(record.Resident, out Resident r) ? r.Name : -1;
    }

    /// <summary>
    /// The tick part of retreating party <paramref name="index"/> of the table with its <paramref name="members"/> on the map (see the class remarks):
    /// one of them may seize a resident.
    /// </summary>
    internal static void Seize(Simulation sim, GameWorld world, int index, IReadOnlyList<EntityId> members)
    {
        if (sim.Content.Raids.Abduction is not { } rules || members.Count == 0)
        {
            return;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        if (!MayTake(sim, world, party, rules) || party.Seized >= rules.AbductPerRaid)
        {
            return;
        }

        List<(EntityId Entity, int X, int Y)> people = Seizable(sim, world);
        if (people.Count == 0)
        {
            return;
        }

        foreach (EntityId member in members)
        {
            if (!sim.Positions.TryGet(member, out Position p) || !world.Combatants.TryGet(member, out Combatant c) || c.Hp <= 0
                || sim.Content.Get<UnitDef>(c.Unit).Engine is not null || world.Factions.CaptivesList.Exists(r => r.Carrier == member))
            {
                continue;
            }

            foreach ((EntityId resident, int x, int y) in people)
            {
                if (AgentMovement.Distance(p.TileX, p.TileY, x, y) <= rules.AbductReachTiles)
                {
                    world.Factions.PartiesList[index] = party with { Seized = party.Seized + 1 };
                    Take(sim, world, party, member, resident);
                    return; // one a tick: the next tick sees the new count
                }
            }
        }
    }

    /// <summary>
    /// A fighter died (called by <see cref="RaidTactics.OnFighterKilled"/> before it is removed): a resident it carried is dropped on the free tiles
    /// around it (see the class remarks).
    /// </summary>
    internal static void OnCarrierKilled(Simulation sim, GameWorld world, EntityId carrier)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        for (int i = 0; i < captives.Count; i++)
        {
            if (captives[i].IsAbducted && captives[i].Carrier == carrier)
            {
                int tile = sim.Positions.TryGet(carrier, out Position p) ? (p.TileY * world.Size) + p.TileX : -1;
                SetFree(sim, world, i--, tile, Rescued);
            }
        }
    }

    /// <summary>A raider walks off the map (called by <see cref="RaidTactics"/>): the resident it carries goes with the raid (his carrier is none now).</summary>
    internal static void OnCarrierLeft(GameWorld world, EntityId carrier)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        for (int i = 0; i < captives.Count; i++)
        {
            if (captives[i].IsAbducted && captives[i].Carrier == carrier)
            {
                captives[i] = captives[i] with { Carrier = EntityId.None };
            }
        }
    }

    /// <summary>
    /// Raid <paramref name="party"/> ended (called by <see cref="RaidTactics.Finish"/> before its way back is laid): the residents it carried off go to its
    /// source when it left on its own with survivors walking home, else they are left at the town's centre (see the class remarks).
    /// </summary>
    internal static void OnRaidEnd(Simulation sim, GameWorld world, PartyRecord party, bool repelled)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        bool away = !repelled && party.State == PartyState.Retreating && party.Composition.Count > 0 && StrategicSettlements.TryGet(world, party.Source, out _);
        for (int i = 0; i < captives.Count; i++)
        {
            CaptiveRecord c = captives[i];
            if (!c.IsAbducted || c.Party != party.Id)
            {
                continue;
            }

            if (!away)
            {
                SetFree(sim, world, i--, -1, Rescued);
                continue;
            }

            captives[i] = c with { Carrier = EntityId.None, Settlement = party.Source };
            world.AddFactionEvent(sim.Tick, FactionEventKind.ResidentAbducted, c.Holder, party.Source, TakenAway, c.Id, NameOf(world, c), CompassDirection.North, 0);
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raid {party} of {faction} took resident {resident} away to settlement {source}",
                LogField.Of("party", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, c.Holder)), LogField.Of("resident", c.Resident.ToString()),
                LogField.Of("source", party.Source));
        }
    }

    /// <summary>
    /// The player plundered, destroyed or subjugated settlement <paramref name="settlement"/> (called by <see cref="PlunderRules"/> and
    /// <see cref="TakeRules"/>): the residents held there come home.
    /// </summary>
    internal static void OnHolderTaken(Simulation sim, GameWorld world, int settlement)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        for (int i = 0; i < captives.Count; i++)
        {
            if (captives[i].IsAbducted && captives[i].Settlement == settlement && !OnMap(world, captives[i].Party))
            {
                SetFree(sim, world, i--, -1, Returned);
            }
        }
    }

    /// <summary>
    /// Stand <paramref name="stand"/> was left by its clan (called by <see cref="StandRules"/>; <paramref name="why"/> its reason): the residents held there
    /// go on to its camp, or home when the stand was left because its camp is gone.
    /// </summary>
    internal static void OnStandLeft(Simulation sim, GameWorld world, SettlementRecord stand, string why)
    {
        bool campGone = why == StandRules.LeftCampGone || !StrategicSettlements.TryGet(world, stand.Owner, out SettlementRecord camp)
            || camp.State == SettlementState.Destroyed || camp.IsSubjugated;
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        for (int i = 0; i < captives.Count; i++)
        {
            CaptiveRecord c = captives[i];
            if (!c.IsAbducted || c.Settlement != stand.Id || OnMap(world, c.Party))
            {
                continue;
            }

            if (campGone)
            {
                SetFree(sim, world, i--, -1, Returned);
                continue;
            }

            captives[i] = c with { Settlement = stand.Owner };
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Resident {resident} goes on from stand {stand} to its camp {camp}",
                LogField.Of("resident", c.Resident.ToString()), LogField.Of("stand", stand.Id), LogField.Of("camp", stand.Owner));
        }
    }

    /// <summary>
    /// The hourly pass (from <see cref="FactionRules"/>, see the class remarks): a resident whose holder is gone by any way the hooks above did not see —
    /// no longer in the table, destroyed (a stand its clan left: on to its camp) or subjugated — comes home; a carrier that is no entity any more lets go
    /// of his hold on the record.
    /// </summary>
    internal static void Hour(Simulation sim, GameWorld world)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        for (int i = 0; i < captives.Count; i++)
        {
            CaptiveRecord c = captives[i];
            if (!c.IsAbducted)
            {
                continue;
            }

            if (c.Carrier != EntityId.None && !sim.Entities.IsAlive(c.Carrier))
            {
                captives[i] = c = c with { Carrier = EntityId.None };
            }

            if (OnMap(world, c.Party))
            {
                continue;
            }

            if (!StrategicSettlements.TryGet(world, c.Settlement, out SettlementRecord holder) || holder.IsSubjugated
                || (holder.State == SettlementState.Destroyed && (!holder.IsStand || StandRules.IsTaken(holder))))
            {
                SetFree(sim, world, i--, -1, Returned);
            }
            else if (holder.IsStand && holder.State == SettlementState.Destroyed)
            {
                OnStandLeft(sim, world, holder, StandRules.LeftIdle);
                i = -1; // the list may have changed: walk it again (a stand passes them on once)
            }
        }
    }

    /// <summary>
    /// Checks the residents carried off of a loaded game against its entities: every one a living resident in the travelling state, once, and no
    /// companion of the hero's travel; a living carrier a fighter of the record's raid. The first problem, or null.
    /// </summary>
    internal static string? CheckOnLoad(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        var seen = new HashSet<EntityId>();
        foreach (CaptiveRecord c in world.Factions.CaptivesList)
        {
            if (!c.IsAbducted)
            {
                continue;
            }

            if (!sim.Entities.IsAlive(c.Resident) || !world.Residents.TryGet(c.Resident, out Resident r) || r.State != ResidentState.Travelling
                || !seen.Add(c.Resident) || TravelRules.IsAway(world, c.Resident))
            {
                return $"captive {c.Id}: resident {c.Resident} is no resident off the map";
            }

            // A carrier gone by another way than walking off or dying is let go by the hourly pass; a living one is a fighter of the record's raid.
            if (c.Carrier != EntityId.None && sim.Entities.IsAlive(c.Carrier) && (!world.PartyMembers.TryGet(c.Carrier, out PartyMember m) || m.Party != c.Party))
            {
                return $"captive {c.Id}: carrier {c.Carrier} is no fighter of raid {c.Party}";
            }
        }

        return null;
    }

    // A raid that may carry somebody off now (see the class remarks).
    private static bool MayTake(Simulation sim, GameWorld world, PartyRecord party, AbductionDef rules) =>
        party.Kind != PartyKind.Player && party.Target == Building.PlayerSettlement && party.State == PartyState.Retreating
        && RaidTiers.ObjectiveOf(sim.Content, party.Tier) != RaidObjective.Edge && !RaidTactics.IsBroken(sim, party)
        && !(rules.FirstRaidSafe && world.Factions.LastRaid is null) && StrategicSettlements.TryGet(world, party.Source, out _);

    // The residents a raider may seize now, in entity order, with their tiles.
    private static List<(EntityId Entity, int X, int Y)> Seizable(Simulation sim, GameWorld world)
    {
        var people = new List<(EntityId, int, int)>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            Resident r = residents[i];
            if (r.State is ResidentState.Leaving or ResidentState.Travelling or ResidentState.Sheltered
                || WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(r.Profession)) || !sim.Positions.TryGet(entity, out Position p)
                || !world.Combatants.TryGet(entity, out Combatant c) || c.Hp <= 0 || (c.Flags & CombatantConditions.Sheltered) != 0
                || AlarmRules.IsCampaignMilitia(sim, entity) || world.PartyMembers.Has(entity))
            {
                continue;
            }

            people.Add((entity, p.TileX, p.TileY));
        }

        return people;
    }

    // The raider seizes the resident: the record, off the map, the event.
    private static void Take(Simulation sim, GameWorld world, PartyRecord party, EntityId raider, EntityId resident)
    {
        DefId unit = world.Combatants.Get(resident).Unit;
        int id = world.Factions.NextCaptiveId++;
        var record = new CaptiveRecord(id, party.Faction, FactionIds.Player, party.Source, unit, sim.Tick, Resident: resident, Carrier: raider, Party: party.Id);
        world.Factions.CaptivesList.Add(record);
        world.CombatOrders.Remove(resident);
        TravelRules.TakeOff(sim, world, resident);
        world.AddFactionEvent(sim.Tick, FactionEventKind.ResidentAbducted, party.Faction, party.Source, Seized, id, NameOf(world, record), CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raider {raider} of raid {party} seizes resident {resident}",
            LogField.Of("raider", raider.ToString()), LogField.Of("party", party.Id), LogField.Of("resident", resident.ToString()));
    }

    // Record `index` goes and its resident comes back onto the map: around `tile` (the carrier's), else at the town's centre; the event.
    private static void SetFree(Simulation sim, GameWorld world, int index, int tile, string why)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        CaptiveRecord c = captives[index];
        captives.RemoveAt(index);
        int name = NameOf(world, c);
        if (sim.Entities.IsAlive(c.Resident) && sim.Positions.TryGet(c.Resident, out Position was))
        {
            int start = (was.TileY * world.Size) + was.TileX;
            int at = tile >= 0 ? tile : CenterTile(sim, start);
            TravelRules.PutDownAround(sim, world, [c.Resident], at, at, start, HeroStopReason.Arrived);
        }

        int days = (int)((sim.Tick - c.TakenTick) / Math.Max(1, sim.Calendar.TicksPerDay));
        world.AddFactionEvent(sim.Tick, FactionEventKind.ResidentFreed, c.Holder, c.Settlement, why, days, name, CompassDirection.North, c.TakenTick);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Resident {resident} is back ({why}) after {days} days",
            LogField.Of("resident", c.Resident.ToString()), LogField.Of("why", why), LogField.Of("days", days));
    }

    // The first meeting tile by the town's centre, else `fallback` (no centre).
    private static int CenterTile(Simulation sim, int fallback)
    {
        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        return meeting.Count > 0 ? meeting[0] : fallback;
    }

    // True while raid `party` is on the player's map (engaged or retreating): its residents are still in its hands.
    private static bool OnMap(GameWorld world, int party)
    {
        foreach (PartyRecord p in world.Factions.Parties)
        {
            if (p.Id == party)
            {
                return p.State is PartyState.Engaged or PartyState.Retreating;
            }
        }

        return false;
    }
}
