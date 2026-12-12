using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;
using Core.Siege.Engines;

namespace Core.Siege.Assault;

/// <summary>Who and what a commander of an assault leads (iteration 2, Б4): the caller's view of its party.</summary>
/// <param name="Index">The party's index in the faction table.</param>
/// <param name="Members">Its fighters on the map, in entity order (the hero not among them).</param>
/// <param name="Settlement">The settlement stormed.</param>
/// <param name="Defender">The faction that holds it.</param>
/// <param name="Inside">Where the fighters go once they are in (the meeting tiles at the center, the hall's tiles of a camp).</param>
/// <param name="InsideTarget">The building they strike there, or <see cref="EntityId.None"/>.</param>
/// <param name="Personality">The commander's personality (<c>assault.json personalities</c>).</param>
/// <param name="Player">True for the player's own campaign: its ladders are set up by the ladder orders and paid out of the storages, and
/// the commander never sounds the withdrawal (the horn is the player's and the campaign's, <see cref="Raids.CampaignRules"/>).</param>
public sealed record AssaultContext(int Index, IReadOnlyList<EntityId> Members, int Settlement, byte Defender, IReadOnlyList<int> Inside, EntityId InsideTarget,
    AssaultPersonalityDef Personality, bool Player);

/// <summary>
/// The commander of an assault on a fortified settlement (iteration 2, Б4, 03_combat_design §7.1–§7.5): the raids of the AI factions
/// and the player's «Штурм!» alike. It looks at its fronts (<see cref="AssaultFronts"/>) once in <c>assault.json evaluateTicks</c> and at
/// once on its events (losses of <c>reviewLossPermille</c> since the last look, a ladder of the party fell, the gate of its main front
/// broke), rates every front by its tactic (<see cref="AssaultTactics.Score"/>), and strikes at the best — at up to <c>maxFronts</c> of them
/// with a power of <c>multiFrontPowerPermille</c> of the defenders'. A new main front or tactic is taken only when it beats the current one
/// by <c>switchGainPermille</c> and the current one has been held <c>minHoldTicks</c> (no loop «attack — withdraw»), unless the current
/// one is gone (its gate broke: the gate turns into a breach). The fighters get roles (<see cref="PartyMember.Role"/>): the ram is
/// <see cref="PartyRole.Crew"/> and goes only to a gate or a breach, never to the foot of a ladder; a mantlet is a crew too, but a shield:
/// it stands in front of the shooters' post at the main front, never at the gate nor in through a breach, and is no ram for the rating
/// (stream 6-M); the shooters cover their front
/// (<see cref="PartyRole.Cover"/>); <c>reservePermille</c> of the melee power (by the personality's reserve and storm weights) waits at the
/// entry (<see cref="PartyRole.Reserve"/>) and goes into the first front that opens; at a gate the fighters escort the ram
/// (<see cref="PartyRole.RamEscort"/>), at a stretch of wall <c>carriersPerLadder</c> carriers per ladder (up to
/// <c>maxLaddersPerFront</c>) carry ladders and the rest climb (<see cref="PartyRole.Climber"/>), at a breach they go in
/// (<see cref="PartyRole.Breacher"/>). The withdrawal (an AI raid's only): its living power below <c>raids.json retreatPowerPermille</c>
/// (times the personality's withdraw weight) of the defenders at its fronts, or <c>assault.json withdraw.routedPermille</c> of its power
/// routed. Everything it decided lives in <see cref="PartyRecord.Assault"/> and the roles; nothing rolls (ties by tile, then entity).
/// </summary>
public static class AssaultCommander
{
    /// <summary>Withdrawal reason: the defenders at the fronts are too strong.</summary>
    public const string PowerReason = "power";

    /// <summary>Withdrawal reason: too much of the party is routed.</summary>
    public const string RoutedReason = "routed";

    private const int Permille = 1000;

    /// <summary>
    /// The personality of settlement <paramref name="settlement"/> (03_combat_design §7.5: chosen by the seed for the camp, not a coin for
    /// the raid): one of <c>assault.json personalities</c> by weight, from the world seed and the settlement's number alone, so it is the
    /// same before and after a load and needs no save of its own. The player's commander is <c>playerPersonality</c>.
    /// </summary>
    public static AssaultPersonalityDef PersonalityOf(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        AssaultBalanceDef rules = sim.Content.Assault;
        if (settlement == Buildings.Building.PlayerSettlement)
        {
            return rules.PersonalityOf(rules.PlayerPersonality) ?? rules.Personalities[0];
        }

        if (sim.World is { } world)
        {
            settlement = Factions.StrategicSettlements.HomeOf(world, settlement); // step 3b, wave 3б.8: a stand has its camp's character
        }

        int total = rules.Personalities.Sum(p => p.Weight);
        int roll = (int)(SplitMix64.Mix(sim.Seed ^ (ulong)(uint)settlement) % (ulong)Math.Max(1, total));
        foreach (AssaultPersonalityDef personality in rules.Personalities)
        {
            if (roll < personality.Weight)
            {
                return personality;
            }

            roll -= personality.Weight;
        }

        return rules.Personalities[0];
    }

