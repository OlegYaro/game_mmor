using Core.Battle;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;
using Core.Siege.Assault;

namespace Core.Combat;

/// <summary>The side a blow comes from, against the facing of the target's squad (03_combat_design §3.2 п. 5).</summary>
internal enum HitSide : byte
{
    /// <summary>From the front half: no bonus.</summary>
    Front = 0,

    /// <summary>From the side: +<see cref="SquadsDef.FlankAttackBonus"/> Attack, −<see cref="SquadsDef.FlankMoralePenalty"/> morale.</summary>
    Flank = 1,

    /// <summary>From the back half: +<see cref="SquadsDef.RearAttackBonus"/> Attack, −<see cref="SquadsDef.RearMoralePenalty"/> morale.</summary>
    Rear = 2,
}

/// <summary>
/// The morale of the squads (iteration 2, Б8, 03_combat_design §3.4, §16 п. 1, ADR 0034): an integer 0…1000 per
/// <see cref="SquadRecord"/>, judged once in <see cref="MoraleDef.RecalcTicks"/> ticks (shifted by the squad's id) and at once when a
/// member falls or a blow lands from the side or the back. A squad stands, wavers, breaks and rallies (<see cref="MoraleState"/>); a
/// broken squad's members carry <see cref="CombatantConditions.Fleeing"/>: they fight nobody, take no order, walk to the squad's rally
/// tile (<see cref="Squads.RallyTile"/>) at <see cref="MoraleDef.FleeSpeedPermille"/> of their pace and are chased only by the units of
/// <see cref="SquadsDef.PursueUnits"/>. The facing of a squad (<see cref="SquadRecord.Facing"/>) turns to an attacker it has no frontal
/// contact with in <see cref="SquadsDef.TurnTicks"/> (В7). The garrison of a settlement (<see cref="Squads.IsGarrison"/>) and a squad «on
/// posts» (<see cref="Squads.OnPosts"/>) are not judged. Integers only, no rolls.
/// </summary>
internal static class Morale
{
    /// <summary>Cause of a rout: too many fallen.</summary>
    internal const string CauseLosses = "losses";

    /// <summary>Cause of a rout: blows from the side.</summary>
    internal const string CauseFlank = "flank";

    /// <summary>Cause of a rout: blows from the back.</summary>
    internal const string CauseRear = "rear";

    /// <summary>Cause of a rout: a charge.</summary>
    internal const string CauseCharge = "charge";

    /// <summary>Cause of a rout: outnumbered.</summary>
    internal const string CauseOutnumbered = "outnumbered";

    /// <summary>Cause of a rout: a friendly squad broke near.</summary>
    internal const string CauseFriendRouted = "friend_routed";

    /// <summary>Cause of a rout: the campaign's food ran out (step 4, wave 4.10, A3-19).</summary>
    internal const string CauseHunger = "hunger";

    /// <summary>
    /// The judgement of this tick (the combat system, after <see cref="Squads.Update"/>, in peace too): the turns that are due complete;
    /// every squad whose turn it is weighs the odds around it, the hero and the quiet, and changes state; a broken squad rallies at its
    /// rally tile once its time ran out and no enemy is near. <paramref name="fighting"/> false (no hostile factions on the map) counts
    /// as nobody near.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world, bool fighting)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        if (squads.Count == 0)
        {
            return;
        }

        CombatBalanceDef balance = sim.Content.Combat;
        MoraleDef rules = balance.MoraleRules;
        SquadsDef squadRules = balance.SquadRules;
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            if ((sim.Tick + squad.Id) % rules.RecalcTicks != 0)
            {
                continue;
            }

            if (squad.IsTurning && sim.Tick - squad.TurnTick >= squadRules.TurnTicks)
            {
                squads[i] = squad = squad with { Facing = squad.TurnFacing, TurnTick = SquadRecord.Never };
            }

            if (Squads.IsGarrison(squad) || Squads.OnPosts(sim, world, squad))
            {
                continue;
            }

            Surroundings near = fighting ? Look(sim, world, squad, rules) : Surroundings.Quiet(world, squad);
            if (near.OnWall && squad.Party != SquadRecord.NoParty && squad.Faction == FactionIds.Player && !squad.IsRouting)
            {
                Regiments.OnWall(sim, world, squad); // step 4 wave 4.18 (A3-28): a regiment of a campaign on the enemy's wall
            }

