using System.Globalization;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Raids;
using Core.Sim;

namespace Core.Battle;

/// <summary>
/// «Доверить командиру» (iteration 2, Б23, 03_combat_design §17.0 п. 4, §17.9, §17.10, owner's Q5 (а); the command <see cref="Kind"/>,
/// <see cref="BattleDelegateCommand"/>): the player gives the battle — or one squad — to the commander, and the same battle goes on by the
/// same rules without the player's word. There is no formula and no second battle: the game only runs the ticks faster without drawing
/// (<c>SimulationHost.RunBattleFrame</c>) and stops on what the player must see (<see cref="StopReason"/>).
/// </summary>
/// <remarks>
/// <para><b>What the delegation does.</b> The player's own orders (<see cref="CombatOrder.ByPlayer"/>: posts, attacks, stations, ladders) of the
/// player's fighters in the battle are dropped, with their squads' orders and queues, so the commander takes them: in an assault the
/// player's <see cref="Siege.Assault.AssaultCommander"/> (it leaves alone only a fighter with the player's own order), in the city's defence
/// the alarm's posts and <see cref="PlayerDefense"/>. A whole battle (squad 0) is marked <see cref="BattleTheatre.Delegated"/> until the
/// player takes it back (<c>on</c> false) or it closes; one squad (the key R) is handed over without the mark. An order the player gives a
/// fighter afterwards takes that fighter back, as before.</para>
/// <para><b>The commander's words.</b> A delegated assault in its approaches storms when the army stands (its power at least
/// <c>campaign.json armyRetreatPermille</c> of its set-out) and goes home when it is broken; in the storm and the withdrawal the campaign
/// and the assault commander lead as always. A delegated defence: <see cref="PlayerDefense"/>.</para>
/// </remarks>
public static class BattleDelegation
{
    /// <summary>The kind of <see cref="BattleDelegateCommand"/>, for saves, replays and its rejections.</summary>
    public const string Kind = "battle_delegate";

    /// <summary>Rejection: no open battle with that id.</summary>
    public const string NoTheatre = "no_theatre";

    /// <summary>Rejection: the squad has no fighter in that battle.</summary>
    public const string NotInBattle = "not_in_battle";

    /// <summary><see cref="StopReason"/>: the battle moved on to another phase.</summary>
    public const string PhaseStop = "phase";

    /// <summary><see cref="StopReason"/>: the battle is over (or gone).</summary>
    public const string ClosedStop = "closed";

    /// <summary><see cref="StopReason"/>: a squad of the player broke.</summary>
    public const string RoutedStop = "routed";

    /// <summary><see cref="StopReason"/>: the chief is down.</summary>
    public const string ChiefDownStop = "chief_down";

    /// <summary><see cref="StopReason"/>: while an assault goes on, a defence of the city opened (a raid comes).</summary>
    public const string CityThreatStop = "city_threat";

    /// <summary>The open battle <paramref name="id"/>, or null.</summary>
    public static BattleTheatre? Open(GameWorld world, int id)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (BattleTheatre theatre in world.Combat.Battles.Theatres)
        {
            if (theatre.Id == id && theatre.IsOpen)
            {
                return theatre;
            }
        }