    /// <summary>
    /// One tick of the commander of <paramref name="context"/>'s party (see the class remarks): a look when it is due, then orders by role to
    /// the fighters without the right one, within <paramref name="budget"/> path searches. Returns the reason to withdraw, or null. False in
    /// <paramref name="commanded"/> when the settlement has no front (no fortification): the caller leads as before.
    /// </summary>
    public static string? Command(Simulation sim, AssaultContext context, ref int budget, out bool commanded)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(context);
        GameWorld world = sim.World!;
        PartyRecord party = world.Factions.PartiesList[context.Index];
        AssaultBalanceDef rules = sim.Content.Assault;
        AssaultRecord? record = party.Assault;
        int ladders = LaddersOf(world, party.Id, out _);
        bool due = record is null || sim.Tick - record.ReviewTick >= rules.EvaluateTicks
            || ((long)(record.ReviewCount - context.Members.Count) * Permille >= (long)Math.Max(1, party.InitialCount) * rules.ReviewLossPermille)
            || ladders < record.Ladders || MainGateBroke(sim, world, record);
        List<AssaultFront>? fronts = null;
        string? withdraw = null;
        if (due)
        {
            fronts = AssaultFronts.Of(sim, context.Settlement, context.Defender, party.EntryTile);
            if (fronts.Count == 0)
            {
                commanded = false;
                return null;
            }

            (record, withdraw) = Review(sim, world, context, party, record, fronts, ladders);
            world.Factions.PartiesList[context.Index] = party = party with { Assault = record };
            if (record.Fronts.Count > 0)
            {
                Assign(sim, world, context, record, fronts);
            }
        }

        // No front it can take (only walls and nobody to set a ladder up): the caller leads as without walls.
        commanded = record!.Fronts.Count > 0;
        if (!commanded)
        {
            return withdraw;
        }

        if (withdraw is not null)
        {
            return withdraw;
        }

