using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The raid decision (FR-WAR-05, <c>docs/research/raid-decision.md</c>, ADR 0014; slice C3): every game hour each evil
/// faction gathers anger towards the player, and once it reaches the threshold of the cycle a raid party sets out
/// (<see cref="RaidParty"/>). Also the settlement's wealth, the raid points, the grace period and the retaliation that a
/// destroyed settlement plans (e2).
/// </summary>
/// <remarks>
/// <para>In the first tick of an hour (after the settlements grew) a faction whose race raids gains no anger while the
/// difficulty is peaceful, during the grace period (<see cref="FactionTable.GraceUntilTick"/>, fewer residents than
/// <see cref="FactionBalanceDef.GraceResidents"/>), during its cooldown, while a party of its own is out or while any
/// retaliation is planned or on its way, nor while it has no settlement left on the map (nobody to raid with). Above the
/// hostile line its anger falls by
/// <see cref="RaidBalanceDef.AngerDecayPerHour"/>; at or below it the anger grows by <see cref="AngerGain"/>. The cycle's
/// threshold is rolled from the <c>factions</c> stream when the anger first grows in a cycle, so nothing is rolled in the
/// grace period or in peace. A faction at its threshold sets out only while no other party is on its way to the player
/// (one raid at a time); otherwise it waits with its anger.</para>
/// <para>Wealth is counted once per hour and only when a faction needs it.</para>
/// </remarks>
public static class RaidDecision
{
    /// <summary>Log category of the raids.</summary>
    public const string LogCategory = "raids";

    private const int Permille = 1000;

    /// <summary>
    /// The hourly part (called by <see cref="FactionRules"/> in the first tick of every game hour, after the settlements
    /// grew): anger and the raid decision of every faction whose race raids, in faction order.
    /// </summary>
    internal static void RunHour(Simulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        RaidBalanceDef raids = content.Raids;
        FactionTable table = world.Factions;
        int difficulty = raids.DifficultyPermille(sim.Difficulty);
        bool grace = IsInGrace(sim, world);
        bool retaliation = RetaliationPending(world);
        long wealth = -1;
        for (int i = 0; i < table.StatesList.Count; i++)
        {
            FactionState state = table.StatesList[i];
            if (!FactionIds.IsAi(content, state.Faction) || !FactionIds.RaceOf(content, state.Faction).Raids)
            {
                continue;
            }

            if (difficulty == 0 || grace || retaliation || sim.Tick < state.CooldownUntilTick || HasPartyOut(world, state.Faction)
                || !HasSettlement(world, state.Faction))
            {
                continue;
            }

            int relation = RelationRules.Get(sim, FactionIds.Player, state.Faction);
            if (relation > content.Factions.HostileRelation)
            {
                if (state.Anger > 0)
                {
                    table.StatesList[i] = state with { Anger = Math.Max(0, state.Anger - raids.AngerDecayPerHour) };
                }

                continue;
            }

            if (state.CycleThreshold == FactionTable.NoThreshold)
            {
                state = state with { CycleThreshold = RollThreshold(sim) };
            }

            if (wealth < 0)
            {
                wealth = Wealth(sim);
            }

            long anger = state.Anger + AngerGain(content, relation, wealth, difficulty);
            state = state with { Anger = (int)Math.Min(int.MaxValue, anger) };
            table.StatesList[i] = state;
            if (state.Anger >= state.CycleThreshold && !RaidUnderway(world)
                && RaidParty.TryLaunch(sim, world, state.Faction, PartyKind.Raid, 0, 0, out _, out _))
            {
                table.StatesList[i] = state with { Anger = 0, CycleThreshold = FactionTable.NoThreshold };
            }
        }
    }

    /// <summary>
    /// Anger gained in one hour at <paramref name="relation"/> with <paramref name="wealth"/> on a difficulty of
    /// <paramref name="difficultyPermille"/>: <c>(base + (hostile − relation) × relationAngerPermille / 1000 + wealth /
    /// wealthPerAnger) × difficulty / 1000</c>, the fraction dropped once at the end; 0 above the hostile line.
    /// </summary>
    public static long AngerGain(ContentCatalog content, int relation, long wealth, int difficultyPermille)
    {
        ArgumentNullException.ThrowIfNull(content);
        RaidBalanceDef raids = content.Raids;
        int below = content.Factions.HostileRelation - relation;
        if (below < 0)
        {
            return 0;
        }

        long milli = ((long)raids.BaseAngerPerHour * Permille) + ((long)below * raids.RelationAngerPermille)
            + (Math.Max(0, wealth) * Permille / raids.WealthPerAnger);
        return milli * difficultyPermille / ((long)Permille * Permille);
    }