            if (squad.IsRouting)
            {
                TryRally(sim, world, i, near, rules);
                continue;
            }

            // A squad that fights nobody in front of it turns to the enemy its leader fights (В7).
            if (!squad.IsTurning && !near.FrontalContact && near.LeaderTarget != EntityId.None && sim.Positions.TryGet(squad.Leader, out Position lp)
                && sim.Positions.TryGet(near.LeaderTarget, out Position tp))
            {
                Turn(squads, i, Squads.FacingTowards((lp.TileY * world.Size) + lp.TileX, (tp.TileY * world.Size) + tp.TileX, world.Size), sim.Tick);
                squad = squads[i];
            }

            string cause = CauseLosses;
            int delta = 0;
            if ((sim.Tick + squad.Id) % rules.SlowTicks == 0)
            {
                if (near.EnemyPower > 0 && near.EnemyPower * 1000L >= near.OwnPower * (long)rules.OutnumberedPermille)
                {
                    delta -= rules.OutnumberedPenalty;
                    cause = CauseOutnumbered;
                }
                else if (near.HostileNear && near.EnemyPower * 1000L < near.OwnPower * (long)rules.OutnumberingPermille)
                {
                    delta += rules.OutnumberingBonus;
                }

                if (squad.Faction == FactionIds.Player && near.HeroNear)
                {
                    delta += rules.HeroBonus;
                }

                if (near.OnWall && squad.Morale + delta < rules.WallMoraleCap)
                {
                    delta += Math.Min(rules.WallBonus, rules.WallMoraleCap - squad.Morale - delta);
                }

                // The quiet brings a squad back up to its start, the debt's lower start while the army is in debt (step 2 wave 2.4a).
                // Step 4 wave 4.6: the start of a regiment with stars is higher.
                // Step 4 wave 4.10 (A3-19): the hunger of its campaign lowers it, the night camps of a fed army raise it.
                int own = Veterans.Morale(sim, squad.Stars, rules.StartOf(sim.Content.Get(world.Combatants.Get(squad.Leader).Unit).Id), squad.Faction,
                    squad.BannerLost); // step 4 wave 4.18: the camps' banners and a lost banner of its own
                int campaign = Squads.CampaignPenalty(sim, squad.Leader, own);
                int start = Math.Clamp(own - Squads.DebtPenalty(sim, squad.Leader) - campaign, 0, MoraleDef.Max);
                if (!near.Contact && sim.Tick - near.LastDamageTick >= rules.QuietTicks && squad.Morale < start)
                {
                    delta += Math.Min(rules.QuietBonus, start - squad.Morale);
                }
                else if (campaign > 0 && squad.Morale + delta > start)
                {
                    delta = start - squad.Morale; // a hungry army loses heart at once
                    cause = CauseHunger;
                }
            }

            if (delta != 0)
            {
                squads[i] = squad with { Morale = Math.Clamp(squad.Morale + delta, 0, MoraleDef.Max) };
            }

            if (squads[i].State == MoraleState.Rallying)
            {
                TryReturn(sim, world, i, rules);
            }

