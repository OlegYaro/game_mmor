using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Logging;
using Core.Pathfinding;
using Core.Raids;
using Core.Sim;

namespace Core.Factions;

/// <summary>How the hall of a stronghold's chief stands, for the battle's interface (wave 4.14).</summary>
/// <param name="Settlement">The stronghold.</param>
/// <param name="Chief">The chief on the map, or <see cref="EntityId.None"/>.</param>
/// <param name="Hp">His health now (0 off the map).</param>
/// <param name="MaxHp">His full health.</param>
/// <param name="Rallied">He rallied the garrison.</param>
/// <param name="Fleeing">He runs for the back gate.</param>
/// <param name="Fate">What became of him.</param>
/// <param name="Duel">How the duel went.</param>
/// <param name="Chance">The chance of the player's chief in a duel now, in thousandths (-1 while no duel can be called).</param>
public readonly record struct ChiefHallView(int Settlement, EntityId Chief, int Hp, int MaxHp, bool Rallied, bool Fleeing, ChiefFate Fate, ChiefDuel Duel, int Chance);

/// <summary>
/// The hall of a stronghold's chief (concept rework step 4, wave 4.14, A3-33, [предложение] P-342, ADR 0043): the final of the storm of a stronghold
/// in place of its four hours of hold.
/// </summary>
/// <remarks>
/// <para>A settlement whose level is one of <see cref="ChiefHallDef.Levels"/> comes onto the map with its chief (<see cref="ChiefHallDef.Unit"/>, a
/// fighter of its garrison of no power) next to its hall, holding it, unless he already fell, fled or yielded. His fighters within
/// <see cref="ChiefHallDef.AuraTiles"/> strike harder (<see cref="Aura"/>). Under <see cref="ChiefHallDef.RallyBelowPermille"/> of his health he
/// rallies the garrison's melee fighters to the hall once (a stronger aura); under <see cref="ChiefHallDef.FleeBelowPermille"/> he runs for a tile
/// behind the hall, away from the field camp, and is gone once there or after <see cref="ChiefHallDef.EscapeTicks"/> (fled: no banner).
/// Killed, he fell (his banner is the player's).</para>
/// <para>While he runs, and once he fell, fled or yielded, the stronghold's garrison does not hold it up: the plunder or the hold of the take ends
/// at once (<see cref="HoldIsOver"/>) instead of after its hours. The stronghold that falls so is won (<see cref="ChiefHall.Won"/>): the milestone
/// «stronghold taken» of the party is reached (<see cref="HallWon"/>).</para>
/// <para>With the hall surrounded (<see cref="ChiefHallDef.DuelFighters"/> of the campaign within <see cref="ChiefHallDef.DuelRadiusTiles"/> of him)
/// the player's chief may call him out (the campaign's order <c>duel</c>, once a stronghold): the chance (<see cref="DuelChance"/>) comes from the
/// attack and defence of both, their levels and the stronghold chief's wounds; the roll is a hash of the seed, the settlement and the tick. Won,
/// he and his garrison yield (<see cref="PlunderRules.Surrender"/>); lost, the player's chief goes down and leaves the campaign, and the battle
/// goes on.</para>
/// <para>Integers only; the one roll is a hash, no stream is drawn from.</para>
/// </remarks>
public static class ChiefHallRules
{
    /// <summary>The campaign's order of the duel.</summary>
    public const string DuelOrder = "duel";

    /// <summary>Refusal: no chief stands in the target's hall (none in its layout, or he fell, fled, yielded or runs).</summary>
    public const string NoChief = "no_chief";

    /// <summary>Refusal: the chief of this stronghold was already called out.</summary>
    public const string Dueled = "dueled";

    /// <summary>Refusal: too few of the campaign stand around the chief.</summary>
    public const string NotSurrounded = "not_surrounded";

    /// <summary>The duel's reason when the player's chief won.</summary>
    public const string WonReason = "won";