    /// <summary>
    /// The player's wealth in points (<c>docs/research/raid-decision.md</c>): every item in the storages of the settlement
    /// by the weight of its category, plus the paid cost of every level of every building of the settlement by the same
    /// weights, plus <see cref="RaidBalanceDef.WealthPerResident"/> per resident. 0 without a world.
    /// </summary>
    public static long Wealth(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        ContentCatalog content = sim.Content;
        WealthWeightsDef weights = content.Raids.WealthWeights;
        long wealth = (long)world.Residents.Count * content.Raids.WealthPerResident;
        ReadOnlySpan<Entities.EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (building.Settlement != Building.PlayerSettlement)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(content, building);
            for (int level = 0; level < building.Level && level < def.Levels.Count; level++)
            {
                foreach (ItemAmountDef cost in def.Levels[level].Cost)
                {
                    wealth += (long)cost.Count * (content.TryGet(cost.Item, out ItemDef item) ? WeightOf(weights, item) : 1);
                }
            }

            if (Construction.IsStorage(def) && world.Inventories.TryGet(owners[i], out Inventory stock))
            {
                foreach (ItemSlot slot in stock.Backpack)
                {
                    if (!slot.IsEmpty)
                    {
                        wealth += (long)slot.Count * WeightOf(weights, content.Get<ItemDef>(slot.Item));
                    }
                }
            }
        }

