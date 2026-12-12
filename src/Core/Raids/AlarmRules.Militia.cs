using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// What calling the militia costs, as the game shows it before the call (wave 2b, 03_plan §D п. 3: «−N работников на время, ≈X
/// часов, риск гибели»). Read only.
/// </summary>
/// <param name="Count">How many villagers the call would take (0 when it cannot be made).</param>
/// <param name="Eligible">Villagers who could be called (healthy enough, in the settlement, not soldiers).</param>
/// <param name="Residents">Residents of the settlement (newcomers and leavers not counted).</param>
/// <param name="Cap">The share of the residents the call may take at most (<see cref="MilitiaDef.SharePermille"/>).</param>
/// <param name="ReturnTicks">
/// About how long they stay away: until the raid is expected over (its arrival, <see cref="MilitiaDef.FightTicks"/> and the alarm's
/// quiet time), never longer than <see cref="MilitiaDef.DurationTicks"/>.
/// </param>
/// <param name="Raiders">Fighters of the raid announced or at the walls (0 without one).</param>
/// <param name="WithdrawHpPermille">Members leave for the shelter at this share of their health (thousandths).</param>
/// <param name="Refusal">Why the call cannot be made (<see cref="AlarmRules.MilitiaAlreadyCalled"/>, <see cref="AlarmRules.MilitiaTooFew"/>), or null.</param>
/// <param name="WorkGold">
/// Iteration 2 (Б11, 03_combat_design §5 п. 1): the work the call leaves undone while they are away, in gold — each villager's day of work
/// by profession (<see cref="CampaignMilitiaDef.WorkGold"/>) times <paramref name="ReturnTicks"/> («≈ −120 зол. производства»); 0 without data.
/// </param>
public readonly record struct MilitiaQuote(int Count, int Eligible, int Residents, int Cap, long ReturnTicks, int Raiders, int WithdrawHpPermille, string? Refusal,
    long WorkGold = 0);

/// <summary>
/// The militia (wave 2b, owner's V5 = A: the guards serve for good, the militia only for a while; 03_plan §D п. 3, 07_critic_siege
/// С18; SIM-011, CON-032, CON-033). <see cref="CallMilitiaCommand"/> calls villagers to the defenders' posts:
/// <list type="bullet">
/// <item><b>Who.</b> Villagers only (<see cref="Combatants.IsVillager"/>: never a guard or an archer, whose service stays for good),
/// in the settlement and with at least <see cref="MilitiaDef.MinHpPermille"/> of their health; the professions of
/// <see cref="MilitiaDef.ProfessionOrder"/> first (laborers, then gatherers), the craftsmen and specialists last; within a
/// profession the healthiest, then by entity order. At most <see cref="MilitiaDef.SharePermille"/> of the residents.</item>
/// <item><b>What.</b> They leave their work (a load stays with them) and hold the defenders' posts with the soldiers' «defend» stance
/// (they fight within the leash of the post and walk back; with «hold» they stood by while the raiders took the storages — measured
/// in <c>MilitiaTests</c>), Attack and Defense raised by <see cref="MilitiaDef.AttackBonus"/> and
/// <see cref="MilitiaDef.DefenseBonus"/>; while the alarm is on they do not take shelter and the player can order them like
/// soldiers; with the alarm off they stand at the posts while the others work. A member at
/// <see cref="MilitiaDef.WithdrawHpPermille"/> of its health or less leaves the militia for the shelter (it heals there).</item>
/// <item><b>Until.</b> The alarm's end, <see cref="MilitiaDef.DurationTicks"/> after the call, the player's dismissal, or when no
/// member is left; then they go back to work (or to the shelters while the alarm still lasts).</item>
/// </list>
/// </summary>
public static partial class AlarmRules
{
    /// <summary>Refusal of a militia call: one is already at the posts.</summary>
    public const string MilitiaAlreadyCalled = "already_called";

