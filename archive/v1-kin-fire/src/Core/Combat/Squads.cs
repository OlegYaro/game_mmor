using Core.Battle;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The squads of the fight (iteration 2, Б7, 03_combat_design §3.1, §16 п. 3, ADR 0034; format v25): every fighter that fights in a line
/// is in exactly one <see cref="SquadRecord"/> of <see cref="CombatState.Squads"/>. The squads form themselves (<see cref="Update"/>,
/// once in <see cref="CombatBalanceDef.ThinkIntervalTicks"/>): a fighter without one joins the squad of its faction, party, unit and (for
/// a soldier of the player) barracks that has room, or founds a new one, in ascending entity order («казарма = отряд своей роли»); a
/// fighter that is gone leaves its squad every tick (<see cref="Prune"/>). The player regroups its own squads with
/// <see cref="SetSquadCommand"/> (a hotkey 1…9, <see cref="Count"/>; an empty selection forgets it), calls one back from its posts
/// with <see cref="GatherSquadCommand"/> («Собрать отряд», OD-D07, OD-D28) and orders it with <see cref="SquadOrderCommand"/>
/// (<see cref="SquadOrders"/>). A squad whose members stand on the walls and towers or are at their work is «on posts»
/// (<see cref="OnPosts"/>): its morale is not judged until it is gathered. The city is read only through <see cref="IBattleCity"/>.
/// Nothing here rolls.
/// </summary>
public static class Squads
{
    /// <summary>The highest hotkey number (Ctrl+1 to Ctrl+9).</summary>
    public const int Count = 9;

    /// <summary>Rejection of a squad command: the number is not 1 to <see cref="Count"/>.</summary>
    public const string BadNumber = "bad_squad";

    /// <summary>Rejection of a squad command: no squad of the player has that id.</summary>
    public const string NoSquad = "no_squad";

    /// <summary>A fighter skipped by an order or a regrouping: its squad flees and takes no order (<see cref="MoraleState.Routing"/>).</summary>
    public const string Routing = "routing";

    /// <summary>A fighter skipped by a regrouping: it fights in no line (the hero, an engine, a villager not called to arms).</summary>
    public const string NotInLine = "not_in_line";

    /// <summary>Facing of a squad that has nobody to face yet: south (<see cref="PassabilityGrid.DirectionX"/> index 1).</summary>
    internal const byte DefaultFacing = 1;

    /// <summary>Every squad of every faction, by ascending id (empty without a world).</summary>
    public static IReadOnlyList<SquadRecord> All(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? world.Combat.SquadsList : [];
    }

    /// <summary>The player's squads with a hotkey, by ascending number (empty without a world).</summary>
    public static IReadOnlyList<SquadRecord> Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var numbered = new List<SquadRecord>();
        foreach (SquadRecord squad in world.Combat.SquadsList)
        {
            if (squad.Number > 0)
            {
                numbered.Add(squad);
            }
        }