        Order(sim, world, context, party, record!, ref budget);
        return null;
    }

    // The look: rate the fronts, keep or change the main one by the hysteresis, take more with the advantage, and see whether to withdraw.
    private static (AssaultRecord Record, string? Withdraw) Review(Simulation sim, GameWorld world, AssaultContext context, PartyRecord party,
        AssaultRecord? record, List<AssaultFront> fronts, int ladders)
    {
        AssaultBalanceDef rules = sim.Content.Assault;
        Forces forces = ForcesOf(sim, world, context.Members, context.Player);
        IReadOnlyList<ItemAmountDef> ladderCost = sim.Content.Siege.LadderCost ?? [];
        // Step 4, wave 4.10 (A3-19): a campaign with a wagon train pays out of its siege stock instead.
        bool? train = context.Player && context.Members.Count > 0 ? Raids.WagonRules.TryPay(sim, context.Members[0], ladderCost, spend: false) : null;
        if (context.Player && ladderCost.Count > 0 && !(train ?? Buildings.Construction.CanPay(sim, ladderCost)))
        {
            forces = forces with { Placers = 0 }; // the player's ladders are paid out of the storages: without the wood there are none
        }

        var rated = new List<(AssaultFront Front, AssaultTactic Tactic, long Score)>();
        foreach (AssaultFront front in fronts)
        {
            AssaultTactic tactic = front.Kind switch
            {
                AssaultFrontKind.Gate => AssaultTactic.Gate,
                AssaultFrontKind.Breach => AssaultTactic.Breach,
                _ => forces.Placers > 0 && front.Descend ? AssaultTactic.Escalade : AssaultTactic.None,
            };
            if (tactic != AssaultTactic.None)
            {
                bool standing = tactic == AssaultTactic.Escalade && LadderUpAt(world, party.Id, front, out _);
                rated.Add((front, tactic, AssaultTactics.Score(rules, context.Personality, front, tactic, Eta(sim, front, tactic, forces, standing))));
            }
        }

        // A way in that is open now (a breach, a ladder of the party with its top free) goes before every closed one, whatever their risk:
        // the defenders stand inside whichever way the party comes, and a closed front still has its time to open (step 3a-4: the
        // campaign's ram broke the gate alone while the commander went on carrying ladders from stretch to stretch, and nobody went in).
        var open = new HashSet<int>(rated.Where(r => IsGettingOver(sim, world, context, new AssaultFrontPick(r.Front.Tile, r.Tactic), fronts)).Select(r => r.Front.Tile));
        rated.Sort((a, b) => open.Contains(a.Front.Tile) != open.Contains(b.Front.Tile) ? (open.Contains(a.Front.Tile) ? -1 : 1)
            : a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Front.Tile.CompareTo(b.Front.Tile));
        if (rated.Count == 0)
        {
            rated.AddRange(fronts.Where(f => f.Kind == AssaultFrontKind.Gate).Select(f => (f, AssaultTactic.Gate, 0L)));
        }

        Fortifications.DefendersNear(sim, CenterOf(sim, context.Settlement), context.Defender, world.Size, out int defendersPower);
        // More than one front only with the advantage, and each needs its carriers and a climber at least (no front of one fighter).
        int manned = Math.Max(1, forces.Melee / (rules.CarriersPerLadder + 1));
        int take = rated.Count == 0 ? 0 : (long)forces.Power * Permille >= (long)defendersPower * rules.MultiFrontPowerPermille
            ? Math.Min(Math.Min(rules.MaxFronts, manned), rated.Count) : 1;
        var picks = new List<AssaultFrontPick>();
        AssaultFrontPick main = record?.Main ?? new AssaultFrontPick(-1, AssaultTactic.None);
        int current = rated.FindIndex(r => r.Front.Tile == main.Tile && r.Tactic == main.Tactic);
        // A main front that is open (a ladder of the party stands there with its top free, a breach) is kept while it stays open: the
        // defenders that run to it raise its risk, and without this the commander left the standing ladder for a closed stretch, they
        // followed it there after its hold, and the storm danced from stretch to stretch without ever getting over (step 3a-4, scenario 3:
        // no loop). A ladder whose top a defender stands on lets nobody up: that front is not kept.
        bool openAhead = rated.Count > 0 && open.Contains(rated[0].Front.Tile) && !open.Contains(main.Tile);
        bool keep = current > 0 && !openAhead && (sim.Tick - record!.SinceTick < rules.MinHoldTicks || open.Contains(main.Tile)
            || rated[0].Score * Permille < rated[current].Score * (Permille + (long)rules.SwitchGainPermille));
        if (keep)
        {
            picks.Add(new AssaultFrontPick(rated[current].Front.Tile, rated[current].Tactic));
        }

        foreach ((AssaultFront front, AssaultTactic tactic, _) in rated)
        {
            if (picks.Count < take && !picks.Exists(p => p.Tile == front.Tile))
            {
                picks.Add(new AssaultFrontPick(front.Tile, tactic));
            }
        }

        // 03 §7.2 «ворота прочные, таран есть — Gate с эскортом»: a party with a ram makes the ram's gate its main front, with its share of
        // the melee as the escort; the other chosen fronts stay (step 3a-4: the campaign's ram went to the gate alone while every fighter
        // carried ladders from stretch to stretch, and the full camp was taken 0 of 6; with the gate first 5 of 6). An open way in still
        // goes first.
        if (forces.RamUnit is not null && !picks.Exists(p => p.Tactic is AssaultTactic.Gate or AssaultTactic.Breach)
            && rated.FirstOrDefault(r => r.Tactic is AssaultTactic.Gate or AssaultTactic.Breach) is { Front: not null } gateFront)
        {
            picks.Insert(picks.Count > 0 && open.Contains(picks[0].Tile) ? 1 : 0, new AssaultFrontPick(gateFront.Front.Tile, gateFront.Tactic));
        }

        bool changed = record is not null && picks.Count > 0 && picks[0] != main;
        var next = new AssaultRecord(picks, record is null || changed ? sim.Tick : record.SinceTick, sim.Tick, context.Members.Count, ladders,
            (record?.Switches ?? 0) + (changed ? 1 : 0));
        if (record is null || changed)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, Raids.RaidDecision.LogCategory, "Party {id} storms {settlement}: {tactic} at {tile} ({fronts} fronts, {personality})",
                LogField.Of("id", party.Id), LogField.Of("settlement", context.Settlement), LogField.Of("tactic", AssaultTactics.NameOf(next.Main.Tactic)),
                LogField.Of("tile", next.Main.Tile), LogField.Of("fronts", picks.Count), LogField.Of("personality", context.Personality.Id));
        }

        return (next, context.Player ? null : WithdrawReason(sim, rules, context, forces, fronts, picks));
    }

    // 03 §7.1: the living power below retreatPowerPermille (× the personality's withdraw weight) of the defenders at the chosen fronts, or
    // routedPermille of the power routed.
    private static string? WithdrawReason(Simulation sim, AssaultBalanceDef rules, AssaultContext context, Forces forces, List<AssaultFront> fronts,
        List<AssaultFrontPick> picks)
    {
        long total = forces.Power + forces.Routed;
        if (total > 0 && forces.Routed * Permille >= total * rules.Withdraw.RoutedPermille)
        {
            return RoutedReason;
        }

        long defenders = 0;
        foreach (AssaultFrontPick pick in picks)
        {
            defenders += fronts.Find(f => f.Tile == pick.Tile)?.DefenderPower ?? 0;
        }

        long line = defenders * sim.Content.Raids.RetreatPowerPermille / Permille * AssaultTactics.WeightOf(context.Personality, AssaultTactic.Withdraw) / Permille;
        return (long)forces.Power < line ? PowerReason : null;
    }

    // Ticks until the front lets the party in (03 §7.1 eta): the gate's health at the ram's (or two fighters') blows, the ladder's setting up
    // and the climb (only the climb once a ladder of the party stands there), nothing for a breach. The walk is the score's distance term.
    private static long Eta(Simulation sim, AssaultFront front, AssaultTactic tactic, Forces forces, bool ladderStands)
    {
        SiegeBalanceDef siege = sim.Content.Siege;
        return tactic switch
        {
            AssaultTactic.Gate => (long)front.GateHp * Permille / Math.Max(1, GateBlows(sim, front, forces)),
            AssaultTactic.Escalade => (ladderStands ? 0 : siege.LadderPlaceTicks)
                + ((long)sim.World!.Walls.Layer.RaiseAt(front.Tile) * forces.StepTicks * siege.ClimbStepPermille / Permille),
            _ => 0,
        };
    }

    // Thousandths of the gate's health a tick: the ram's blows, else those of the fighters the gate's front holds, by the common damage
    // formula against the gate's Defense with the counter of the attack on a building (as Fortifications strikes it).
    private static long GateBlows(Simulation sim, AssaultFront front, Forces forces)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        CountersDef counters = balance.Counters;
        int defense = sim.World!.Walls is SiegeHooks hooks ? hooks.DefenseOf(front.Gate)?.Defense ?? 0 : 0;
        long blows = 0;
        foreach (UnitDef unit in forces.RamUnit is { } ram ? [ram] : forces.GateUnits)
        {
            int multiplier = DamageFormula.MultiplierPermille(balance, unit.Attack, defense, counters.Permille(unit.AttackTag, counters.StructureTag));
            blows += (long)(unit.DamageMin + unit.DamageMax) * Permille / 2 * multiplier / Permille / Math.Max(1, unit.CooldownTicks);
        }

        return blows;
    }

    // Hands the roles out for the fronts just chosen: the ram to a gate or a breach, the shooters to cover, the reserve, then the melee
    // round the fronts by their tactic (carriers first at a stretch of wall). A fighter whose role and front stay keeps its order.
    private static void Assign(Simulation sim, GameWorld world, AssaultContext context, AssaultRecord record, List<AssaultFront> fronts)
    {
        AssaultBalanceDef rules = sim.Content.Assault;
        var melee = new List<EntityId>();
        int ladderRoom = 0;
        foreach (AssaultFrontPick pick in record.Fronts)
        {
            ladderRoom += pick.Tactic == AssaultTactic.Escalade ? Math.Min(rules.MaxLaddersPerFront, fronts.Find(f => f.Tile == pick.Tile)?.Walls.Count ?? 0) : 0;
        }

        bool anyOpen = record.Fronts.Any(p => IsOpen(world, context, p, fronts));
        // Step 4, wave 4.11 (AX75): the player's guns get their crews (the last melee fighters), who stand by them instead of storming.
        HashSet<EntityId> crews = context.Player ? [.. Batteries.Crews(sim, world, context.Members).SelectMany(b => b.Crew)] : [];
        foreach (EntityId member in context.Members)
        {
            UnitDef unit = sim.Content.Get<UnitDef>(world.Combatants.Get(member).Unit);
            if (crews.Contains(member))
            {
                SetRole(world, member, PartyRole.Crew);
            }
            else if (unit.Engine is not null)
            {
                SetRole(world, member, PartyRole.Crew);
            }
            else if (unit.IsRanged)
            {
                SetRole(world, member, PartyRole.Cover);
            }
            else
            {
                melee.Add(member);
            }
        }

        // The reserve: the last melee fighters (by entity) up to reservePermille × reserve / storm of the melee; it storms once a front is open.
        int weightStorm = Math.Max(1, AssaultTactics.WeightOf(context.Personality, AssaultTactic.Storm));
        int share = (int)((long)rules.ReservePermille * AssaultTactics.WeightOf(context.Personality, AssaultTactic.Reserve) / weightStorm);
        int reserve = record.Fronts.Count == 0 ? 0 : (int)Math.Min(melee.Count - 1L, (long)melee.Count * share / Permille);
        int carriers = 0;
        for (int k = 0; k < melee.Count; k++)
        {
            EntityId member = melee[k];
            if (k >= melee.Count - reserve && !anyOpen)
            {
                SetRole(world, member, PartyRole.Reserve);
                continue;
            }

            AssaultFrontPick pick = record.Fronts[k % record.Fronts.Count];
            bool placer = sim.Content.Get<UnitDef>(world.Combatants.Get(member).Unit).PlacesLadders;
            PartyRole role = pick.Tactic switch
            {
                AssaultTactic.Gate => PartyRole.RamEscort,
                AssaultTactic.Escalade when placer && carriers < ladderRoom * rules.CarriersPerLadder && !IsOpen(world, context, pick, fronts) => PartyRole.LadderCarrier,
                AssaultTactic.Escalade => PartyRole.Climber,
                _ => PartyRole.Breacher,
            };
            carriers += role == PartyRole.LadderCarrier ? 1 : 0;
            SetRole(world, member, role);
        }
    }

    // Every fighter whose order does not fit its role gets the right one, within the budget of path searches.
    private static void Order(Simulation sim, GameWorld world, AssaultContext context, PartyRecord party, AssaultRecord record, ref int budget)
    {
        if (record.Fronts.Count == 0)
        {
            return;
        }

        AssaultBalanceDef rules = sim.Content.Assault;
        List<AssaultFront> fronts = AssaultFronts.Of(sim, context.Settlement, context.Defender, party.EntryTile, rate: false);
        if (fronts.Count == 0)
        {
            return;
        }

        var carriersAt = new Dictionary<int, int>();
        int shields = 0;
        AssaultFrontPick? opened = null;
        foreach (AssaultFrontPick pick in record.Fronts)
        {
            opened ??= IsOpen(world, context, pick, fronts) ? pick : null;
        }

        // Step 4, wave 4.11 (AX75): the player's guns go to their posts against the ram's front and their crews stand by them (Batteries); before,
        // a catapult walked to the gate like a ram, with nobody by it, and never shot.
        HashSet<EntityId> manned = [];
        if (context.Player)
        {
            List<Battery> batteries = Batteries.Crews(sim, world, context.Members);
            foreach (Battery battery in batteries)
            {
                manned.Add(battery.Gun);
                manned.UnionWith(battery.Crew);
            }

            if (batteries.Count > 0 && budget > 0)
            {
                budget -= Batteries.Lead(sim, world, batteries, GateFront(record, fronts).Tile, party.EntryTile, budget);
            }
        }

        foreach (EntityId member in context.Members)
        {
            if (manned.Contains(member) || !world.PartyMembers.TryGet(member, out PartyMember m) || !CombatRules.IsAlive(sim, member))
            {
                continue;
            }

            bool shield = m.Role == PartyRole.Crew && IsMantlet(sim, world, member);
            AssaultFrontPick pick = shield ? record.Main : PickFor(record, fronts, m.Role, member);
            if (m.Role == PartyRole.Reserve && opened is { } open)
            {
                SetRole(world, member, open.Tactic == AssaultTactic.Escalade ? PartyRole.Climber : open.Tactic == AssaultTactic.Gate ? PartyRole.RamEscort : PartyRole.Breacher);
                m = world.PartyMembers.Get(member);
                pick = open;
            }

            if (budget <= 0)
            {
                continue;
            }

            AssaultFront? front = fronts.Find(f => f.Tile == pick.Tile);
            if (front is null)
            {
                continue;
            }

            if (OrderOne(sim, world, context, party, member, m.Role, front, pick, carriersAt, rules, shield ? shields++ : -1))
            {
                budget--;
            }
        }
    }

    // True when `member` is a mantlet (UnitDef.Engine of Mantlets.Kind): a shield for the shooters, never a crew of the gate.
    private static bool IsMantlet(Simulation sim, GameWorld world, EntityId member) =>
        world.Combatants.TryGet(member, out Combatant c) && sim.Content.Get(c.Unit) is UnitDef { Engine: Mantlets.Kind };

    // The order of one fighter by its role at `front` (`shield`: the mantlet's number among the party's, -1 for the rest); true when a
    // path was searched.
    private static bool OrderOne(Simulation sim, GameWorld world, AssaultContext context, PartyRecord party, EntityId member, PartyRole role, AssaultFront front,
        AssaultFrontPick pick, Dictionary<int, int> carriersAt, AssaultBalanceDef rules, int shield)
    {
        bool has = world.CombatOrders.TryGet(member, out CombatOrder order);
        if (has && order.ByPlayer)
        {
            return false; // the player took this fighter over (03 §7.4): its own order stands
        }

        if (context.Player && has && order.Kind == CombatOrderKind.Attack && CombatRules.IsAlive(sim, order.Target))
        {
            return false; // it hunts a defender left inside (Raids.PlayerRaidRules.Hunt) until that one fell
        }

        int size = world.Size;
        Position p = sim.Positions.Get(member);
        int own = (p.TileY * size) + p.TileX;
        if (shield >= 0)
        {
            return Shield(sim, world, context, party, member, front, has, order, own, shield);
        }

        // A role whose front is of another kind (none of its own among the chosen) acts by that front: an engine waits at the entry while
        // only walls are struck, a carrier or climber at a gate escorts, an escort at a stretch of wall climbs.
        role = (role, front.Kind) switch
        {
            (PartyRole.Crew, AssaultFrontKind.Wall) => PartyRole.Reserve,
            (PartyRole.LadderCarrier or PartyRole.Climber, AssaultFrontKind.Gate) => PartyRole.RamEscort,
            (PartyRole.LadderCarrier or PartyRole.Climber, AssaultFrontKind.Breach) => PartyRole.Breacher,
            (PartyRole.RamEscort or PartyRole.Breacher, AssaultFrontKind.Wall) => PartyRole.Climber,
            _ => role,
        };
        switch (role)
        {
            case PartyRole.Crew or PartyRole.RamEscort:
                if (front.Kind != AssaultFrontKind.Gate)
                {
                    return Inside(sim, world, context, member, has, order);
                }

                return Give(sim, member, has, order, CombatOrderKind.Objective, front.Tile, front.Gate);

            case PartyRole.LadderCarrier:
                return Carry(sim, world, context, party, member, front, carriersAt, rules, has, order, own);

            case PartyRole.Climber:
                // Up its own front's ladder, else any of the party's that stands (the way over the wall is the same): inside from there.
                int wall = LadderUpAt(world, party.Id, front, out int own2) ? own2 : AnyLadderUp(world, party.Id);
                if (wall >= 0 || world.SiegeHooks.RaiseAt(own) >= 2 || Inside(world, context, own))
                {
                    if (context.Player && world.SiegeHooks.RaiseAt(own) < 2 && !Inside(world, context, own) && wall >= 0)
                    {
                        return Give(sim, member, has, order, CombatOrderKind.Ladder, wall, EntityId.None);
                    }

                    return Inside(sim, world, context, member, has, order);
                }

                return Give(sim, member, has, order, CombatOrderKind.Move, StandOff(sim, context, front, ClimberStandOffTiles), EntityId.None);

            case PartyRole.Cover when front.Kind == AssaultFrontKind.Breach:
                return Inside(sim, world, context, member, has, order); // through the breach: they shoot the wall's defenders from inside

            case PartyRole.Cover:
                int reach = sim.Content.Get<UnitDef>(world.Combatants.Get(member).Unit).Range;
                return Give(sim, member, has, order, CombatOrderKind.Objective, CoverTile(sim, world, context, front, reach), EntityId.None);

            case PartyRole.Reserve:
                return Give(sim, member, has, order, CombatOrderKind.Move, party.EntryTile, EntityId.None);

            default:
                return Inside(sim, world, context, member, has, order);
        }
    }

    // A mantlet (03 §6.2, §16 п. 7) is a shield, not a crew of the gate (stream 6-M: sent to the gate it stood on the escort's tiles and
    // went in through the breach with the breachers, who walk slower next to a mantlet that moves): it stands a tile in front of the post of
    // the shooters that cover the main front (CoverTile of the first of them), between it and the front, so the arrows of the wall at the
    // shooters strike the shield (Mantlets.CoverFor: the arc right behind it); the next ones beside the first, by `index`. Without shooters
    // it stands in front of the climbers' wait at a stretch of wall, and at the entry at a gate. At a breach it stays where it is: the
    // shooters go in, the shield does not. (In front of each shooter's own tile instead: 47 soldiers fell in 12 campaigns against 36, see
    // PROGRESS-5-notes, stream 6-M.)
    private static bool Shield(Simulation sim, GameWorld world, AssaultContext context, PartyRecord party, EntityId member, AssaultFront front, bool has,
        CombatOrder order, int own, int index)
    {
        if (front.Kind == AssaultFrontKind.Breach)
        {
            return Give(sim, member, has, order, CombatOrderKind.Move, own, EntityId.None);
        }

        int behind = front.Kind == AssaultFrontKind.Wall ? StandOff(sim, context, front, ClimberStandOffTiles) : -1;
        foreach (EntityId other in context.Members)
        {
            if (world.PartyMembers.TryGet(other, out PartyMember o) && o.Role == PartyRole.Cover && CombatRules.IsAlive(sim, other))
            {
                behind = CoverTile(sim, world, context, front, sim.Content.Get<UnitDef>(world.Combatants.Get(other).Unit).Range);
                break;
            }
        }

        int post = behind < 0 ? party.EntryTile : ShieldPost(world, behind, front.Tile, index);
        return Give(sim, member, has, order, CombatOrderKind.Move, post, EntityId.None);
    }

    // The tile one step from `behind` towards `aim`, moved sideways for the `index`-th shield (0: in line, then right, left, right…); `behind`
    // itself when that tile is not open ground.
    private static int ShieldPost(GameWorld world, int behind, int aim, int index)
    {
        int size = world.Size;
        int bx = behind % size;
        int by = behind / size;
        int dx = Math.Sign((aim % size) - bx);
        int dy = Math.Sign((aim / size) - by);
        int side = index % 2 == 1 ? (index + 1) / 2 : -(index / 2);
        int x = bx + dx - (dy * side);
        int y = by + dy + (dx * side);
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        return grid.Contains(x, y) && grid.IsPassable(x, y) && world.SiegeHooks.RaiseAt((y * size) + x) == 0 ? (y * size) + x : behind;
    }

    // A carrier walks to the foot of its ladder's wall (carriersPerLadder to a wall, the walls of the stretch in turn); on the foot it sets
    // the ladder up (the AI's for nothing, the player's by the ladder order, paid). Once a ladder of the party stands there it climbs.
    private static bool Carry(Simulation sim, GameWorld world, AssaultContext context, PartyRecord party, EntityId member, AssaultFront front,
        Dictionary<int, int> carriersAt, AssaultBalanceDef rules, bool has, CombatOrder order, int own)
    {
        int n = carriersAt.GetValueOrDefault(front.Tile);
        carriersAt[front.Tile] = n + 1;
        int ladders = Math.Max(1, Math.Min(rules.MaxLaddersPerFront, front.Walls.Count));
        int wall = front.Walls[(n / rules.CarriersPerLadder) % ladders];
        if (LadderAt(world, party.Id, wall) is { } ladder && ladder.State == LadderState.Up)
        {
            SetRole(world, member, PartyRole.Climber);
            return false;
        }

        if (context.Player)
        {
            return Give(sim, member, has, order, CombatOrderKind.Ladder, wall, EntityId.None);
        }

        int foot = LadderRules.FootTileOf(sim, wall);
        if (foot < 0)
        {
            SetRole(world, member, PartyRole.Climber);
            return false;
        }

        if (own == foot && !world.Movers.Get(member).IsMoving && LadderAt(world, party.Id, wall) is null)
        {
            if (LadderRules.TryPlace(sim, member, wall) == EntityId.None)
            {
                SetRole(world, member, PartyRole.Climber); // no ladder can stand here (another too near, the ground): climb the others
            }

            return false;
        }

        // The first carrier of a ladder must stand on the foot itself; the second waits beside it in case the first falls.
        bool first = n % rules.CarriersPerLadder == 0;
        if (first && has && order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold && order.Tile != foot)
        {
            CombatRules.SetOrder(sim, member, new CombatOrder(CombatOrderKind.Move, foot, EntityId.None, CombatStance.Aggressive, sim.Tick));
            return true;
        }

        return Give(sim, member, has, order, CombatOrderKind.Move, foot, EntityId.None);
    }

    // Into the settlement: an objective on the tiles inside (the center's meeting tiles, a camp's hall), spread by entity.
    private static bool Inside(Simulation sim, GameWorld world, AssaultContext context, EntityId member, bool has, CombatOrder order)
    {
        if (context.Inside.Count == 0 || (has && order.Kind == CombatOrderKind.Objective && order.Target == context.InsideTarget && context.Inside.Contains(order.Tile)))
        {
            return false;
        }

        int tile = context.Inside[member.Index % context.Inside.Count];
        CombatRules.SetOrder(sim, member, new CombatOrder(CombatOrderKind.Objective, tile, context.InsideTarget, CombatStance.Aggressive, sim.Tick));
        return true;
    }

    private static bool Inside(GameWorld world, AssaultContext context, int own)
    {
        int size = world.Size;
        foreach (int tile in context.Inside)
        {
            if (AgentMovement.Distance(own % size, own / size, tile % size, tile / size) <= InsideReachTiles)
            {
                return true;
            }
        }

        return false;
    }

    // The order `kind` on `tile` unless the fighter has it already (a move that turned into holding there, or on a tile beside it where the
    // one-in-a-tile rule put the post, counts).
    private static bool Give(Simulation sim, EntityId member, bool has, CombatOrder order, CombatOrderKind kind, int tile, EntityId target)
    {
        if (tile < 0)
        {
            return false;
        }

        int size = sim.World!.Size;
        if (has && (order.Tile == tile ? order.Kind == kind || (kind == CombatOrderKind.Move && order.Kind == CombatOrderKind.Hold)
            : kind == CombatOrderKind.Move && order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold && order.Tile >= 0
              && AgentMovement.Distance(order.Tile % size, order.Tile / size, tile % size, tile / size) <= PostDriftTiles))
        {
            return false;
        }

        CombatRules.SetOrder(sim, member, new CombatOrder(kind, tile, target, CombatStance.Aggressive, sim.Tick));
        return true;
    }

    // Within this many tiles of the tiles inside a fighter counts as in (the meeting tiles ring the center): an engine bound, not balance.
    private const int InsideReachTiles = 3;

    // A post the one-in-a-tile rule moved (Combat/Occupancy: the step aside looks 3 rings out) is still the post given.
    private const int PostDriftTiles = 3;

    // The climbers wait this far out from the foot of their stretch (off the foot, which the carrier needs), the shooters cover from farther:
    // where they stand, not balance (the shooters' reach is their unit's range).
    private const int ClimberStandOffTiles = 2;
    private const int CoverStandOffTiles = 3;

    // A tile `tiles` out from the front, away from the settlement: from the foot away from the wall, from a gate away from the center.
    private static int StandOff(Simulation sim, AssaultContext context, AssaultFront front, int tiles)
    {
        int size = sim.World!.Size;
        int from = front.Kind == AssaultFrontKind.Wall ? front.Tile : CenterOf(sim, context.Settlement);
        if (from < 0)
        {
            return front.Approach;
        }

        int ax = front.Approach % size;
        int ay = front.Approach / size;
        int x = Math.Clamp(ax + (Math.Sign(ax - (from % size)) * tiles), 0, size - 1);
        int y = Math.Clamp(ay + (Math.Sign(ay - (from / size)) * tiles), 0, size - 1);
        return (y * size) + x;
    }

    // Where the shooters of a front stand (03 §7.1 Cover: on their reach to the front, shooting the defenders on its wall): the stand-off
    // tile when a line of fire reaches the front's wall top (or gate) from it, else the ground tile outside nearest to it, ring by ring
    // from the front out to the shooter's reach, that has one (step 3a-4: the ladder's ramp, raised a step, stood in the stand-off's line
    // at a corner, and the cover shot nothing for the whole storm). Ties to the lower tile; the stand-off when no tile sees the front.
    private static int CoverTile(Simulation sim, GameWorld world, AssaultContext context, AssaultFront front, int reach)
    {
        int standOff = StandOff(sim, context, front, CoverStandOffTiles);
        int aim = front.Tile;
        ISiegeHooks hooks = world.SiegeHooks;
        if (standOff < 0 || hooks.LineOfFire(standOff, aim))
        {
            return standOff;
        }

        int size = world.Size;
        int center = CenterOf(sim, context.Settlement);
        int ax = aim % size;
        int ay = aim / size;
        int inside = center < 0 ? 0 : AgentMovement.Distance(ax, ay, center % size, center / size);
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        for (int r = CoverStandOffTiles; r <= reach; r++)
        {
            int best = -1;
            long bestKey = long.MaxValue;
            for (int y = ay - r; y <= ay + r; y++)
            {
                for (int x = ax - r; x <= ax + r; x++)
                {
                    int tile = (y * size) + x;
                    if (Math.Max(Math.Abs(x - ax), Math.Abs(y - ay)) != r || !grid.Contains(x, y) || !grid.IsPassable(x, y) || hooks.RaiseAt(tile) != 0
                        || (center >= 0 && AgentMovement.Distance(x, y, center % size, center / size) <= inside))
                    {
                        continue;
                    }

                    long key = ((long)(x - (standOff % size)) * (x - (standOff % size))) + ((long)(y - (standOff / size)) * (y - (standOff / size)));
                    if ((key < bestKey || (key == bestKey && tile < best)) && hooks.LineOfFire(tile, aim))
                    {
                        (best, bestKey) = (tile, key);
                    }
                }
            }

            if (best >= 0)
            {
                return best;
            }
        }

        return standOff;
    }

    // A ladder of the party that stands, by wall tile; -1 without one.
    private static int AnyLadderUp(GameWorld world, int party)
    {
        int best = -1;
        foreach (Ladder ladder in world.Ladders.Values)
        {
            if (ladder.Party == party && ladder.State == LadderState.Up && (best < 0 || ladder.WallTile < best))
            {
                best = ladder.WallTile;
            }
        }

        return best;
    }

    private static void SetRole(GameWorld world, EntityId member, PartyRole role)
    {
        ref PartyMember m = ref world.PartyMembers.Get(member);
        if (m.Role != role)
        {
            m = m with { Role = role };
        }
    }

    // The front of a role: the ram to the first gate or breach (else the nearest gate: never to a ladder), the escort to a gate or breach,
    // the carriers and climbers to a stretch of wall (by entity among several), the breachers to a breach; the rest to the main front.
    private static AssaultFrontPick PickFor(AssaultRecord record, List<AssaultFront> fronts, PartyRole role, EntityId member)
    {
        if (role == PartyRole.Crew)
        {
            return GateFront(record, fronts);
        }

        AssaultTactic[] wanted = role switch
        {
            PartyRole.RamEscort => [AssaultTactic.Gate, AssaultTactic.Breach],
            PartyRole.LadderCarrier or PartyRole.Climber => [AssaultTactic.Escalade],
            PartyRole.Breacher => [AssaultTactic.Breach, AssaultTactic.Gate],
            _ => [],
        };
        var matching = record.Fronts.Where(p => wanted.Contains(p.Tactic)).ToList();
        return matching.Count == 0 ? record.Main : matching[member.Index % matching.Count];
    }

    // The first gate or breach among the chosen fronts, else the gate front nearest to the entry: where the ram goes.
    private static AssaultFrontPick GateFront(AssaultRecord record, List<AssaultFront> fronts)
    {
        foreach (AssaultFrontPick pick in record.Fronts)
        {
            if (pick.Tactic is AssaultTactic.Gate or AssaultTactic.Breach)
            {
                return pick;
            }
        }

        AssaultFront? gate = fronts.Where(f => f.Kind is AssaultFrontKind.Gate or AssaultFrontKind.Breach).OrderBy(f => f.Dist).ThenBy(f => f.Tile).FirstOrDefault();
        return gate is null ? record.Main : new AssaultFrontPick(gate.Tile, gate.Kind == AssaultFrontKind.Gate ? AssaultTactic.Gate : AssaultTactic.Breach);
    }

    // A front is open once the party can get in there: a breach, or a ladder of the party stands at its stretch.
    private static bool IsOpen(GameWorld world, AssaultContext context, AssaultFrontPick pick, List<AssaultFront> fronts)
    {
        AssaultFront? front = fronts.Find(f => f.Tile == pick.Tile);
        return front is not null && (front.Kind == AssaultFrontKind.Breach
            || (front.Kind == AssaultFrontKind.Wall && LadderUpAt(world, world.Factions.PartiesList[context.Index].Id, front, out _)));
    }

    // An open front the party gets over now: a breach, or a ladder of the party standing at the stretch whose top no defender stands on.
    private static bool IsGettingOver(Simulation sim, GameWorld world, AssaultContext context, AssaultFrontPick pick, List<AssaultFront> fronts)
    {
        AssaultFront? front = fronts.Find(f => f.Tile == pick.Tile);
        if (front is null || !IsOpen(world, context, pick, fronts))
        {
            return false;
        }

        if (front.Kind == AssaultFrontKind.Breach)
        {
            return true;
        }

        int party = world.Factions.PartiesList[context.Index].Id;
        foreach (int wall in front.Walls)
        {
            if (LadderAt(world, party, wall) is { State: LadderState.Up } && !HeldFromAbove(sim, world, context.Defender, wall))
            {
                return true;
            }
        }

        return false;
    }

    // True when a living fighter of `defender` stands on `wall` (the top of a ladder).
    private static bool HeldFromAbove(Simulation sim, GameWorld world, byte defender, int wall)
    {
        int size = world.Size;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Faction == defender && values[i].Hp > 0 && sim.Positions.TryGet(owners[i], out Position p) && (p.TileY * size) + p.TileX == wall)
            {
                return true;
            }
        }

        return false;
    }

    private static bool LadderUpAt(GameWorld world, int party, AssaultFront front, out int wall)
    {
        foreach (int tile in front.Walls)
        {
            if (LadderAt(world, party, tile) is { State: LadderState.Up })
            {
                wall = tile;
                return true;
            }
        }

        wall = front.Walls.Count > 0 ? front.Walls[0] : -1;
        return false;
    }

    // The ladder of party `party` leaning on `wall`, or null.
    private static Ladder? LadderAt(GameWorld world, int party, int wall)
    {
        foreach (Ladder ladder in world.Ladders.Values)
        {
            if (ladder.WallTile == wall && ladder.Party == party)
            {
                return ladder;
            }
        }

        return null;
    }

    // The party's ladders (standing or being set up), and how many stand.
    private static int LaddersOf(GameWorld world, int party, out int up)
    {
        int count = 0;
        up = 0;
        foreach (Ladder ladder in world.Ladders.Values)
        {
            if (ladder.Party == party)
            {
                count++;
                up += ladder.State == LadderState.Up ? 1 : 0;
            }
        }

        return count;
    }

    // True when the main front is a gate that is no longer whole (it turns into a breach: a look at once).
    private static bool MainGateBroke(Simulation sim, GameWorld world, AssaultRecord record)
    {
        AssaultFrontPick main = record.Main;
        return main.Tactic == AssaultTactic.Gate && main.Tile >= 0 && world.Walls.Layer.TryGetGate(main.Tile, out EntityId gate, out _) && !world.Walls.IsWhole(gate)
            && sim.Tick > record.ReviewTick;
    }

    private static int CenterOf(Simulation sim, int settlement) =>
        SiegeHooks.TryCenterOf(sim, settlement, out int x, out int y) ? (y * sim.World!.Size) + x : -1;

    // What the party has for the rating: its living power and the power of its routed, the ram's blows on a gate (thousandths of health a
    // tick), two fighters' blows on a gate without one, its ladder carriers and a step of its fighters.
    // Step 4, wave 4.11 (AX75): for the player's campaign a gun (Batteries.IsGun: a catapult, a ballista) is no ram of the rating.
    private static Forces ForcesOf(Simulation sim, GameWorld world, IReadOnlyList<EntityId> members, bool player)
    {
        int power = 0;
        int routed = 0;
        UnitDef? ram = null;
        var gate = new List<UnitDef>();
        int placers = 0;
        int melee = 0;
        int steps = 0;
        int walkers = 0;
        foreach (EntityId member in members)
        {
            if (!world.Combatants.TryGet(member, out Combatant c) || c.Hp <= 0)
            {
                continue;
            }

            UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
            int strength = AssaultTactics.PowerOf(sim.Content, unit);
            if ((c.Flags & CombatantConditions.Fleeing) != 0)
            {
                routed += strength;
                continue;
            }

            power += strength;
            if (unit.Engine is not null)
            {
                bool battery = player && Batteries.IsGun(sim.Content, unit) && EngineRules.HasAmmo(sim, world, member, unit);
                ram ??= unit.Engine == Mantlets.Kind || battery ? null : unit; // a mantlet strikes no gate (stream 6-M)
                continue;
            }

            placers += unit.PlacesLadders ? 1 : 0;
            steps += unit.StepTicks;
            walkers++;
            melee += unit.IsRanged ? 0 : 1;
            if (!unit.IsRanged && gate.Count < sim.Content.Assault.Capacity.Gate)
            {
                gate.Add(unit);
            }
        }

        return new Forces(power, routed, ram, gate, placers, walkers == 0 ? 1 : Math.Max(1, steps / walkers), melee);
    }

    // What the party has: its living power and that of its routed, its ram (the first), the melee fighters the gate's front holds, its
    // ladder carriers and a step of its fighters (ticks).
    private sealed record Forces(int Power, int Routed, UnitDef? RamUnit, IReadOnlyList<UnitDef> GateUnits, int Placers, int StepTicks, int Melee);
}