    /// <summary>Refusal of a militia call: nobody can be called (too few residents for the share, or no healthy villager).</summary>
    public const string MilitiaTooFew = "too_few";

    /// <summary>Refusal of a dismissal: no militia is called.</summary>
    public const string MilitiaNotCalled = "not_called";

    /// <summary>True when <paramref name="entity"/> stands in the militia.</summary>
    public static bool IsMilitia(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Combat.Militia is { } militia && militia.Contains(entity);
    }

    /// <summary>
    /// Iteration 2 (Б11, 03_combat_design §5 п. 3): true when <paramref name="entity"/> is a villager who goes with the player's campaign —
    /// it fights as the militia (its bonus, its squads, its orders) until the campaign is home, apart from the militia at home.
    /// </summary>
    public static bool IsCampaignMilitia(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.PartyMembers.TryGet(entity, out PartyMember member) && CampaignRules.TryGet(world, out PartyRecord campaign)
            && member.Party == campaign.Id && Combatants.IsVillager(sim, entity);
    }

    /// <summary>True when <paramref name="entity"/> stands in the militia at home (<see cref="IsMilitia(GameWorld, EntityId)"/>) or on the campaign (<see cref="IsCampaignMilitia"/>).</summary>
    public static bool IsMilitia(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && (IsMilitia(world, entity) || IsCampaignMilitia(sim, entity));
    }

    /// <summary>The price of calling the militia now (see <see cref="MilitiaQuote"/>). Read only.</summary>
    public static MilitiaQuote QuoteMilitia(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Combat.Militia is not { } rules)
        {
            return new MilitiaQuote(0, 0, 0, 0, 0, 0, 0, MilitiaTooFew);
        }

        int residents = 0;
        foreach (Resident r in world.Residents.Values)
        {
            if (r.State is not (ResidentState.Arriving or ResidentState.Leaving))
            {
                residents++;
            }
        }