    /// <summary>The duel's reason when the player's chief lost.</summary>
    public const string LostReason = "lost";

    private const int Permille = 1000;
    private const ulong DuelSalt = 0x4348_4945_4644_5545UL; // "CHIEFDUE"

    // Rings searched around the flight's tile for a passable one.
    private const int FleeSearch = 8;

    /// <summary>The definition, or null when the data has no chief's hall.</summary>
    public static ChiefHallDef? Def(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Campaign.ChiefHall;
    }

    /// <summary>True when settlement <paramref name="s"/> is of a level with a chief in its hall.</summary>
    public static bool IsChiefLevel(ContentCatalog content, SettlementRecord s)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Campaign.ChiefHall is not { } def || s.IsStand)
        {
            return false;
        }

        RaceDef race = FactionIds.RaceOf(content, s.Faction);
        foreach (string level in def.Levels)
        {
            if (race.LevelIndexOf(level) == s.Level)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="entity"/> is a chief of a hall (by his unit).</summary>
    public static bool IsChief(Simulation sim, GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        return ChiefUnit(sim) is { } unit && world.Combatants.TryGet(entity, out Combatant c) && c.Unit == unit;
    }

    /// <summary>The chief of materialized settlement <paramref name="s"/> on the map (alive, of its garrison), or <see cref="EntityId.None"/>.</summary>
    public static EntityId ChiefOf(Simulation sim, GameWorld world, SettlementRecord s)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (s.State != SettlementState.Active || ChiefUnit(sim) is not { } unit)
        {
            return EntityId.None;
        }

        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Unit == unit && c.Hp > 0 && c.Faction == s.Faction && sim.Positions.TryGet(owners[i], out Position p)
                && SettlementMaterializer.NearestActive(world, s.Faction, p.TileX, p.TileY) == s.Id)
            {
                return owners[i];
            }
        }

        return EntityId.None;
    }

    /// <summary>True when the hall of a stronghold was won (it fell with its chief fallen, fled or yielded): the party's «stronghold taken».</summary>
    public static bool HallWon(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        foreach (ChiefHall hall in world.Factions.ChiefHalls.Halls)
        {
            if (hall.Won)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when the garrison of <paramref name="camp"/> no longer holds it up: its chief runs, or he fell, fled or yielded (the plunder or the
    /// take's hold ends at once).
    /// </summary>
    public static bool HoldIsOver(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!IsChiefLevel(sim.Content, camp))
        {
            return false;
        }

        ChiefHall hall = world.Factions.ChiefHalls.Of(camp.Id);
        return hall.Fate != ChiefFate.None || hall.FleeUntil > 0;
    }

    /// <summary>True when <paramref name="fighter"/> is the chief of <paramref name="camp"/> on the run (he holds nothing up).</summary>
    internal static bool IsFleeing(Simulation sim, GameWorld world, SettlementRecord camp, EntityId fighter) =>
        world.Factions.ChiefHalls.Of(camp.Id).FleeUntil > 0 && IsChief(sim, world, fighter);

    /// <summary>The view of the hall of <paramref name="settlement"/> for the interface.</summary>
    public static ChiefHallView View(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord s))
        {
            return new ChiefHallView(settlement, EntityId.None, 0, 0, false, false, ChiefFate.None, ChiefDuel.None, -1);
        }

        ChiefHall hall = world.Factions.ChiefHalls.Of(settlement);
        EntityId chief = ChiefOf(sim, world, s);
        int hp = chief != EntityId.None ? world.Combatants.Get(chief).Hp : 0;
        int max = chief != EntityId.None ? Combatants.MaxHp(sim, chief) : 0;
        int chance = chief != EntityId.None && CampaignRules.WhyNotOrder(sim, DuelOrder, -1) is null ? DuelChance(sim, world, chief) : -1;
        return new ChiefHallView(settlement, chief, hp, max, hall.Rallied, hall.FleeUntil > 0, hall.Fate, hall.Duel, chance);
    }

    /// <summary>
    /// The counter of the blow of <paramref name="self"/> with the aura of a chief of its side near (×(1000 + aura)/1000), or
    /// <paramref name="counter"/> as it is.
    /// </summary>
    internal static int Aura(Simulation sim, GameWorld world, EntityId self, int counter)
    {
        if (sim.Content.Campaign.ChiefHall is not { } def || def.AuraTiles <= 0)
        {
            return counter;
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        if (state.AuraTick != sim.Tick)
        {
            Gather(sim, world, def, state);
        }

        if (state.AuraChiefs.Count == 0 || !world.Combatants.TryGet(self, out Combatant c) || !sim.Positions.TryGet(self, out Position p))
        {
            return counter;
        }

        foreach ((EntityId chief, byte faction, int x, int y, int permille) in state.AuraChiefs)
        {
            if (chief != self && faction == c.Faction && permille > 0 && AgentMovement.Distance(p.TileX, p.TileY, x, y) <= def.AuraTiles)
            {
                return (int)((long)counter * (Permille + permille) / Permille);
            }
        }

        return counter;
    }

    /// <summary>Settlement index <paramref name="index"/> just came onto the map with its garrison: its chief takes his place by the hall.</summary>
    internal static void OnMaterialized(Simulation sim, GameWorld world, SettlementRecord s)
    {
        if (s.IsSubjugated || !IsChiefLevel(sim.Content, s) || ChiefUnit(sim) is not { } unit)
        {
            return;
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        ChiefHall hall = state.Of(s.Id);
        if (hall.Fate != ChiefFate.None)
        {
            return; // he fell, fled or yielded: the hall stands empty
        }

        List<int> spots = SettlementMaterializer.WalkingSpots(sim, world, s, hallOnly: true);
        if (spots.Count == 0)
        {
            return;
        }

        int tile = spots[spots.Count / 2];
        EntityId chief = CombatRules.Spawn(sim, unit, s.Faction, tile);
        if (chief == EntityId.None)
        {
            return;
        }

        CombatRules.SetOrder(sim, chief, new CombatOrder(CombatOrderKind.Hold, tile, EntityId.None, CombatStance.Defend, sim.Tick));
        state.Set(hall with { Rallied = false, FleeUntil = 0 }); // a new materialization: he has not rallied nor run yet
        state.AuraTick = -1;
    }

    /// <summary>The halls' part of the <c>factions</c> system, every tick: the chiefs on the map rally, run and get away.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (sim.Content.Campaign.ChiefHall is not { } def)
        {
            return;
        }

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        ChiefHallState state = world.Factions.ChiefHalls;
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.State != SettlementState.Active || s.IsSubjugated || !IsChiefLevel(sim.Content, s))
            {
                continue;
            }

            ChiefHall hall = state.Of(s.Id);
            if (hall.Fate != ChiefFate.None)
            {
                continue;
            }

            EntityId chief = ChiefOf(sim, world, s);
            if (chief == EntityId.None)
            {
                if (hall.FleeUntil > 0)
                {
                    Escape(sim, world, s, EntityId.None); // he ran out of the garrison's reach
                }

                continue;
            }

            if (hall.FleeUntil > 0)
            {
                bool there = world.CombatOrders.TryGet(chief, out CombatOrder order) && order.Kind == CombatOrderKind.Retreat
                    && sim.Positions.TryGet(chief, out Position at) && (at.TileY * world.Size) + at.TileX == order.Tile;
                if (there || sim.Tick >= hall.FleeUntil)
                {
                    Escape(sim, world, s, chief);
                }

                continue;
            }

            int health = Health(sim, world, chief);
            if (!hall.Rallied && health < def.RallyBelowPermille)
            {
                Rally(sim, world, s, chief, def);
                hall = state.Of(s.Id);
            }

            if (health < def.FleeBelowPermille)
            {
                Flee(sim, world, s, chief, def);
            }
        }
    }

    /// <summary>A fighter is killed (called by <see cref="CombatRules"/> while it is in the stores): a chief of a hall fell.</summary>
    internal static void OnKilled(Simulation sim, GameWorld world, EntityId entity, DefId unit, byte faction)
    {
        if (ChiefUnit(sim) is not { } chiefUnit || unit != chiefUnit || !sim.Positions.TryGet(entity, out Position p))
        {
            return;
        }

        int settlement = SettlementMaterializer.NearestActive(world, faction, p.TileX, p.TileY);
        if (settlement == 0)
        {
            return;
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        ChiefHall hall = state.Of(settlement);
        if (hall.Fate != ChiefFate.None)
        {
            return;
        }

        state.Set(hall with { Fate = ChiefFate.Fallen, FleeUntil = 0 });
        state.AuraTick = -1;
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.ChiefFell, settlement, string.Empty, (p.TileY * world.Size) + p.TileX, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The chief of settlement {id} fell in his hall", LogField.Of("id", settlement));
    }

    /// <summary>
    /// Settlement <paramref name="settlement"/> falls (plundered, taken or destroyed): a chief still on the run gets away in the turmoil, and
    /// the hall is won when its chief fell, fled or yielded. Called before the milestones of the fall are counted.
    /// </summary>
    internal static void OnFell(Simulation sim, GameWorld world, int settlement)
    {
        if (sim.Content.Campaign.ChiefHall is null || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord s) || !IsChiefLevel(sim.Content, s))
        {
            return;
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        if (state.Of(settlement) is { Fate: ChiefFate.None, FleeUntil: > 0 })
        {
            Escape(sim, world, s, ChiefOf(sim, world, s));
        }

        ChiefHall hall = state.Of(settlement);
        if (hall.Fate != ChiefFate.None && !hall.Won)
        {
            state.Set(hall with { Won = true });
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The hall of settlement {id} is won ({fate})", LogField.Of("id", settlement),
                LogField.Of("fate", ChiefHallState.FateNames[(int)hall.Fate]));
            Heroes.PartyRules.OnHallWon(sim); // small decision 24: the stronghold is taken for the party's goal
            if (hall.Fate is ChiefFate.Fallen or ChiefFate.Yielded)
            {
                Heroes.WarTrophyRules.OnChiefBanner(sim, world, settlement); // step 4, wave 4.18 (A3-30): his banner and the chief's level
            }
        }
    }

    /// <summary>The garrison of settlement <paramref name="settlement"/> surrenders to the envoys: its chief on the map yields with it.</summary>
    internal static void Yield(Simulation sim, GameWorld world, int settlement)
    {
        if (!StrategicSettlements.TryGet(world, settlement, out SettlementRecord s) || ChiefOf(sim, world, s) is var chief && chief == EntityId.None)
        {
            return;
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        Position p = sim.Positions.Get(chief);
        Remove(sim, world, chief);
        state.Set(state.Of(settlement) with { Fate = ChiefFate.Yielded, FleeUntil = 0 });
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.ChiefYielded, settlement, string.Empty, (p.TileY * world.Size) + p.TileX, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The chief of settlement {id} yields with his garrison", LogField.Of("id", settlement));
    }

    /// <summary>True when the player's chief lost the duel at settlement <paramref name="settlement"/> and left its campaign (the storm goes on without him).</summary>
    internal static bool LostDuelAt(GameWorld world, int settlement) =>
        world.Factions.ChiefHalls.Of(settlement).Duel == ChiefDuel.Lost && !world.PartyMembers.Has(world.HeroEntity);

    /// <summary>Why the campaign <paramref name="party"/> cannot call the target's chief out now, or null (read only).</summary>
    internal static string? WhyNotDuel(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (!CampaignRules.HeroStands(sim, world))
        {
            return CampaignRules.HeroDown;
        }

        if (party.Phase != CampaignPhase.Assault)
        {
            return CampaignRules.NotNow;
        }

        if (sim.Content.Campaign.ChiefHall is not { } def || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord s))
        {
            return NoChief;
        }

        ChiefHall hall = world.Factions.ChiefHalls.Of(s.Id);
        if (hall.Duel != ChiefDuel.None)
        {
            return Dueled;
        }

        EntityId chief = ChiefOf(sim, world, s);
        if (chief == EntityId.None || hall.Fate != ChiefFate.None || hall.FleeUntil > 0)
        {
            return NoChief;
        }

        Position at = sim.Positions.Get(chief);
        int around = 0;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (CombatRules.IsAlive(sim, member) && sim.Positions.TryGet(member, out Position p) && !Siege.SiegeWorks.IsEngine(sim, member)
                && AgentMovement.Distance(p.TileX, p.TileY, at.TileX, at.TileY) <= def.DuelRadiusTiles)
            {
                around++;
            }
        }

        return around < def.DuelFighters ? NotSurrounded : null;
    }

    /// <summary>
    /// The chance of the player's chief against the stronghold's chief <paramref name="chief"/>, in thousandths: the base, plus the points of
    /// attack and defence and the levels he has over him, plus the wounds of the stronghold's chief, within the data's bounds.
    /// </summary>
    public static int DuelChance(Simulation sim, GameWorld world, EntityId chief)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (sim.Content.Campaign.ChiefHall is not { } def || !world.Combatants.TryGet(chief, out Combatant theirs)
            || !world.Combatants.TryGet(world.HeroEntity, out Combatant ours))
        {
            return 0;
        }

        FighterStats hero = WeaponTiers.StatsOf(sim, world.HeroEntity, ours, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        FighterStats them = WeaponTiers.StatsOf(sim, chief, theirs, 0);
        long points = (long)(hero.Attack + hero.Defense - them.Attack - them.Defense) * def.DuelPointPermille;
        long levels = (long)(Heroes.ChiefRules.Level(sim) - def.ChiefLevel) * def.DuelLevelPermille;
        long wounds = (long)(Permille - Health(sim, world, chief)) * def.DuelWoundPermille / Permille;
        long chance = def.DuelBasePermille + points + levels + wounds;
        return (int)Math.Clamp(chance, def.DuelMinPermille, def.DuelMaxPermille);
    }

    /// <summary>The roll of the duel at settlement <paramref name="settlement"/> in tick <paramref name="tick"/>, 0..999 (the seed, the settlement, the tick).</summary>
    internal static int DuelRoll(Simulation sim, int settlement, long tick) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(DuelSalt ^ ((ulong)(uint)settlement * SplitMix64.Gamma) ^ (ulong)tick)) % Permille);

    /// <summary>The duel of the campaign <paramref name="index"/> (checked by <see cref="CampaignRules.WhyNotOrder"/>).</summary>
    internal static void Duel(Simulation sim, GameWorld world, int index) => Duel(sim, world, index, null);

    /// <summary>The duel of the campaign <paramref name="index"/> with the roll <paramref name="fixedRoll"/> (tests), or the hash's when null.</summary>
    internal static void Duel(Simulation sim, GameWorld world, int index, int? fixedRoll)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        int s = world.Factions.SettlementsList.FindIndex(r => r.Id == party.Target);
        SettlementRecord camp = world.Factions.SettlementsList[s];
        EntityId chief = ChiefOf(sim, world, camp);
        Position at = sim.Positions.Get(chief);
        int tile = (at.TileY * world.Size) + at.TileX;
        int chance = DuelChance(sim, world, chief);
        int roll = fixedRoll ?? DuelRoll(sim, camp.Id, sim.Tick);
        bool won = roll < chance;
        ChiefHallState state = world.Factions.ChiefHalls;
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.ChiefDuel, camp.Id, won ? WonReason : LostReason, tile, chance);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The chief calls out the chief of settlement {id}: chance {chance}, roll {roll}, {outcome}",
            LogField.Of("id", camp.Id), LogField.Of("chance", chance), LogField.Of("roll", roll), LogField.Of("outcome", won ? WonReason : LostReason));
        if (won)
        {
            Remove(sim, world, chief);
            state.Set(state.Of(camp.Id) with { Fate = ChiefFate.Yielded, Duel = ChiefDuel.Won, FleeUntil = 0 });
            PlunderRules.Surrender(sim, world, s);
            return;
        }

        // Lost: the player's chief leaves the campaign and goes down (he rises at home after the combat rules' time); the storm goes on.
        state.Set(state.Of(camp.Id) with { Duel = ChiefDuel.Lost });
        EntityId hero = world.HeroEntity;
        world.PartyMembers.Remove(hero);
        CombatRules.Damage(sim, hero, world.Combatants.Get(hero).Hp, chief);
    }

    /// <summary>The developer's helper of <see cref="DevStrongholdCommand"/>; false (with a warning in the log) when refused.</summary>
    internal static bool DevMakeStronghold(Simulation sim, int settlement, int garrison)
    {
        if (sim.World is not { } world || sim.Content.Campaign.ChiefHall is not { } def || garrison < 0)
        {
            return false;
        }

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int at = settlements.FindIndex(s => s.Id == settlement);
        int level = at < 0 ? -1 : def.Levels.Select(l => FactionIds.RaceOf(sim.Content, settlements[at].Faction).LevelIndexOf(l)).FirstOrDefault(l => l >= 0, -1);
        if (at < 0 || level < 0 || settlements[at].IsStand || settlements[at].State is SettlementState.Active or SettlementState.Destroyed)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "dev_stronghold: settlement {id} cannot become a stronghold", LogField.Of("id", settlement));
            return false;
        }

        settlements[at] = settlements[at] with { Level = level, Garrison = garrison };
        return true;
    }

    // The chief's health now, in thousandths of his full health.
    private static int Health(Simulation sim, GameWorld world, EntityId chief)
    {
        int max = Math.Max(1, Combatants.MaxHp(sim, chief));
        return (int)Math.Min(Permille, (long)world.Combatants.Get(chief).Hp * Permille / max);
    }

    // The rally: the garrison's melee fighters within the rally's reach of the hall come to it.
    private static void Rally(Simulation sim, GameWorld world, SettlementRecord s, EntityId chief, ChiefHallDef def)
    {
        List<int> spots = SettlementMaterializer.WalkingSpots(sim, world, s, hallOnly: true);
        Position at = sim.Positions.Get(chief);
        int called = 0;
        if (spots.Count > 0)
        {
            foreach (EntityId fighter in SettlementMaterializer.GarrisonOf(sim, world, s))
            {
                if (fighter == chief || sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit) is not { IsRanged: false, StructuresOnly: false }
                    || !sim.Positions.TryGet(fighter, out Position p) || AgentMovement.Distance(p.TileX, p.TileY, at.TileX, at.TileY) > def.RallyTiles)
                {
                    continue;
                }

                int spot = spots[called % spots.Count];
                if (CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, spot, EntityId.None, CombatStance.Defend, sim.Tick)))
                {
                    world.Movers.Get(fighter) = AgentMovement.TryPlan(sim, world, fighter, spot, 0, sprint: false, out Heroes.Mover planned) ? planned : Heroes.Mover.Idle;
                    called++;
                }
            }
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        state.Set(state.Of(s.Id) with { Rallied = true });
        state.AuraTick = -1;
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.ChiefRallied, s.Id, string.Empty, (at.TileY * world.Size) + at.TileX, called);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The chief of settlement {id} rallies {called} fighters to his hall",
            LogField.Of("id", s.Id), LogField.Of("called", called));
    }

    // The flight: a tile behind the hall, away from the field camp (or the player's land), and the tick he is gone at.
    private static void Flee(Simulation sim, GameWorld world, SettlementRecord s, EntityId chief, ChiefHallDef def)
    {
        (int fromX, int fromY) = (s.X, s.Y + 1);
        if (CampaignRules.TryGet(world, out PartyRecord party) && party.Target == s.Id && party.CampTile >= 0)
        {
            (fromX, fromY) = (party.CampTile % world.Size, party.CampTile / world.Size);
        }
        else if (Construction.GetTerritory(sim) is { } territory)
        {
            (fromX, fromY) = (territory.CenterX, territory.CenterY);
        }

        long dx = s.X - fromX;
        long dy = s.Y - fromY;
        long length = Math.Max(1, RaidParty.ISqrt((dx * dx) + (dy * dy)));
        int tx = (int)(s.X + (dx * def.FleeTiles / length));
        int ty = (int)(s.Y + (dy * def.FleeTiles / length));
        int tile = PassableNear(world, tx, ty);
        if (tile >= 0)
        {
            CombatRules.SetOrder(sim, chief, new CombatOrder(CombatOrderKind.Retreat, tile, EntityId.None, CombatStance.Hold, sim.Tick));
        }

        long until = sim.Tick + def.EscapeTicks;
        ChiefHallState state = world.Factions.ChiefHalls;
        state.Set(state.Of(s.Id) with { FleeUntil = until });
        state.AuraTick = -1;
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.ChiefFleeing, s.Id, string.Empty, tile, until);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The chief of settlement {id} runs for the back gate (gone at tick {until})",
            LogField.Of("id", s.Id), LogField.Of("until", until));
    }

    // He got away: off the map, no banner.
    private static void Escape(Simulation sim, GameWorld world, SettlementRecord s, EntityId chief)
    {
        if (chief != EntityId.None)
        {
            Remove(sim, world, chief);
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        state.Set(state.Of(s.Id) with { Fate = ChiefFate.Fled, FleeUntil = 0 });
        state.AuraTick = -1;
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.ChiefEscaped, s.Id, string.Empty, -1, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The chief of settlement {id} got away", LogField.Of("id", s.Id));
    }

    private static void Remove(Simulation sim, GameWorld world, EntityId chief)
    {
        Projectiles.DropAimedAt(world, chief);
        sim.Entities.Destroy(chief);
        world.Factions.ChiefHalls.AuraTick = -1;
    }

    // The nearest passable tile of the enemy's grid to (x, y), ring by ring; -1 for none.
    private static int PassableNear(GameWorld world, int x, int y)
    {
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        for (int r = 0; r <= FleeSearch; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.Contains(tx, ty) && grid.IsPassable(tx, ty))
                    {
                        return grid.Index(tx, ty);
                    }
                }
            }
        }

        return -1;
    }

    // The chiefs on the map now and their aura, for the blows of this tick.
    private static void Gather(Simulation sim, GameWorld world, ChiefHallDef def, ChiefHallState state)
    {
        state.AuraTick = sim.Tick;
        state.AuraChiefs.Clear();
        if (ChiefUnit(sim) is not { } unit)
        {
            return;
        }

        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Unit != unit || c.Hp <= 0 || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            ChiefHall hall = state.Of(SettlementMaterializer.NearestActive(world, c.Faction, p.TileX, p.TileY));
            int permille = hall.FleeUntil > 0 ? 0 : hall.Rallied ? def.RallyAuraDamagePermille : def.AuraDamagePermille;
            state.AuraChiefs.Add((owners[i], c.Faction, p.TileX, p.TileY, permille));
        }
    }

    private static DefId? ChiefUnit(Simulation sim) =>
        sim.Content.Campaign.ChiefHall is { } def && sim.Content.TryGetId(def.Unit, out DefId unit) ? unit : null;
}