        return null;
    }

    /// <summary>
    /// Why <see cref="BattleDelegateCommand"/> for battle <paramref name="theatre"/> and squad <paramref name="squad"/> (0: the whole battle)
    /// would be refused now, or null (read only; the game greys out «Доверить командиру»).
    /// </summary>
    public static string? WhyNot(Simulation sim, int theatre, int squad)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || Open(world, theatre) is not { } open)
        {
            return NoTheatre;
        }

        if (squad == 0)
        {
            return null;
        }

        if (!Squads.TryGetById(world, squad, out SquadRecord record) || record.Faction != FactionIds.Player)
        {
            return Squads.NoSquad;
        }

        HashSet<EntityId> fighters = [.. Fighters(sim, world, open)];
        return record.Members.Any(fighters.Contains) ? null : NotInBattle;
    }

    /// <summary>
    /// The player's fighters the delegation of <paramref name="theatre"/> hands over, in entity order: an assault's — the members of its
    /// campaign; a defence's — the player's living fighters inside its bounds. Never the hero.
    /// </summary>
    public static IReadOnlyList<EntityId> Fighters(Simulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        return sim.World is { } world ? Fighters(sim, world, theatre) : [];
    }

    /// <summary>
    /// Why the game's fast run of a delegated battle (<c>SimulationHost.RunBattleFrame</c>) stops after the combat event
    /// <paramref name="afterSequence"/>: <see cref="ClosedStop"/>, <see cref="PhaseStop"/>, <see cref="RoutedStop"/>, <see cref="ChiefDownStop"/>,
    /// <see cref="CityThreatStop"/> — the first in the events' order; null while the battle runs on. Read only.
    /// </summary>
    public static string? StopReason(Simulation sim, int theatre, long afterSequence)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return ClosedStop;
        }

        BattleTheatre? shown = Open(world, theatre);
        string id = theatre.ToString(CultureInfo.InvariantCulture);
        string defense = BattleNames.Kinds[(int)BattleKind.Defense];
        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence <= afterSequence)
            {
                continue;
            }

            switch (e.Kind)
            {
                case CombatEventKind.BattleClosed when e.Reason == id:
                    return ClosedStop;
                case CombatEventKind.BattlePhaseChanged when e.Reason == id:
                    return PhaseStop;
                case CombatEventKind.SquadRouted when world.Combatants.TryGet(e.Subject, out Combatant c) && c.Faction == FactionIds.Player:
                    return RoutedStop;
                case CombatEventKind.HeroDowned:
                    return ChiefDownStop;
                case CombatEventKind.BattleOpened when e.Name == defense && shown is { Kind: BattleKind.Assault }:
                    return CityThreatStop;
            }
        }

        return shown is null ? ClosedStop : null;
    }

    /// <summary>
    /// Executes <see cref="BattleDelegateCommand"/>: <paramref name="on"/> gives battle <paramref name="theatre"/> (squad 0) or the player's
    /// squad <paramref name="squad"/> in it to the commander; off takes the battle back (the commander's orders stay until the player gives
    /// new ones). Refused, with an event, for no open battle, no squad of the player and a squad not in the battle.
    /// </summary>
    internal static void Order(Simulation sim, int theatre, int squad, bool on)
    {
        if (sim.World is not { } world)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, BattleRules.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", Kind), LogField.Of("why", "no world"));
            return;
        }

        if (WhyNot(sim, theatre, on ? squad : 0) is { } why)
        {
            Squads.Reject(sim, world, Kind, why);
            return;
        }

        BattleTheatre open = Open(world, theatre)!;
        if (!on)
        {
            if (open.Delegated)
            {
                open.Delegated = false;
                sim.Log.Write(sim.Tick, LogLevel.Info, BattleRules.LogCategory, "Battle {id}: the player takes the command back", LogField.Of("id", open.Id));
            }

            return;
        }

        List<EntityId> fighters = Fighters(sim, world, open);
        if (squad != 0 && Squads.TryGetById(world, squad, out SquadRecord record))
        {
            var members = new HashSet<EntityId>(record.Members);
            fighters = [.. fighters.Where(members.Contains)];
        }

        int released = Release(world, fighters);
        if (squad == 0)
        {
            open.Delegated = true;
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, BattleRules.LogCategory, "Battle {id}: {what} to the commander ({released} of {fighters} orders dropped)",
            LogField.Of("id", open.Id), LogField.Of("what", squad == 0 ? "the battle" : "squad " + squad.ToString(CultureInfo.InvariantCulture)),
            LogField.Of("released", released), LogField.Of("fighters", fighters.Count));
    }

    /// <summary>
    /// The delegated battles' part of the <c>battle</c> system (after <see cref="BattleRules.Update"/>): the commander of each delegated open
    /// battle has its say. Returns at once without one.
    /// </summary>
    internal static void Update(Simulation sim)
    {
        if (sim.World is not { } world || world.Combat.Battles.Theatres.Count == 0)
        {
            return;
        }

        IReadOnlyList<BattleTheatre> theatres = world.Combat.Battles.Theatres;
        for (int i = 0; i < theatres.Count; i++)
        {
            BattleTheatre theatre = theatres[i];
            if (!theatre.IsOpen || !theatre.Delegated)
            {
                continue;
            }

            if (theatre.Kind == BattleKind.Defense)
            {
                PlayerDefense.Command(sim, world, theatre);
            }
            else if (theatre.Phase == BattlePhase.Approach)
            {
                Approach(sim, theatre);
            }
        }
    }

    // In the approaches the commander storms while the army stands and goes home once it is broken (below armyRetreatPermille of its
    // set-out power: the line the campaign falls back by itself, so a storm ordered below it would not fall back again).
    private static void Approach(Simulation sim, BattleTheatre theatre)
    {
        if (sim.World is not { } world || !CampaignRules.TryGet(world, out PartyRecord party) || party.Id != theatre.Setup.Party)
        {
            return;
        }

        (long start, long now) = CampaignRules.ArmyPower(sim, party);
        int line = sim.Content.Campaign.ArmyRetreatPermille;
        bool broken = line > 0 && start > 0 && now * 1000 < start * line;
        string order = broken ? CampaignRules.WithdrawOrder : CampaignRules.AssaultOrder;
        if (CampaignRules.WhyNotOrder(sim, order, -1) is null)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, BattleRules.LogCategory, "Battle {id}: the commander orders {order}", LogField.Of("id", theatre.Id),
                LogField.Of("order", order));
            CampaignRules.Order(sim, order, -1);
        }
    }

    // The player's own orders of `fighters` are dropped, and the orders and queues of their squads; returns how many orders were dropped.
    private static int Release(GameWorld world, IReadOnlyList<EntityId> fighters)
    {
        int released = 0;
        foreach (EntityId fighter in fighters)
        {
            if (world.CombatOrders.TryGet(fighter, out CombatOrder order) && order.ByPlayer)
            {
                world.CombatOrders.Remove(fighter);
                released++;
            }
        }

        SquadOrders.Forget(world, new UnitSelection(fighters));
        return released;
    }

    private static List<EntityId> Fighters(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        EntityId hero = world.HeroEntity;
        if (theatre.Kind == BattleKind.Assault)
        {
            return [.. RaidTactics.MembersOf(world, theatre.Setup.Party).Where(m => m != hero && CombatRules.IsAlive(sim, m))];
        }

        var fighters = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Faction == FactionIds.Player && values[i].Hp > 0 && owners[i] != hero && BattleRules.InBounds(sim, theatre, owners[i]))
            {
                fighters.Add(owners[i]);
            }
        }

        return fighters;
    }
}