        // Wave 5a: the chief's horn calls more of the residents.
        int cap = (int)((long)residents * Math.Clamp(rules.SharePermille + Heroes.ChiefRules.Effect(sim, TalentEffects.MilitiaShare), 0, 1000) / 1000);
        List<EntityId> candidates = MilitiaCandidates(sim, world, rules);
        int count = Math.Min(cap, candidates.Count);
        string? refusal = world.Combat.Militia is not null ? MilitiaAlreadyCalled : count == 0 ? MilitiaTooFew : null;
        (long away, int raiders) = ExpectedAway(sim, world, rules);
        long work = refusal is null ? MilitiaPrice.WorkGold(sim, candidates.GetRange(0, count), away) : 0;
        return new MilitiaQuote(refusal is null ? count : 0, candidates.Count, residents, cap, away, raiders, rules.WithdrawHpPermille, refusal, work);
    }

    /// <summary>Executes <see cref="CallMilitiaCommand"/>: calls the militia (<paramref name="on"/>) or dismisses it.</summary>
    internal static void CallMilitia(Simulation sim, bool on)
    {
        if (sim.World is not { } world)
        {
            Refuse(sim, CallMilitiaCommand.KindName, "the simulation has no world");
            return;
        }

        if (!on)
        {
            if (world.Combat.Militia is null)
            {
                RefuseMilitia(sim, world, MilitiaNotCalled);
                return;
            }

            DismissMilitia(sim, world, "player");
            return;
        }

        MilitiaQuote quote = QuoteMilitia(sim);
        if (quote.Refusal is { } refusal)
        {
            RefuseMilitia(sim, world, refusal);
            return;
        }

        // Iteration 2 (Б21): the villagers are called through the battle port (out of the shelter or off the job, their workplaces
        // kept); the posting below (or the alarm's) puts them at the posts this very tick.
        MilitiaDef rules = sim.Content.Combat.MilitiaRules;
        var called = new List<EntityId>(Battle.BattleRules.City(sim).DraftMilitia(quote.Count));
        called.Sort((a, b) => a.Index.CompareTo(b.Index));
        world.Combat.Militia = new MilitiaState(sim.Tick, sim.Tick + rules.DurationTicks, called.Count, called.ToArray());
        world.AddCombatEvent(sim.Tick, CombatEventKind.MilitiaChanged, EntityId.None, EntityId.None, "on", "player", called.Count, rules.DurationTicks);
        sim.Log.Write(sim.Tick, LogLevel.Warning, CombatRules.LogCategory, "The militia is called: {count} villagers until tick {until}",
            LogField.Of("count", called.Count), LogField.Of("until", sim.Tick + rules.DurationTicks));
        if (!world.Combat.Alarm.On)
        {
            ShelterAndPost(sim, world, militiaOnly: true);
        }
    }

    /// <summary>
    /// The militia's part of the <c>raid</c> system, before the alarm's: the call ends on its timer; members who died leave the
    /// list, wounded ones withdraw to the shelter; an empty militia ends; with the alarm off the members keep their posts.
    /// </summary>
    internal static void UpdateMilitia(Simulation sim, GameWorld world)
    {
        if (world.Combat.Militia is not { } militia)
        {
            return;
        }

        if (sim.Tick >= militia.UntilTick)
        {
            DismissMilitia(sim, world, "timer");
            return;
        }

        int withdraw = sim.Content.Combat.MilitiaRules.WithdrawHpPermille;
        List<EntityId>? kept = null;
        for (int i = 0; i < militia.Members.Count; i++)
        {
            EntityId member = militia.Members[i];
            // Step 3b, wave 3б.11 (A2-19): a member a raider carried off (off the map) leaves the list like a fallen one.
            bool alive = world.Residents.Has(member) && !Battle.BattleRules.City(sim).IsAway(member) && CombatRules.IsAlive(sim, member)
                && world.Combatants.TryGet(member, out Combatant c) && (c.Flags & CombatantConditions.Downed) == 0;
            bool wounded = alive && (long)world.Combatants.Get(member).Hp * 1000 <= (long)Combatants.MaxHp(sim, member) * withdraw;
            if (alive && !wounded)
            {
                kept?.Add(member);
                continue;
            }

            kept ??= [.. militia.Members.Take(i)];
            if (wounded)
            {
                Battle.BattleRules.City(sim).ReleaseMilitia([member]);
                world.AddCombatEvent(sim.Tick, CombatEventKind.MilitiaChanged, member, EntityId.None, "withdrew", "wounded", -1, -1);
                sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Militia member {member} withdraws wounded", LogField.Of("member", member.ToString()));
            }
        }

        if (kept is not null)
        {
            if (kept.Count == 0)
            {
                world.Combat.Militia = militia with { Members = [] };
                DismissMilitia(sim, world, "none_left");
                return;
            }

            world.Combat.Militia = militia with { Members = kept.ToArray() };
        }

        if (!world.Combat.Alarm.On)
        {
            ShelterAndPost(sim, world, militiaOnly: true);
        }
    }

    // The members go back through the battle port: those alive lose their orders and, with the alarm off, return to their own
    // workplaces (with it on, the alarm shelters them as villagers in its next tick). The event tells how many came back of how many
    // were called. Iteration 2 (Б21): the battle's result dismisses it too (03 §17.7).
    internal static void DismissMilitia(Simulation sim, GameWorld world, string why)
    {
        if (world.Combat.Militia is not { } militia)
        {
            return;
        }

        world.Combat.Militia = null;
        var alive = new List<EntityId>(militia.Members.Count);
        foreach (EntityId member in militia.Members)
        {
            if (world.Residents.Has(member) && CombatRules.IsAlive(sim, member))
            {
                alive.Add(member);
            }
        }

        Battle.BattleRules.City(sim).ReleaseMilitia(alive);
        int back = alive.Count;
        world.AddCombatEvent(sim.Tick, CombatEventKind.MilitiaChanged, EntityId.None, EntityId.None, "off", why, back, militia.Called);
        sim.Log.Write(sim.Tick, LogLevel.Warning, CombatRules.LogCategory, "The militia goes home ({why}): {back} of {called}", LogField.Of("why", why),
            LogField.Of("back", back), LogField.Of("called", militia.Called));
    }

    // The villagers who may be called, in the order they are called: the professions of the data's order first, then the rest;
    // within one the healthiest, then by entity index. Read only; the battle port calls them (iteration 2, Б21).
    internal static List<EntityId> MilitiaCandidates(Simulation sim, GameWorld world, MilitiaDef rules)
    {
        ContentCatalog content = sim.Content;
        IReadOnlyList<string> order = rules.ProfessionOrder ?? [];
        var candidates = new List<(EntityId Entity, int Rank, long HpPermille)>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            Resident resident = world.Residents.Get(entity);
            // Iteration 2 (Б11): a villager going with the campaign is not called at home.
            if (resident.State is ResidentState.Arriving or ResidentState.Leaving or ResidentState.Travelling || world.PartyMembers.Has(entity) || !Combatants.IsVillager(sim, entity)
                || !CombatRules.IsAlive(sim, entity) || !sim.Positions.Has(entity) || !world.Movers.Has(entity)
                || (world.Combatants.Get(entity).Flags & CombatantConditions.Downed) != 0)
            {
                continue;
            }

            int max = Combatants.MaxHp(sim, entity);
            long hp = max > 0 ? (long)world.Combatants.Get(entity).Hp * 1000 / max : 0;
            if (hp < rules.MinHpPermille)
            {
                continue;
            }

            int rank = order.Count;
            string profession = content.Get(resident.Profession).Id;
            for (int k = 0; k < order.Count; k++)
            {
                if (string.Equals(order[k], profession, StringComparison.Ordinal))
                {
                    rank = k;
                    break;
                }
            }

            candidates.Add((entity, rank, hp));
        }

        candidates.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.HpPermille != b.HpPermille ? b.HpPermille.CompareTo(a.HpPermille) : a.Entity.Index.CompareTo(b.Entity.Index));
        return candidates.ConvertAll(c => c.Entity);
    }

    // How long the members are expected away and how many raiders come: a raid at the walls — the fight and the alarm's quiet; an
    // announced one — its arrival too; the alarm without a raid — its quiet; nothing — the whole call. Never longer than the call.
    private static (long Away, int Raiders) ExpectedAway(Simulation sim, GameWorld world, MilitiaDef rules)
    {
        long quiet = sim.Content.Combat.AlarmQuietTicks;
        long away = world.Combat.Alarm.On ? quiet : rules.DurationTicks;
        int raiders = 0;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target != Buildings.Building.PlayerSettlement)
            {
                continue;
            }

            if (party.State is PartyState.Engaged or PartyState.Retreating)
            {
                away = rules.FightTicks + quiet;
                raiders = party.InitialCount > 0 ? party.InitialCount : party.Composition.Sum(c => c.Count);
                break;
            }

            if (party.State is PartyState.Gathering or PartyState.Marching && sim.Tick >= party.WarnTick)
            {
                away = Math.Max(0, party.ArriveTick - sim.Tick) + rules.FightTicks + quiet;
                raiders = party.Composition.Sum(c => c.Count);
                break;
            }
        }

        return (Math.Min(away, rules.DurationTicks), raiders);
    }

    private static void RefuseMilitia(Simulation sim, GameWorld world, string reason)
    {
        sim.Log.Write(sim.Tick, LogLevel.Info, "commands", "{kind} ignored: {why}", LogField.Of("kind", CallMilitiaCommand.KindName), LogField.Of("why", reason));
        world.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, CallMilitiaCommand.KindName, reason, -1, -1);
    }
}