            Judge(sim, world, i, cause);
        }
    }

    /// <summary>
    /// A fight begins (step 2 wave 2.4a, CUT-15 «одна мораль»: the defence's fight, a campaign's storm, the hero's raid at its camp): while
    /// the army is in debt, every squad of the player in <paramref name="party"/> (<see cref="SquadRecord.NoParty"/>: the squads at home)
    /// led by a paid soldier starts it with at most its start less <see cref="MoraleDef.DebtStartPenalty"/>. Once per fight; a squad already
    /// lower keeps its morale, so it is never taken twice. The quiet brings it back only up to that while the debt lasts (<see cref="Update"/>).
    /// </summary>
    internal static void OnFightBegins(Simulation sim, GameWorld world, int party)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            if (squad.Faction != FactionIds.Player || squad.Party != party || squad.IsRouting || !world.Combatants.TryGet(squad.Leader, out Combatant leader))
            {
                continue;
            }

            // Step 4 wave 4.10 (A3-19): a hungry campaign's regiments start the fight lower too (a fed one's night camps are no penalty here).
            int own = Squads.StartMorale(sim, world, squad.Leader, sim.Content.Get<UnitDef>(leader.Unit), squad.Stars, squad.Faction, squad.BannerLost);
            int penalty = Squads.DebtPenalty(sim, squad.Leader) + Math.Max(0, Squads.CampaignPenalty(sim, squad.Leader, own));
            if (penalty == 0)
            {
                continue;
            }

            int start = Math.Max(0, own - penalty);
            if (squad.Morale > start)
            {
                squads[i] = squad with { Morale = start };
                sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Squad {id} starts the fight in debt with morale {morale}",
                    LogField.Of("id", squad.Id), LogField.Of("morale", start));
            }
        }
    }

    /// <summary>A member of a squad fell (<see cref="CombatRules"/>, before it leaves the stores): its squad loses morale and is judged at once.</summary>
    internal static void OnKilled(Simulation sim, GameWorld world, EntityId entity)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        int index = world.Combat.SquadIndexOf(entity);
        if (index < 0)
        {
            return;
        }

        SquadRecord squad = squads[index];
        if (Squads.IsGarrison(squad) || squad.IsRouting || Squads.OnPosts(sim, world, squad))
        {
            return;
        }

        MoraleDef rules = sim.Content.Combat.MoraleRules;
        int penalty = (rules.LossPenalty / Math.Max(1, squad.StartCount)) + (entity == squad.Leader ? rules.LeaderPenalty : 0);
        squads[index] = squad with { Morale = Math.Max(0, squad.Morale - penalty) };
        Judge(sim, world, index, CauseLosses);
    }

    /// <summary>
    /// A blow of <paramref name="attacker"/> on <paramref name="target"/> lands: the Attack it gains (from the side or the back of the
    /// target's squad of two or more) or loses (a wavering attacker); the target's squad loses morale by the side and turns to the attacker
    /// when it has no frontal contact.
    /// </summary>
    internal static int OnHit(Simulation sim, GameWorld world, EntityId attacker, EntityId target, int attackerTile, int targetTile)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        SquadsDef rules = balance.SquadRules;
        int bonus = 0;
        List<SquadRecord> squads = world.Combat.SquadsList;
        int own = world.Combat.SquadIndexOf(attacker);
        if (own >= 0 && squads[own].State == MoraleState.Wavering)
        {
            bonus -= balance.MoraleRules.WaveringAttackPenalty;
        }

        // A lone fighter is no line: it has no side to be taken in (it turns at once), so a duel stays a duel.
        int index = world.Combat.SquadIndexOf(target);
        if (index < 0 || squads[index].Members.Count < 2)
        {
            return bonus;
        }

        SquadRecord squad = squads[index];
        HitSide side = SideOf(squad.Facing, targetTile, attackerTile, world.Size);
        if (side == HitSide.Front)
        {
            return bonus;
        }

        bonus += side == HitSide.Flank ? rules.FlankAttackBonus : rules.RearAttackBonus;
        if (!Squads.IsGarrison(squad) && !squad.IsRouting && !Squads.OnPosts(sim, world, squad))
        {
            int penalty = side == HitSide.Flank ? rules.FlankMoralePenalty : rules.RearMoralePenalty;
            squads[index] = squad with { Morale = Math.Max(0, squad.Morale - penalty) };
            Judge(sim, world, index, side == HitSide.Flank ? CauseFlank : CauseRear);
            squad = squads[index];
        }

        if (!squad.IsTurning && !squad.IsRouting && !HasFrontalContact(sim, world, squad))
        {
            Turn(squads, index, Squads.FacingTowards(targetTile, attackerTile, world.Size), sim.Tick);
        }

        return bonus;
    }

    /// <summary>
    /// A melee blow of <paramref name="attacker"/> on <paramref name="target"/> lands: whether it is a charge (03 §3.2 п. 6) — a unit of
    /// <see cref="SquadsDef.ChargeUnits"/> whose squad struck no blow for the time a run of <see cref="SquadsDef.ChargeTiles"/> takes it,
    /// not wavering, into a squad that does not hold. The squad charged into loses <see cref="SquadsDef.ChargeMoralePenalty"/> once per
    /// contact. The attacker's squad remembers the blow either way.
    /// </summary>
    internal static bool TryCharge(Simulation sim, GameWorld world, EntityId attacker, EntityId target)
    {
        SquadsDef rules = sim.Content.Combat.SquadRules;
        List<SquadRecord> squads = world.Combat.SquadsList;
        int own = world.Combat.SquadIndexOf(attacker);
        UnitDef unit = sim.Content.Get<UnitDef>(world.Combatants.Get(attacker).Unit);
        if (own < 0)
        {
            return false;
        }

        // The riders that strike in the tick the squad's charge struck charge with it (one volley); a blow later in the fight is none.
        SquadRecord attackers = squads[own];
        bool ran = attackers.StruckTick == SquadRecord.Never || sim.Tick - attackers.StruckTick >= (long)rules.ChargeTiles * unit.StepTicks
            || attackers.ChargeTick == sim.Tick;
        squads[own] = attackers with { StruckTick = sim.Tick };
        if (!ran || !rules.Charges(unit.Id) || attackers.State == MoraleState.Wavering)
        {
            return false;
        }

        int index = world.Combat.SquadIndexOf(target);
        if (index >= 0 && Squads.Holds(world, squads[index]))
        {
            return false;
        }

        squads[own] = squads[own] with { ChargeTick = sim.Tick };
        if (index < 0)
        {
            return true;
        }

        SquadRecord squad = squads[index];

        if (squad.ChargedTick == SquadRecord.Never || sim.Tick - squad.ChargedTick >= rules.ChargeContactTicks)
        {
            bool judged = !Squads.IsGarrison(squad) && !squad.IsRouting && !Squads.OnPosts(sim, world, squad);
            squads[index] = squad with { ChargedTick = sim.Tick, Morale = judged ? Math.Max(0, squad.Morale - rules.ChargeMoralePenalty) : squad.Morale };
            Report(sim, world, CombatEventKind.SquadCharged, own >= 0 ? squads[own].Leader : attacker, squad.Leader, string.Empty);
            if (judged)
            {
                Judge(sim, world, index, CauseCharge);
            }
        }

        return true;
    }

    /// <summary>The rally tile of the squad <paramref name="self"/> is in (<see cref="Squads.RallyTile"/>), or -1.</summary>
    internal static int RallyTileOf(Simulation sim, GameWorld world, EntityId self)
    {
        int index = world.Combat.SquadIndexOf(self);
        return index < 0 ? -1 : Squads.RallyTile(sim, world, world.Combat.SquadsList[index]);
    }

    /// <summary>The pace of <paramref name="entity"/> while it flees: <see cref="MoraleDef.FleeSpeedPermille"/> of <paramref name="rate"/>; unchanged otherwise.</summary>
    internal static int FleeRate(Simulation sim, GameWorld world, EntityId entity, int rate) =>
        world.Combatants.TryGet(entity, out Combatant c) && Squads.IsFleeing(c) && sim.Content.Combat.Morale is { } rules
            ? (int)((long)rate * rules.FleeSpeedPermille / 1000)
            : rate;

    /// <summary>The side of a blow from <paramref name="attackerTile"/> on a fighter at <paramref name="targetTile"/> whose squad faces <paramref name="facing"/>.</summary>
    internal static HitSide SideOf(byte facing, int targetTile, int attackerTile, int size)
    {
        (int ax, int ay) = Formations.Facing(targetTile % size, targetTile / size, attackerTile % size, attackerTile / size);
        int dot = (ax * PassabilityGrid.DirectionX(facing)) + (ay * PassabilityGrid.DirectionY(facing));
        return dot > 0 ? HitSide.Front : dot == 0 ? HitSide.Flank : HitSide.Rear;
    }

    // True when a member fights a target in the front half of the squad's facing.
    private static bool HasFrontalContact(Simulation sim, GameWorld world, SquadRecord squad)
    {
        int size = world.Size;
        foreach (EntityId member in squad.Members)
        {
            if (!world.Combatants.TryGet(member, out Combatant c) || c.Target == EntityId.None || !sim.Positions.TryGet(member, out Position m)
                || !sim.Positions.TryGet(c.Target, out Position t))
            {
                continue;
            }

            if (SideOf(squad.Facing, (m.TileY * size) + m.TileX, (t.TileY * size) + t.TileX, size) == HitSide.Front)
            {
                return true;
            }
        }

        return false;
    }

    private static void Turn(List<SquadRecord> squads, int index, byte towards, long tick)
    {
        SquadRecord squad = squads[index];
        if (towards != squad.Facing)
        {
            squads[index] = squad with { TurnFacing = towards, TurnTick = tick };
        }
    }

    /// <summary>The state of squad <paramref name="index"/> after a change of its morale: a rout below the threshold (lower after a rally), wavering below steady, steady again above.</summary>
    internal static void Judge(Simulation sim, GameWorld world, int index, string cause)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        if (Squads.IsGarrison(squad) || squad.IsRouting)
        {
            return;
        }

        MoraleDef rules = sim.Content.Combat.MoraleRules;
        int routBelow = squad.State == MoraleState.Rallying ? rules.RoutAgainBelow : rules.RoutBelow;
        if (squad.Morale < routBelow)
        {
            Rout(sim, world, index, cause);
        }
        else if (squad.State == MoraleState.Steady && squad.Morale < rules.SteadyMin)
        {
            squads[index] = squad with { State = MoraleState.Wavering, StateTick = sim.Tick };
            Report(sim, world, CombatEventKind.SquadWavering, squad.Leader, EntityId.None, cause);
        }
        else if (squad.State is MoraleState.Wavering or MoraleState.Rallying && squad.Morale >= rules.SteadyMin
            && !(squad.State == MoraleState.Rallying && HoldsAtRally(world, squad)))
        {
            // A rallied squad of the player whose orders wait stands again only by going back to them (TryReturn).
            squads[index] = squad with { State = MoraleState.Steady, StateTick = sim.Tick };
        }
    }

    // The squad breaks: its members flee, the theatre and the view hear of it, the squads near feel it (a friend's loses, an enemy's gains).
    private static void Rout(Simulation sim, GameWorld world, int index, string cause)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        MoraleDef rules = sim.Content.Combat.MoraleRules;
        SquadRecord squad = squads[index] with
        {
            State = MoraleState.Routing, StateTick = sim.Tick, TurnTick = SquadRecord.Never, Order = SquadOrder.None, Queue = [],
        };
        squad = squad with { TurnFacing = squad.Facing };
        squads[index] = squad;
        Regiments.OnRouted(sim, world, index); // step 4 wave 4.18 (A3-28): a regiment of the player that breaks loses its banner
        foreach (EntityId member in squad.Members)
        {
            // It stops what it walked to (the fight's next look at it, CombatRules.Flee, plans its way to the rally point).
            if (world.Combatants.Has(member))
            {
                ref Combatant c = ref world.Combatants.Get(member);
                c = c with { Flags = c.Flags | CombatantConditions.Fleeing, Target = EntityId.None, NextThinkTick = sim.Tick };
            }

            if (world.Movers.TryGet(member, out Mover mover) && mover.IsMoving)
            {
                world.Movers.Get(member) = mover.Halt();
            }
        }

        world.Combat.RoutCauses[squad.Id] = cause;
        Report(sim, world, CombatEventKind.SquadRouted, squad.Leader, EntityId.None, cause);
        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Squad {id} of faction {faction} breaks: {cause}", LogField.Of("id", squad.Id),
            LogField.Of("faction", squad.Faction), LogField.Of("cause", cause));
        (int settlement, BattleSide side) = TheatreOf(world, squad);
        BattleRules.OnRouted(sim, settlement, side, cause);

        if (!sim.Positions.TryGet(squad.Leader, out Position at))
        {
            return;
        }

        var shaken = new List<int>();
        for (int j = 0; j < squads.Count; j++)
        {
            SquadRecord other = squads[j];
            if (j == index || other.IsRouting || Squads.IsGarrison(other) || !sim.Positions.TryGet(other.Leader, out Position op)
                || AgentMovement.Distance(at.TileX, at.TileY, op.TileX, op.TileY) > rules.RoutNearTiles || Squads.OnPosts(sim, world, other))
            {
                continue;
            }

            if (other.Faction == squad.Faction)
            {
                squads[j] = other with { Morale = Math.Max(0, other.Morale - rules.FriendRoutPenalty) };
                shaken.Add(j);
            }
            else if (FactionRules.IsHostile(sim, squad.Faction, other.Faction))
            {
                squads[j] = other with { Morale = Math.Min(MoraleDef.Max, other.Morale + rules.EnemyRoutBonus) };
            }
        }

        foreach (int j in shaken)
        {
            Judge(sim, world, j, CauseFriendRouted);
        }
    }

    // A broken squad whose time ran out, with no enemy near, stands again at the rally morale once its leader stopped running at its rally
    // point (within RallyReachTiles of it, or the rings a crowd there spreads over), or anywhere without one. 25.11.2026 (ADR 0034 «Возврат
    // на пост»): at its rally point it rallies with an enemy near too once CornerTicks more passed — it has nowhere further to run; before, it
    // stood there fleeing, not fighting back, while the enemy holding the ground next to it shot it down (W5F1-3, the test raid).
    private static void TryRally(Simulation sim, GameWorld world, int index, in Surroundings near, MoraleDef rules)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        long fled = sim.Tick - squad.StateTick;
        if (fled < rules.RoutTicks || (world.Movers.TryGet(squad.Leader, out Mover running) && running.IsMoving))
        {
            return;
        }

        int rally = Squads.RallyTile(sim, world, squad);
        if (rally >= 0 && sim.Positions.TryGet(squad.Leader, out Position p)
            && AgentMovement.Distance(p.TileX, p.TileY, rally % world.Size, rally / world.Size) > rules.RallyReachTiles + CombatRules.SeparationRings)
        {
            return;
        }

        if (near.HostileNear && (rally < 0 || fled < (long)rules.RoutTicks + rules.CornerTicks))
        {
            return;
        }

        squads[index] = squad with { State = MoraleState.Rallying, Morale = rules.RallyMorale, StateTick = sim.Tick };
        foreach (EntityId member in squad.Members)
        {
            if (!world.Combatants.Has(member))
            {
                continue;
            }

            // A squad of the player keeps its orders: its posts wait while it holds where it rallied (Waits, TryReturn); a storm the
            // player ordered goes on at once (wave 5-F1, W3B4-4). The AI's commanders give their own fighters their next orders.
            ref Combatant c = ref world.Combatants.Get(member);
            c = c with { Flags = c.Flags & ~CombatantConditions.Fleeing, NextThinkTick = sim.Tick };
        }

        Report(sim, world, CombatEventKind.SquadRallied, squad.Leader, EntityId.None, string.Empty);
        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Squad {id} of faction {faction} rallies", LogField.Of("id", squad.Id),
            LogField.Of("faction", squad.Faction));
    }

    /// <summary>
    /// True when <paramref name="order"/> of <paramref name="member"/> waits (25.11.2026, ADR 0034 «Возврат на пост»): the member's squad of
    /// the player rallied and holds where it rallied, fighting only what comes within reach, until it goes back (<see cref="TryReturn"/>).
    /// Every order waits — a post of the alarm, a stand or the player, a chase — but a storm the player ordered (it goes on, wave 5-F1) and an
    /// order the player gave since the rally (the player knows best).
    /// </summary>
    internal static bool Waits(GameWorld world, EntityId member, in CombatOrder order)
    {
        int index = world.Combat.SquadIndexOf(member);
        return index >= 0 && Waits(world.Combat.SquadsList[index], order);
    }

    private static bool Waits(SquadRecord squad, in CombatOrder order) =>
        squad.Faction == FactionIds.Player && squad.State == MoraleState.Rallying && !IsPlayersStorm(order)
        && !(order.ByPlayer && order.IssuedTick >= squad.StateTick);

    // True when a member of the rallied squad holds an order that waits (Waits): the squad holds where it rallied.
    private static bool HoldsAtRally(GameWorld world, SquadRecord squad) => FirstWaiting(world, squad, out _, out _);

    // The first member (in slot order) whose order waits, with that order; false when none waits.
    private static bool FirstWaiting(GameWorld world, SquadRecord squad, out EntityId member, out CombatOrder order)
    {
        if (squad.Faction == FactionIds.Player && squad.State == MoraleState.Rallying)
        {
            foreach (EntityId m in squad.Members)
            {
                if (world.CombatOrders.TryGet(m, out order) && Waits(squad, order))
                {
                    member = m;
                    return true;
                }
            }
        }

        (member, order) = (EntityId.None, default);
        return false;
    }

    // The tile a waiting `order` of `member` would take it back to: the attacked enemy's, the hero's for a follower, the order's own tile,
    // or the member's tile when there is none of these; -1 without any.
    private static int PostOf(Simulation sim, GameWorld world, EntityId member, in CombatOrder order)
    {
        EntityId toward = order.Kind switch
        {
            CombatOrderKind.Attack => order.Target,
            CombatOrderKind.Follow => world.HeroEntity,
            _ => EntityId.None,
        };
        int size = world.Size;
        if (toward != EntityId.None && sim.Positions.TryGet(toward, out Position t))
        {
            return (t.TileY * size) + t.TileX;
        }

        if (order.Kind is not (CombatOrderKind.Attack or CombatOrderKind.Follow) && order.Tile >= 0)
        {
            return order.Tile;
        }

        return sim.Positions.TryGet(member, out Position own) ? (own.TileY * size) + own.TileX : -1;
    }

    // 25.11.2026 (ADR 0034 «Возврат на пост»): a rallied squad of the player whose orders wait goes back to them once its morale is at
    // ReturnMorale and the enemy within OddsRadiusTiles of its post is at most ReturnOddsPermille of the power it brings there (its members and
    // the friends standing there): it stands again (or wavers below SteadyMin) and its posts pull it back into the fight. Before, it held where
    // it rallied for good — a rallied garrison gave up the town (W3B4-5, W5F1-3).
    private static void TryReturn(Simulation sim, GameWorld world, int index, MoraleDef rules)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        if (squad.Morale < rules.ReturnMorale || !FirstWaiting(world, squad, out EntityId member, out CombatOrder order))
        {
            return;
        }

        int post = PostOf(sim, world, member, order);
        if (post < 0)
        {
            return;
        }

        (long own, long enemy) = OddsAt(sim, world, squad, post, rules.OddsRadiusTiles);
        if (enemy * 1000L > own * rules.ReturnOddsPermille)
        {
            return;
        }

        squads[index] = squad with { State = squad.Morale >= rules.SteadyMin ? MoraleState.Steady : MoraleState.Wavering, StateTick = sim.Tick };
        foreach (EntityId m in squad.Members)
        {
            if (world.Combatants.Has(m))
            {
                ref Combatant c = ref world.Combatants.Get(m);
                c = c with { NextThinkTick = sim.Tick };
            }
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Squad {id} of faction {faction} goes back to its posts ({own} against {enemy})",
            LogField.Of("id", squad.Id), LogField.Of("faction", squad.Faction), LogField.Of("own", own), LogField.Of("enemy", enemy));
    }

    // The powers at `post`: the squad's living members wherever they stand, and the fighters within `radius` of it that do not flee — the
    // squad's friends on its side, the hostile ones on the other.
    private static (long Own, long Enemy) OddsAt(Simulation sim, GameWorld world, SquadRecord squad, int post, int radius)
    {
        int size = world.Size;
        long own = 0;
        long enemy = 0;
        foreach (EntityId member in squad.Members)
        {
            if (world.Combatants.TryGet(member, out Combatant m) && m.Hp > 0)
            {
                own += AssaultTactics.PowerOf(sim.Content, sim.Content.Get<UnitDef>(m.Unit));
            }
        }

        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0 || Squads.IsFleeing(c)
                || squad.Has(owners[i]) || !sim.Positions.TryGet(owners[i], out Position p)
                || AgentMovement.Distance(post % size, post / size, p.TileX, p.TileY) > radius)
            {
                continue;
            }

            if (c.Faction == squad.Faction)
            {
                own += AssaultTactics.PowerOf(sim.Content, sim.Content.Get<UnitDef>(c.Unit));
            }
            else if (FactionRules.IsHostile(sim, squad.Faction, c.Faction))
            {
                enemy += AssaultTactics.PowerOf(sim.Content, sim.Content.Get<UnitDef>(c.Unit));
            }
        }

        return (own, enemy);
    }

    // An order of the player that storms: to a gate (CommandBreach), a ladder, an attack on an enemy, or the aggressive «hold» a storm ends
    // in once its gate broke or its ladder was climbed (LadderOrders).
    private static bool IsPlayersStorm(in CombatOrder order) =>
        order.ByPlayer && (order.Kind is CombatOrderKind.Objective or CombatOrderKind.Ladder or CombatOrderKind.Attack || order.Stance == CombatStance.Aggressive);

    // What stands around the squad's leader: the powers of both sides within the odds radius, whether an enemy or the hero is near,
    // whether a member fights (and in front), the last tick a member was hurt.
    private static Surroundings Look(Simulation sim, GameWorld world, SquadRecord squad, MoraleDef rules)
    {
        if (!sim.Positions.TryGet(squad.Leader, out Position at))
        {
            return Surroundings.Quiet(world, squad);
        }

        int size = world.Size;
        long own = 0;
        long enemy = 0;
        bool hostileNear = false;
        bool heroNear = false;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0 || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            int distance = AgentMovement.Distance(at.TileX, at.TileY, p.TileX, p.TileY);
            if (owners[i] == world.HeroEntity && distance <= rules.HeroRadiusTiles)
            {
                heroNear = true;
            }

            if (distance > rules.OddsRadiusTiles)
            {
                continue;
            }

            UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
            if (c.Faction == squad.Faction)
            {
                own += Squads.IsFleeing(c) ? 0 : AssaultTactics.PowerOf(sim.Content, unit);
            }
            else if (FactionRules.IsHostile(sim, squad.Faction, c.Faction))
            {
                hostileNear = true;
                enemy += Squads.IsFleeing(c) ? 0 : AssaultTactics.PowerOf(sim.Content, unit);
            }
        }

        bool contact = hostileNear;
        bool frontal = false;
        long lastDamage = Combatant.NeverDamaged;
        EntityId leaderTarget = world.Combatants.TryGet(squad.Leader, out Combatant leader) ? leader.Target : EntityId.None;
        foreach (EntityId member in squad.Members)
        {
            if (!world.Combatants.TryGet(member, out Combatant c))
            {
                continue;
            }

            lastDamage = Math.Max(lastDamage, c.LastDamageTick);
            if (c.Target == EntityId.None || !sim.Positions.TryGet(member, out Position m) || !sim.Positions.TryGet(c.Target, out Position t))
            {
                continue;
            }

            contact = true;
            frontal |= SideOf(squad.Facing, (m.TileY * size) + m.TileX, (t.TileY * size) + t.TileX, size) == HitSide.Front;
        }

        bool onWall = world.SiegeHooks.RaiseAt((at.TileY * size) + at.TileX) > 0;
        return new Surroundings(own, enemy, hostileNear, heroNear, contact, frontal, lastDamage, leaderTarget, onWall);
    }

    // The theatre a rout is written to: the campaign's target for the player's campaign (the player attacks), else the player's own place.
    private static (int Settlement, BattleSide Side) TheatreOf(GameWorld world, SquadRecord squad)
    {
        if (squad.Party != SquadRecord.NoParty)
        {
            foreach (PartyRecord party in world.Factions.PartiesList)
            {
                if (party.Id == squad.Party && party.Kind == PartyKind.Player)
                {
                    return (party.Target, BattleSide.Attacker);
                }
            }
        }

        return (BattleSetup.None, squad.Faction == FactionIds.Player ? BattleSide.Defender : BattleSide.Attacker);
    }

    private static void Report(Simulation sim, GameWorld world, CombatEventKind kind, EntityId subject, EntityId other, string reason)
    {
        bool placed = sim.Positions.TryGet(subject, out Position p);
        world.AddCombatEvent(sim.Tick, kind, subject, other, string.Empty, reason, placed ? p.TileX : -1, placed ? p.TileY : -1);
    }

    // What a squad sees around it this tick.
    private readonly record struct Surroundings(long OwnPower, long EnemyPower, bool HostileNear, bool HeroNear, bool Contact, bool FrontalContact,
        long LastDamageTick, EntityId LeaderTarget, bool OnWall = false)
    {
        /// <summary>Nobody near; the members' last hurt still counts for the quiet.</summary>
        public static Surroundings Quiet(GameWorld world, SquadRecord squad)
        {
            long lastDamage = Combatant.NeverDamaged;
            foreach (EntityId member in squad.Members)
            {
                if (world.Combatants.TryGet(member, out Combatant c))
                {
                    lastDamage = Math.Max(lastDamage, c.LastDamageTick);
                }
            }

            return new Surroundings(0, 0, false, false, false, false, lastDamage, EntityId.None);
        }
    }
}