        numbered.Sort((a, b) => a.Number.CompareTo(b.Number));
        return numbered;
    }

    /// <summary>The fighters of the player's squad with hotkey <paramref name="number"/> (empty when there is none).</summary>
    public static IReadOnlyList<EntityId> Members(Simulation sim, int number)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is { } world && number > 0)
        {
            foreach (SquadRecord squad in world.Combat.SquadsList)
            {
                if (squad.Number == number)
                {
                    return squad.Members;
                }
            }
        }

        return [];
    }

    /// <summary>The hotkey number of the squad <paramref name="entity"/> is in, or 0 (no squad, or one without a hotkey).</summary>
    public static int NumberOf(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && TryGet(world, entity, out SquadRecord squad) ? squad.Number : 0;
    }

    /// <summary>The squad <paramref name="entity"/> is in; false for a fighter outside every squad.</summary>
    public static bool TryGet(GameWorld world, EntityId entity, out SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = world.Combat.SquadIndexOf(entity);
        squad = index >= 0 ? world.Combat.SquadsList[index] : null!;
        return index >= 0;
    }

    /// <summary>The squad with id <paramref name="id"/>; false when there is none.</summary>
    public static bool TryGetById(GameWorld world, int id, out SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = IndexOfId(world, id);
        squad = index >= 0 ? world.Combat.SquadsList[index] : null!;
        return index >= 0;
    }

    /// <summary>True while <paramref name="c"/> flees with its broken squad.</summary>
    public static bool IsFleeing(in Combatant c) => (c.Flags & CombatantConditions.Fleeing) != 0;

    /// <summary>True while <paramref name="entity"/> flees with its broken squad.</summary>
    public static bool IsFleeing(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Combatants.TryGet(entity, out Combatant c) && IsFleeing(c);
    }

    /// <summary>
    /// True when <paramref name="self"/> may go for <paramref name="target"/> (03 §3.4): any target that does not flee; a fleeing one, by a
    /// pursuer (<see cref="SquadsDef.PursueUnits"/>), only within <see cref="SquadsDef.PursueTiles"/> of it while the target's squad broke no
    /// more than <see cref="SquadsDef.PursueTicks"/> ago, by anybody else only next to it (a blow in passing). The others let the fleeing go,
    /// and a pursuer gives up once its time ran out, however close it runs.
    /// </summary>
    public static bool MayStrike(Simulation sim, GameWorld world, EntityId self, EntityId target)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Combatants.TryGet(target, out Combatant t) || !IsFleeing(t))
        {
            return true;
        }

        if (!sim.Positions.TryGet(self, out Position a) || !sim.Positions.TryGet(target, out Position b) || !world.Combatants.TryGet(self, out Combatant c))
        {
            return false;
        }

        int distance = AgentMovement.Distance(a.TileX, a.TileY, b.TileX, b.TileY);
        SquadsDef rules = sim.Content.Combat.SquadRules;
        UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
        if (!rules.Pursues(unit.Id))
        {
            // 03 §3.4 limits the chase, not the reach: a shooter looses at a fleeing enemy within its range from where it stands (a
            // tower's bonus included) and does not walk after it; a blow needs the enemy next to it.
            return distance <= (unit.IsRanged ? unit.Range + world.SiegeHooks.RangeBonus(self) : 1);
        }

        if (distance > rules.PursueTiles)
        {
            return false;
        }

        int index = world.Combat.SquadIndexOf(target);
        return index >= 0 && sim.Tick - world.Combat.SquadsList[index].StateTick <= rules.PursueTicks;
    }

    /// <summary>
    /// True when a squad of the player is «on posts» (03 §16 п. 3, OD-D07, OD-D28): a member stands on a wall or a tower without the
    /// squad's order to take the wall, or is a resident at its work (on service: no order of the fight holds it and it
    /// is not called to arms). Its morale is not judged then; «Собрать отряд» brings the members back. A squad that took the wall as a
    /// squad is judged, with the wall's bonus (03 §3.4). The AI has no posts.
    /// </summary>
    public static bool OnPosts(Simulation sim, GameWorld world, SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(squad);
        if (squad.Faction != FactionIds.Player)
        {
            return false;
        }

        IBattleCity city = BattleRules.City(sim);
        foreach (EntityId member in squad.Members)
        {
            if (squad.Order.Kind != SquadOrderKind.TakeWall && sim.Positions.TryGet(member, out Position p)
                && world.SiegeHooks.RaiseAt((p.TileY * world.Size) + p.TileX) > 0)
            {
                return true;
            }

            if (city.IsResident(member) && !world.CombatOrders.Has(member) && !city.IsCalledToArms(member))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True for a squad that is a settlement's own garrison (no party, not the player's): it holds its posts behind its walls and its
    /// morale is not judged (03 §3.1 «гарнизон лагеря»; the camp's defence commander of 3b-2 gives it its orders).
    /// </summary>
    public static bool IsGarrison(SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(squad);
        return squad.Party == SquadRecord.NoParty && squad.Faction != FactionIds.Player;
    }

    /// <summary>
    /// True when the squad holds — by its order (<see cref="SquadOrderKind.Hold"/>), its leader's hold with the stance «hold», or where it
    /// rallied while its orders wait (<see cref="Morale.Waits"/>): a charge into it is no charge (03 §3.2 п. 6).
    /// </summary>
    public static bool Holds(GameWorld world, SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(squad);
        return squad.Order.Kind == SquadOrderKind.Hold
            || (world.CombatOrders.TryGet(squad.Leader, out CombatOrder order)
                && (order is { Kind: CombatOrderKind.Hold, Stance: CombatStance.Hold } || Morale.Waits(world, squad.Leader, order)));
    }

    /// <summary>
    /// The tile a broken squad flees to (03 §3.4): the party's field camp or entry for a party's squad, the barracks of the leader or
    /// the settlement's center for the player's own; -1 when there is none (a garrison, whose morale is not judged; a squad without a
    /// rally point stops fighting where it stands).
    /// </summary>
    public static int RallyTile(Simulation sim, GameWorld world, SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(squad);
        if (squad.Party != SquadRecord.NoParty)
        {
            foreach (PartyRecord party in world.Factions.PartiesList)
            {
                if (party.Id == squad.Party)
                {
                    return party.Kind == PartyKind.Player && party.CampTile >= 0 ? party.CampTile : party.EntryTile;
                }
            }

            return -1;
        }

        if (squad.Faction != FactionIds.Player)
        {
            return -1;
        }

        EntityId barracks = BattleRules.City(sim).HomeBarracksOf(squad.Leader);
        if (barracks != EntityId.None && world.Buildings.TryGet(barracks, out Building building))
        {
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
            return ((building.Y + (height / 2)) * world.Size) + building.X + (width / 2);
        }

        return Siege.SiegeHooks.TryCenterOf(sim, Building.PlayerSettlement, out int cx, out int cy) ? (cy * world.Size) + cx : -1;
    }

    /// <summary>The direction index (0 to 7) of the step (<paramref name="dx"/>, <paramref name="dy"/>), each part −1, 0 or 1; <see cref="DefaultFacing"/> for no step.</summary>
    public static byte DirectionOf(int dx, int dy)
    {
        for (int d = 0; d < PassabilityGrid.DirectionCount; d++)
        {
            if (PassabilityGrid.DirectionX(d) == dx && PassabilityGrid.DirectionY(d) == dy)
            {
                return (byte)d;
            }
        }

        return DefaultFacing;
    }

    /// <summary>The direction index of the facing from tile <paramref name="from"/> towards tile <paramref name="to"/> on a map of <paramref name="size"/>.</summary>
    public static byte FacingTowards(int from, int to, int size)
    {
        (int fx, int fy) = Formations.Facing(from % size, from / size, to % size, to / size);
        return DirectionOf(fx, fy);
    }

    /// <summary>The role a squad led by a fighter of <paramref name="unit"/> fights as.</summary>
    public static SquadType RoleOf(ContentCatalog content, UnitDef unit)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(unit);
        CombatBalanceDef balance = content.Combat;
        if (unit.Engine is not null)
        {
            return SquadType.Engine;
        }

        if (balance.SquadRules.Charges(unit.Id))
        {
            return SquadType.Mounted;
        }

        if (unit.IsRanged)
        {
            return SquadType.Ranged;
        }

        return string.Equals(unit.Id, balance.VillagerUnit, StringComparison.Ordinal) || string.Equals(unit.TargetTag, "militia", StringComparison.Ordinal)
            ? SquadType.Militia
            : SquadType.Melee;
    }

    /// <summary>Executes <see cref="SetSquadCommand"/> (see there).</summary>
    internal static void Set(Simulation sim, int number, UnitSelection units)
    {
        const string Kind = SetSquadCommand.KindName;
        if (!TryBegin(sim, Kind, number, out GameWorld world))
        {
            return;
        }

        if (units.Count > sim.Content.Combat.MaxCommandUnits)
        {
            Reject(sim, world, Kind, CommandOrders.TooManyUnits);
            return;
        }

        int max = sim.Content.Combat.SquadRules.SquadMax;
        var kept = new List<EntityId>(Math.Min(units.Count, max));
        foreach (EntityId unit in units)
        {
            string? why = CommandOrders.WhyNot(sim, world, unit);
            if (why is null && kept.Contains(unit))
            {
                why = CommandOrders.Duplicate;
            }

            if (why is null && !IsEligible(sim, world, unit, world.Combatants.Get(unit)))
            {
                why = NotInLine;
            }

            if (why is null && IsFleeing(world, unit))
            {
                why = Routing;
            }

            if (why is null && kept.Count >= max)
            {
                why = CommandOrders.TooManyUnits; // a squad holds at most squadMax: the rest stay where they are
            }

            if (why is not null)
            {
                world.AddCombatEvent(sim.Tick, CombatEventKind.OrderSkipped, unit, EntityId.None, Kind, why, -1, -1);
                continue;
            }

            kept.Add(unit);
        }

        // The fighters leave the squads they were in; the squad that had this number loses it (its other fighters keep fighting
        // together); the new squad takes the lowest morale of the squads its fighters came from, so a regrouping cures nothing.
        // Step 4 wave 4.6: it also takes the fewest stars of those squads (no fewer than the chief's "regiment_stars"), and none of
        // their battles or kills: a regrouping makes no veterans.
        int morale = MoraleDef.Max;
        int stars = SquadRecordLimits.MaxStars;
        bool fromSquads = false;
        List<SquadRecord> squads = world.Combat.SquadsList;
        for (int i = squads.Count - 1; i >= 0; i--)
        {
            SquadRecord squad = squads[i];
            EntityId[] left = [.. squad.Members.Where(u => !kept.Contains(u))];
            if (left.Length != squad.Members.Count)
            {
                morale = Math.Min(morale, squad.Morale);
                stars = Math.Min(stars, squad.Stars);
                fromSquads = true;
            }

            if (left.Length == 0)
            {
                squads.RemoveAt(i);
                world.Combat.RoutCauses.Remove(squad.Id);
            }
            else if (left.Length != squad.Members.Count || squad.Number == number)
            {
                squads[i] = squad with { Members = left, Number = squad.Number == number ? 0 : squad.Number };
            }
        }

        world.Combat.TouchSquads();
        if (kept.Count > 0)
        {
            MoraleDef rules = sim.Content.Combat.MoraleRules;
            UnitDef leader = sim.Content.Get<UnitDef>(world.Combatants.Get(kept[0]).Unit);
            int floor = Veterans.StartStars(sim);
            int own = fromSquads ? Math.Max(floor, stars) : floor;
            int start = StartMorale(sim, world, kept[0], leader, own, FactionIds.Player);
            int value = fromSquads ? Math.Min(morale, start) : start;
            byte facing = DefaultFacing;
            Add(sim, world, SquadRecord.Formed(world.Combat.NextSquadId, FactionIds.Player, SquadRecord.NoParty, number, RoleOf(sim.Content, leader),
                FormationOf(sim), facing, kept, value, rules.SteadyMin, sim.Tick) with { Stars = own });
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, CommandOrders.LogCategory, "Squad {number}: {count} fighters", LogField.Of("number", number),
            LogField.Of("count", kept.Count));
    }

    /// <summary>
    /// Executes <see cref="GatherSquadCommand"/>: the members of the player's squad <paramref name="id"/> leave their posts (as
    /// <see cref="CommandOrders.Release"/>) and form up around the leader (as a move there); the leader stays; the squad's order is
    /// dropped. Refused for an id that is no squad of the player; a fleeing squad takes no order.
    /// </summary>
    internal static void Gather(Simulation sim, int id)
    {
        const string Kind = GatherSquadCommand.KindName;
        if (!TryOwn(sim, Kind, id, out GameWorld world, out int index))
        {
            return;
        }

        SquadRecord squad = world.Combat.SquadsList[index];
        world.Combat.SquadsList[index] = squad with { Order = SquadOrder.None, Queue = [] };
        CommandOrders.Release(sim, new UnitSelection(squad.Members));
        if (squad.Members.Count > 1 && sim.Positions.TryGet(squad.Leader, out Position at))
        {
            CommandOrders.FormUp(sim, new UnitSelection(squad.Members.Skip(1)), at.TileX, at.TileY);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, CommandOrders.LogCategory, "Squad {id} gathers at its leader", LogField.Of("id", id));
    }

    /// <summary>
    /// The player's squad <paramref name="id"/> for a command of <paramref name="kind"/> (its index in the list); refused (logged, an
    /// event) without a world, for no squad of the player, and for a fleeing one.
    /// </summary>
    internal static bool TryOwn(Simulation sim, string kind, int id, out GameWorld world, out int index)
    {
        index = -1;
        if (sim.World is not { } w)
        {
            world = null!;
            sim.Log.Write(sim.Tick, LogLevel.Warning, CommandOrders.LogCategory, "{kind} ignored: {reason}", LogField.Of("kind", kind),
                LogField.Of("reason", CommandOrders.NoWorld));
            return false;
        }

        world = w;
        index = IndexOfId(world, id);
        if (index < 0 || world.Combat.SquadsList[index].Faction != FactionIds.Player)
        {
            Reject(sim, world, kind, NoSquad);
            return false;
        }

        if (world.Combat.SquadsList[index].IsRouting)
        {
            Reject(sim, world, kind, Routing);
            return false;
        }

        return true;
    }

    /// <summary>
    /// The squads' upkeep of a tick (the combat system, before the fight): the fighters that are gone leave their squads; once in
    /// <see cref="CombatBalanceDef.ThinkIntervalTicks"/> every fighter without a squad gets one; the squads' orders go on.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (world.Combat.SquadsList.Count > 0)
        {
            Prune(sim, world);
        }

        if (sim.Tick % sim.Content.Combat.ThinkIntervalTicks == 0)
        {
            Form(sim, world);
        }

        SquadOrders.Update(sim, world);
    }

    /// <summary>
    /// Drops the fighters that are gone from every squad; a squad left empty is gone. A squad whose members all went into one party (the
    /// player's campaign, a sortie) goes with them: its party is theirs, and so are its rally point and its judgement; a member that went
    /// alone, or came back alone, leaves it and finds a squad of its party at the next think (ADR 0034: the squads of a party are the
    /// squads with its <see cref="SquadRecord.Party"/>). True when anything changed.
    /// </summary>
    /// <remarks>
    /// Step 4 wave 4.6: the members of a veteran regiment of the player (a star, a battle or a kill) that went into one party together leave
    /// it as a detachment at once, a squad of that party with the regiment's stars and counts (with regiments of 24 a campaign takes a part
    /// of one; without this the part started from nothing). Fresh regiments and members coming home find their squads at the next think.
    /// </remarks>
    internal static bool Prune(Simulation sim, GameWorld world)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        bool changed = false;
        List<SquadRecord>? detachments = null;
        for (int i = squads.Count - 1; i >= 0; i--)
        {
            SquadRecord squad = squads[i];
            int shared = SharedParty(world, squad);
            if (shared != squad.Party)
            {
                squads[i] = squad = squad with { Party = shared };
                changed = true;
            }

            bool gone = false;
            foreach (EntityId unit in squad.Members)
            {
                gone |= !IsMember(sim, world, squad, unit);
            }

            if (!gone)
            {
                continue;
            }

            changed = true;
            EntityId[] left = [.. squad.Members.Where(u => IsMember(sim, world, squad, u))];
            if ((!squad.IsPlainSquad || squad.HasTitleFields) && squad.Faction == FactionIds.Player)
            {
                Detach(sim, world, squad, ref detachments);
            }

            if (left.Length == 0)
            {
                squads.RemoveAt(i);
                world.Combat.RoutCauses.Remove(squad.Id);
            }
            else
            {
                squads[i] = squad with { Members = left };
            }
        }

        foreach (SquadRecord detachment in detachments ?? [])
        {
            Add(sim, world, detachment with { Id = world.Combat.NextSquadId });
        }

        if (changed)
        {
            world.Combat.TouchSquads();
        }

        return changed;
    }

    // The members of the veteran `squad` that left it for one party, all of that party together (a squad of up to squadMax each),
    // as detachments of that party with its stars and counts; the ids are given when they are added.
    private static void Detach(Simulation sim, GameWorld world, SquadRecord squad, ref List<SquadRecord>? detachments)
    {
        SquadsDef rules = sim.Content.Combat.SquadRules;
        List<(int Party, EntityId Unit)> away = [];
        foreach (EntityId unit in squad.Members)
        {
            int party = PartyOf(world, unit);
            if (party != SquadRecord.NoParty && party != squad.Party && sim.Entities.IsAlive(unit) && world.Combatants.TryGet(unit, out Combatant c)
                && c.Faction == squad.Faction && IsEligible(sim, world, unit, c) && !IsFleeing(c))
            {
                away.Add((party, unit));
            }
        }

        foreach (IGrouping<int, (int Party, EntityId Unit)> group in away.GroupBy(a => a.Party).OrderBy(g => g.Key))
        {
            EntityId[] members = [.. group.Select(g => g.Unit).Take(rules.SquadMax)];
            UnitDef unit = sim.Content.Get<UnitDef>(world.Combatants.Get(members[0]).Unit);
            SquadRecord detachment = SquadRecord.Formed(0, squad.Faction, group.Key, 0, squad.Role, squad.Formation,
                FirstFacing(sim, world, members[0], group.Key), members, StartMorale(sim, world, members[0], unit, squad.Stars, squad.Faction, squad.BannerLost),
                sim.Content.Combat.MoraleRules.SteadyMin, sim.Tick) with
            {
                Stars = squad.Stars, Battles = squad.Battles, Kills = squad.Kills,
                Title = squad.Title, Hunted = squad.Hunted, BannerLost = squad.BannerLost, Origin = squad.RegimentId, // step 4, wave 4.18 (A3-28)
            };
            (detachments ??= []).Add(detachment);
        }
    }

    /// <summary>
    /// Every fighter that fights in a line and is in no squad joins one (its faction, party, unit and barracks, with room, not
    /// fleeing) or founds a new one, in ascending entity order.
    /// </summary>
    internal static void Form(Simulation sim, GameWorld world)
    {
        CombatState combat = world.Combat;
        SquadsDef rules = sim.Content.Combat.SquadRules;
        MoraleDef morale = sim.Content.Combat.MoraleRules;
        IBattleCity city = BattleRules.City(sim);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            Combatant c = values[i];
            if (combat.SquadIndexOf(entity) >= 0 || !IsEligible(sim, world, entity, c))
            {
                continue;
            }

            int party = world.PartyMembers.TryGet(entity, out PartyMember member) ? member.Party : SquadRecord.NoParty;
            EntityId home = city.HomeBarracksOf(entity);
            int at = FindOpen(sim, world, c.Faction, party, c.Unit, home, rules.SquadMax);
            if (at >= 0)
            {
                SquadRecord squad = combat.SquadsList[at];
                combat.SquadsList[at] = squad with { Members = [.. squad.Members, entity], StartCount = squad.StartCount + 1 };
                combat.TouchSquads();
                continue;
            }

            UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
            byte facing = FirstFacing(sim, world, entity, party);
            int stars = c.Faction == FactionIds.Player ? Veterans.StartStars(sim) : 0; // step 4 wave 4.6: the chief's "regiment_stars"
            Add(sim, world, SquadRecord.Formed(combat.NextSquadId, c.Faction, party, 0, RoleOf(sim.Content, unit), FormationOf(sim), facing, [entity],
                StartMorale(sim, world, entity, unit, stars, c.Faction), morale.SteadyMin, sim.Tick) with { Stars = stars });
        }
    }

    /// <summary>
    /// Checks the squads of a loaded game (after the combatants): every squad must hold living fighters of a line of its faction
    /// whose fleeing flags match its state.
    /// </summary>
    /// <exception cref="ArgumentException">A squad names a fighter that is gone, of another faction, not of a line, or fleeing out of step.</exception>
    internal static void Restore(Simulation sim, GameWorld world)
    {
        foreach (SquadRecord squad in world.Combat.SquadsList)
        {
            foreach (EntityId member in squad.Members)
            {
                if (!sim.Entities.IsAlive(member) || !world.Combatants.TryGet(member, out Combatant c) || c.Faction != squad.Faction || !IsEligible(sim, world, member, c))
                {
                    throw new ArgumentException($"Squad {squad.Id} names {member}, which is no living fighter of a line of faction {squad.Faction}.", nameof(world));
                }

                if (IsFleeing(c) != squad.IsRouting)
                {
                    throw new ArgumentException($"Squad {squad.Id} is {squad.State} but {member} {(IsFleeing(c) ? "flees" : "does not flee")}.", nameof(world));
                }
            }

            if ((squad.Order.TargetSquad >= world.Combat.NextSquadId) || squad.Queue.Count > sim.Content.Combat.SquadRules.QueueMax
                || squad.Queue.Any(o => o.TargetSquad >= world.Combat.NextSquadId))
            {
                throw new ArgumentException($"Squad {squad.Id} is ordered against a squad that never was, or queues too many orders.", nameof(world));
            }

            // Step 4, wave 4.18 (A3-28): a title of the data, and title fields only on a regiment of the player.
            if (squad.HasTitleFields && (!Regiments.IsRegiment(squad) || (squad.Title is not null && Regiments.TitleOf(sim, squad) is null)))
            {
                throw new ArgumentException($"Squad {squad.Id} holds a title, a hunt, a lost banner or an origin but is no regiment with a known title.", nameof(world));
            }
        }

        world.Combat.TouchSquads();
    }

    /// <summary>
    /// Checks saved squads: ids ascending from <see cref="CombatState.FirstSquadId"/> and below <paramref name="nextId"/>, each with 1 to
    /// <paramref name="maxUnits"/> fighters and none in two squads; hotkeys 0 to <see cref="Count"/>, each hotkey once and only on the
    /// player's; known role, formation, order kinds and morale state; morale within its range, ticks not after <paramref name="tick"/>, the
    /// start count not below the members, directions known, a turn with its tick, the queue at most <paramref name="maxQueue"/>. The
    /// first problem, or null.
    /// </summary>
    internal static string? Check(IReadOnlyList<SquadRecord> squads, int nextId, long tick, int maxUnits, int maxQueue)
    {
        if (nextId < CombatState.FirstSquadId)
        {
            return $"next squad id {nextId} is below the first";
        }

        var seen = new HashSet<EntityId>();
        var numbers = new HashSet<int>();
        int previous = CombatState.FirstSquadId - 1;
        foreach (SquadRecord squad in squads)
        {
            if (squad.Id <= previous || squad.Id >= nextId || squad.Members.Count == 0 || squad.Members.Count > maxUnits || !squad.Members.All(seen.Add))
            {
                return $"squad {squad.Id} is out of order, empty, too large or shares a fighter";
            }

            if (squad.Number < 0 || squad.Number > Count || (squad.Number > 0 && (squad.Faction != FactionIds.Player || !numbers.Add(squad.Number))))
            {
                return $"squad {squad.Id} has the hotkey {squad.Number}, which is out of range, taken or not the player's";
            }

            if (squad.Party < SquadRecord.NoParty || squad.Morale < 0 || squad.Morale > MoraleDef.Max || !Enum.IsDefined(squad.State) || !Enum.IsDefined(squad.Role)
                || !Enum.IsDefined(squad.Formation) || squad.StateTick < 0 || squad.StateTick > tick || squad.StartCount < Math.Max(1, squad.Members.Count)
                || squad.Facing >= PassabilityGrid.DirectionCount || squad.TurnFacing >= PassabilityGrid.DirectionCount
                || squad.TurnTick < SquadRecord.Never || squad.TurnTick > tick || squad.IsTurning != (squad.TurnTick != SquadRecord.Never)
                || squad.ChargedTick < SquadRecord.Never || squad.ChargedTick > tick || squad.StruckTick < SquadRecord.Never || squad.StruckTick > tick
                || squad.ChargeTick < SquadRecord.Never || squad.ChargeTick > tick)
            {
                return $"squad {squad.Id} has an invalid party, role, formation, morale, state, tick, start count or facing";
            }

            if (!Enum.IsDefined(squad.Wing) || squad.Stars < 0 || squad.Stars > SquadRecordLimits.MaxStars || squad.Battles < 0 || squad.Kills < 0
                || (squad.Faction != FactionIds.Player && !squad.IsPlainSquad)
                || squad.Hunted < 0 || squad.Origin < 0 || squad.Origin >= squad.Id || squad.Title is { Length: 0 }
                || (squad.Faction != FactionIds.Player && squad.HasTitleFields))
            {
                return $"squad {squad.Id} has an invalid wing, stars, battles or kills, or is no regiment of the player";
            }

            if (squad.Queue.Count > maxQueue || (squad.Order.Kind == SquadOrderKind.None && squad.Queue.Count > 0)
                || CheckOrder(squad.Order, tick) is not null || squad.Queue.Any(o => o.Kind == SquadOrderKind.None || CheckOrder(o, tick) is not null))
            {
                return $"squad {squad.Id} has an invalid order or queue";
            }

            previous = squad.Id;
        }

        return null;
    }

    /// <summary>
    /// True for a fighter that fights in a line: alive, not the hero, not an engine, not a peaceful figure; one with a villager's club
    /// (a resident villager, a dummy of the villager's unit) only while it is called to arms.
    /// </summary>
    internal static bool IsEligible(Simulation sim, GameWorld world, EntityId entity, in Combatant c)
    {
        if (c.Hp <= 0 || world.Heroes.Has(entity) || sim.Content.Get(c.Unit) is not UnitDef { StructuresOnly: false, Flees: false, Engine: null } unit)
        {
            return false;
        }

        bool club = Combatants.IsVillager(sim, entity) || string.Equals(unit.Id, sim.Content.Combat.VillagerUnit, StringComparison.Ordinal);
        return !club || BattleRules.City(sim).IsCalledToArms(entity);
    }

    // The index of the squad with id `id`, or -1 (the list is in id order).
    private static int IndexOfId(GameWorld world, int id)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        int lo = 0;
        int hi = squads.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >>> 1;
            int at = squads[mid].Id;
            if (at == id)
            {
                return mid;
            }

            if (at < id)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return -1;
    }

    // An order of a saved squad: a known kind, the fields its kind needs, its tick not after `tick`.
    private static string? CheckOrder(SquadOrder order, long tick)
    {
        bool fields = order.Kind switch
        {
            SquadOrderKind.None => order == SquadOrder.None,
            SquadOrderKind.Attack => order.TargetSquad > 0,
            SquadOrderKind.Flank => order.TargetSquad > 0,
            SquadOrderKind.Hold or SquadOrderKind.Retreat => order.Tile >= 0,
            SquadOrderKind.TakeWall => order.TargetBuilding != EntityId.None,
            _ => false,
        };
        return fields && order.IssuedTick <= tick && (order.Kind == SquadOrderKind.None || order.IssuedTick >= 0) ? null : "bad order";
    }

    /// <summary>
    /// The start morale a squad led by <paramref name="leader"/> loses to the army's debt (step 2 wave 2.4a, CUT-15 «одна мораль»):
    /// <see cref="MoraleDef.DebtStartPenalty"/> while the leader is a paid soldier of the player and the army is in debt
    /// (<see cref="IBattleCity.IsSoldierInDebt"/>), else 0.
    /// </summary>
    internal static int DebtPenalty(Simulation sim, EntityId leader) =>
        BattleRules.City(sim).IsSoldierInDebt(leader) ? sim.Content.Combat.MoraleRules.DebtStartPenalty : 0;

    /// <summary>
    /// Step 4 wave 4.10 (A3-19): what the campaign of the regiment led by <paramref name="leader"/> takes off its start <paramref name="start"/> —
    /// the hunger's share (positive), or the night camps' gain of a fed army (negative); 0 outside a campaign with a wagon train.
    /// </summary>
    internal static int CampaignPenalty(Simulation sim, EntityId leader, int start) =>
        (int)((long)start * Raids.WagonRules.MoralePermille(sim, leader) / 1000);

    /// <summary>
    /// The start morale of a squad led by <paramref name="entity"/> of <paramref name="unit"/>: the unit's start, more on a wall or a tower
    /// (a garrison behind its wall). The army's debt lowers it when a fight begins (<see cref="Morale.OnFightBegins"/>), not here.
    /// </summary>
    internal static int StartMorale(Simulation sim, GameWorld world, EntityId entity, UnitDef unit, int stars = 0, byte faction = byte.MaxValue,
        bool bannerLost = false)
    {
        MoraleDef rules = sim.Content.Combat.MoraleRules;
        int start = rules.StartOf(unit.Id);
        if (sim.Positions.TryGet(entity, out Position p) && world.SiegeHooks.RaiseAt((p.TileY * world.Size) + p.TileX) > 0)
        {
            start += rules.WallStartBonus;
        }

        // Step 4 wave 4.6: every star of the regiment adds to it; wave 4.18 (A3-28, A3-30): so do the camps' banners, a lost banner takes off.
        return Math.Min(MoraleDef.Max, Veterans.Morale(sim, stars, start, faction, bannerLost));
    }

    // The shape a squad's line takes: the formation of a move (combat.json formations.move), the line without that section.
    private static FormationKind FormationOf(Simulation sim)
    {
        FormationKind kind = Formations.Parse(sim.Content.Combat.Formations?.Move);
        return kind == FormationKind.Blob ? FormationKind.Line : kind;
    }

    // Appends `squad` (its id is the next one) in id order and takes the id.
    private static void Add(Simulation sim, GameWorld world, SquadRecord squad)
    {
        CombatState combat = world.Combat;
        combat.SquadsList.Add(squad);
        combat.NextSquadId = squad.Id + 1;
        combat.TouchSquads();
        if (sim.Log.IsEnabled(LogLevel.Debug))
        {
            sim.Log.Write(sim.Tick, LogLevel.Debug, CombatRules.LogCategory, "Squad {id} of faction {faction} forms with {count} fighters",
                LogField.Of("id", squad.Id), LogField.Of("faction", squad.Faction), LogField.Of("count", squad.Members.Count));
        }
    }

    // The index of a squad without a hotkey of `faction`, `party` and the leader's `unit` and `home` that has room and does not flee, or -1.
    private static int FindOpen(Simulation sim, GameWorld world, byte faction, int party, DefId unit, EntityId home, int max)
    {
        IBattleCity city = BattleRules.City(sim);
        List<SquadRecord> squads = world.Combat.SquadsList;
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            if (squad.Number != 0 || squad.Faction != faction || squad.Party != party || squad.Members.Count >= max || squad.IsRouting
                || !world.Combatants.TryGet(squad.Leader, out Combatant leader) || leader.Unit != unit)
            {
                continue;
            }

            if (city.HomeBarracksOf(squad.Leader) == home)
            {
                return i;
            }
        }

        return -1;
    }

    // A new squad faces its party's target settlement when it has one, else south.
    private static byte FirstFacing(Simulation sim, GameWorld world, EntityId entity, int party)
    {
        if (party == SquadRecord.NoParty || !sim.Positions.TryGet(entity, out Position p))
        {
            return DefaultFacing;
        }

        foreach (PartyRecord record in world.Factions.PartiesList)
        {
            if (record.Id == party && Siege.SiegeHooks.TryCenterOf(sim, record.Target, out int cx, out int cy))
            {
                return FacingTowards((p.TileY * world.Size) + p.TileX, (cy * world.Size) + cx, world.Size);
            }
        }

        return DefaultFacing;
    }

    // A member that still belongs: alive, a fighter of the squad's faction and party that fights in a line.
    private static bool IsMember(Simulation sim, GameWorld world, SquadRecord squad, EntityId unit) =>
        sim.Entities.IsAlive(unit) && world.Combatants.TryGet(unit, out Combatant c) && c.Faction == squad.Faction && PartyOf(world, unit) == squad.Party
        && IsEligible(sim, world, unit, c);

    // The party of `unit`, or none.
    private static int PartyOf(GameWorld world, EntityId unit) => world.PartyMembers.TryGet(unit, out PartyMember member) ? member.Party : SquadRecord.NoParty;

    // The party every living member of `squad` is in; the squad's own when they are in different ones.
    private static int SharedParty(GameWorld world, SquadRecord squad)
    {
        int shared = squad.Party;
        bool first = true;
        foreach (EntityId unit in squad.Members)
        {
            if (!world.Combatants.TryGet(unit, out Combatant c) || c.Hp <= 0)
            {
                continue;
            }

            int party = PartyOf(world, unit);
            if (first)
            {
                (shared, first) = (party, false);
            }
            else if (party != shared)
            {
                return squad.Party;
            }
        }

        return shared;
    }

    private static bool TryBegin(Simulation sim, string kind, int number, out GameWorld world)
    {
        if (sim.World is not { } w)
        {
            world = null!;
            sim.Log.Write(sim.Tick, LogLevel.Warning, CommandOrders.LogCategory, "{kind} ignored: {reason}", LogField.Of("kind", kind),
                LogField.Of("reason", CommandOrders.NoWorld));
            return false;
        }

        world = w;
        if (number is < 1 or > Count)
        {
            Reject(sim, world, kind, BadNumber);
            return false;
        }

        return true;
    }

    /// <summary>Turns a squad command down: a warning in the log and a <see cref="CombatEventKind.CommandRejected"/> event.</summary>
    internal static void Reject(Simulation sim, GameWorld world, string kind, string reason)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, CommandOrders.LogCategory, "{kind} turned down: {reason}", LogField.Of("kind", kind), LogField.Of("reason", reason));
        world.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, reason, -1, -1);
    }
}