        return wealth;
    }

    /// <summary>
    /// Raid points of a party against a settlement of <paramref name="residents"/> residents and <paramref name="wealth"/>
    /// on <paramref name="day"/>: <c>(wealth / wealthPerPoint + pointsPerResident × residents) × difficulty / 1000</c>,
    /// at least <see cref="RaidBalanceDef.MinPoints"/> and at most <c>min(capBase + capPerDay × day, capMax)</c>; a
    /// retaliation has both the points and the cap times <see cref="RaidBalanceDef.RetaliationPermille"/>. The garrison of the
    /// source is not looked at here (<see cref="RaidParty"/> does that).
    /// </summary>
    public static int RaidPoints(ContentCatalog content, long wealth, int residents, long day, int difficultyPermille, bool retaliation) =>
        RaidPoints(content, wealth, residents, day, difficultyPermille, retaliation, Permille);

    /// <summary>
    /// <see cref="RaidPoints(ContentCatalog, long, int, long, int, bool)"/> with the garrison's weight (24.10.2026, P-67):
    /// those points are then multiplied by <paramref name="garrisonPermille"/> / 1000 (<see cref="GarrisonPermille"/>) and
    /// held between the same floor and <c>max(day's cap, capMax)</c> (a retaliation's times its share): the day's cap binds
    /// most of the time, so the weight comes after it — an empty town draws a raid above the cap, a strong garrison one below.
    /// </summary>
    public static int RaidPoints(ContentCatalog content, long wealth, int residents, long day, int difficultyPermille, bool retaliation, int garrisonPermille)
    {
        ArgumentNullException.ThrowIfNull(content);
        RaidBalanceDef raids = content.Raids;
        long raw = ((Math.Max(0, wealth) / raids.WealthPerPoint) + ((long)raids.PointsPerResident * residents)) * difficultyPermille / Permille;
        long cap = Math.Min(raids.CapBase + ((long)raids.CapPerDay * Math.Max(0, day)), raids.CapMax);
        long most = raids.CapMax;
        if (retaliation)
        {
            raw = raw * raids.RetaliationPermille / Permille;
            cap = cap * raids.RetaliationPermille / Permille;
            most = most * raids.RetaliationPermille / Permille;
        }

        long floor = Math.Min(raids.MinPoints, cap);
        long points = Math.Clamp(raw, floor, cap);

        // The garrison's weight comes after the day's cap, which binds most of the time (else it would rarely matter): an
        // empty town draws a raid above the cap (never above capMax), a strong garrison one below it.
        return (int)Math.Clamp(points * Math.Max(0, garrisonPermille) / Permille, floor, Math.Max(cap, most));
    }

    /// <summary>
    /// <see cref="RaidPoints(ContentCatalog, long, int, long, int, bool, int)"/> that keeps up with the player (27.10.2026,
    /// <see cref="EnemyScalingDef"/>): at least <c>playerStrength × raidPermille × difficulty / 1 000 000</c> (a
    /// retaliation's times <see cref="RaidBalanceDef.RetaliationPermille"/>), never above the cap's top
    /// (<see cref="RaidBalanceDef.CapMax"/>, a retaliation's times its share). The day's cap and the garrison's weight still
    /// rule a town weaker than its days; a town that outgrew them draws a raid a little weaker than itself.
    /// </summary>
    public static int RaidPoints(ContentCatalog content, long wealth, int residents, long day, int difficultyPermille, bool retaliation, int garrisonPermille,
        int playerStrength)
    {
        ArgumentNullException.ThrowIfNull(content);
        RaidBalanceDef raids = content.Raids;
        long points = RaidPoints(content, wealth, residents, day, difficultyPermille, retaliation, garrisonPermille);
        long most = raids.CapMax;
        long byStrength = (long)Math.Max(0, playerStrength) * raids.ScalingRules.RaidPermille * difficultyPermille / ((long)Permille * Permille);
        if (retaliation)
        {
            most = most * raids.RetaliationPermille / Permille;
            byStrength = byStrength * raids.RetaliationPermille / Permille;
        }

        return (int)Math.Max(points, Math.Min(byStrength, most));
    }

    /// <summary>
    /// The least garrison a settlement sends a raid with: <see cref="RaidBalanceDef.MinSourceGarrison"/> or
    /// <see cref="EnemyScalingDef.MinSourceGarrisonPermille"/> of its level's garrison, whichever is more (27.10.2026: a
    /// settlement that just sent a raid rests until its garrison regrows).
    /// </summary>
    public static int MinSourceGarrison(ContentCatalog content, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(content);
        RaidBalanceDef raids = content.Raids;
        long byLevel = (long)StrategicSettlements.LevelOf(content, settlement).Garrison * raids.ScalingRules.MinSourceGarrisonPermille / Permille;
        return (int)Math.Max(raids.MinSourceGarrison, byLevel);
    }

    /// <summary>
    /// The garrison's weight in a raid's strength, in thousandths (24.10.2026, P-67, <see cref="RaidGarrisonDef"/>):
    /// <c>clamp(emptyPermille − soldierPermille × soldiers − skillPermille × Σ skill, minPermille, emptyPermille)</c>, where the
    /// soldiers are the residents of a soldier's profession that are not leaving and the skill is their profession's. A town
    /// without soldiers lures stronger raids, a strong garrison weaker ones. 1000 without a world.
    /// </summary>
    public static int GarrisonPermille(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return Permille;
        }

        RaidGarrisonDef weight = sim.Content.Raids.GarrisonWeight;
        long soldiers = 0;
        long skills = 0;
        ReadOnlySpan<Entities.EntityId> owners = world.Residents.Entities;
        Span<Residents.Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Residents.Resident resident = residents[i];
            ProfessionDef profession = sim.Content.Get<ProfessionDef>(resident.Profession);
            if (resident.State == Residents.ResidentState.Leaving || !Jobs.WorkPriorities.IsSoldier(profession))
            {
                continue;
            }

            int skill = IndexOf(SkillNames.All, profession.Skill);
            soldiers++;
            skills += skill < 0 ? 0 : resident.Skills.Get(skill);
        }

        long permille = weight.EmptyPermille - (soldiers * weight.SoldierPermille) - (skills * weight.SkillPermille);
        return (int)Math.Clamp(permille, weight.MinPermille, weight.EmptyPermille);
    }

    /// <summary>
    /// True during the grace period (FR-WAR-05): before <see cref="FactionTable.GraceUntilTick"/> (day 10 of a new game) or
    /// while the settlement has fewer than <see cref="FactionBalanceDef.GraceResidents"/> residents. Always true before the
    /// table is set up.
    /// </summary>
    public static bool IsInGrace(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        return !world.Factions.IsSetUp || sim.Tick < world.Factions.GraceUntilTick
            || Construction.SettlementPopulation(sim) < sim.Content.Factions.GraceResidents;
    }

    /// <summary>
    /// True when no raid or retaliation was on the map for <paramref name="days"/> game days (none so far, or the last one
    /// ended that long ago) and none is on the map now: the newcomers' "days without raids" (FR-NPC-01, E2).
    /// </summary>
    public static bool RaidFreeFor(Simulation sim, int days)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return true;
        }

        long lastEnd = FactionTable.Never;
        foreach (FactionState state in world.Factions.States)
        {
            lastEnd = Math.Max(lastEnd, state.LastRaidEndTick);
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State is PartyState.Engaged or PartyState.Retreating)
            {
                return false;
            }
        }

        return lastEnd == FactionTable.Never || sim.Tick - lastEnd >= (long)days * sim.Calendar.TicksPerDay;
    }

    /// <summary>
    /// A faction settlement of <paramref name="faction"/> (<paramref name="settlement"/>) was destroyed (slice C6): its
    /// retaliation is planned for a tick 3–7 days ahead (<see cref="RaidBalanceDef.RetaliationMinDays"/>,
    /// <see cref="RaidBalanceDef.RetaliationMaxDays"/>; uniform in ticks from the <c>factions</c> stream) as a
    /// <see cref="PartyState.Scheduled"/> party; at that tick it is decided like a raid with
    /// <see cref="RaidBalanceDef.RetaliationPermille"/> strength and cap. From now on until it ends no other raid gathers.
    /// False (nothing planned, nothing rolled) on the peaceful difficulty, for a faction whose race does not retaliate, or
    /// without a world.
    /// </summary>
    public static bool ScheduleRetaliation(Simulation sim, byte faction, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp || !FactionIds.IsAi(sim.Content, faction)
            || !FactionIds.RaceOf(sim.Content, faction).Retaliates || sim.Content.Raids.DifficultyPermille(sim.Difficulty) == 0)
        {
            return false;
        }

        RaidBalanceDef raids = sim.Content.Raids;
        long ticksPerDay = sim.Calendar.TicksPerDay;
        long min = raids.RetaliationMinDays * ticksPerDay;
        long span = ((raids.RetaliationMaxDays - raids.RetaliationMinDays) * ticksPerDay) + 1;
        long delay = min + (long)(sim.Rng[RngStreamId.Factions].NextUInt64() % (ulong)span);
        FactionTable table = world.Factions;
        int id = table.NextPartyId;
        table.NextPartyId = id + 1;
        table.PartiesList.Add(new PartyRecord(id, faction, PartyKind.Retaliation, settlement, Building.PlayerSettlement, 0, [], PartyState.Scheduled,
            sim.Tick + delay, FactionTable.Never, FactionTable.Never, FactionTable.Never, -1, 0, FactionTable.Never));
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{faction} plans a retaliation for settlement {settlement} at tick {tick}",
            LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("settlement", settlement), LogField.Of("tick", sim.Tick + delay));
        return true;
    }

    /// <summary>True while any party is on its way to the player or on the player's map (not yet home): one raid at a time.</summary>
    public static bool RaidUnderway(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State != PartyState.Returning)
            {
                return true;
            }
        }

        return false;
    }

    // A retaliation is planned or on its way (e2: no other raid until it ends).
    private static bool RetaliationPending(GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind == PartyKind.Retaliation && party.Target == Building.PlayerSettlement && party.State != PartyState.Returning)
            {
                return true;
            }
        }

        return false;
    }

    // The faction has a settlement that is not destroyed: a race without one on this map has nobody to raid with.
    private static bool HasSettlement(GameWorld world, byte faction)
    {
        foreach (SettlementRecord settlement in world.Factions.Settlements)
        {
            if (settlement.Faction == faction && settlement.State != SettlementState.Destroyed)
            {
                return true;
            }
        }

        return false;
    }

    // A party of the faction is gathering, marching or on the map.
    private static bool HasPartyOut(GameWorld world, byte faction)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Faction == faction && party.Target == Building.PlayerSettlement && party.State != PartyState.Returning)
            {
                return true;
            }
        }

        return false;
    }

    // The threshold of a new cycle: angerThreshold × (1000 + r) / 1000, r uniform in ±thresholdSpreadPermille.
    private static int RollThreshold(Simulation sim)
    {
        RaidBalanceDef raids = sim.Content.Raids;
        int spread = raids.ThresholdSpreadPermille;
        int r = sim.Rng[RngStreamId.Factions].NextInt((2 * spread) + 1) - spread;
        return (int)Math.Max(1, (long)raids.AngerThreshold * (Permille + r) / Permille);
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static int WeightOf(WealthWeightsDef weights, ItemDef item) => item.Category switch
    {
        "resource" => weights.Resource,
        ItemCategories.Food => weights.Food,
        "material" => weights.Material,
        ItemCategories.Currency => weights.Currency,
        _ => 1,
    };
}
