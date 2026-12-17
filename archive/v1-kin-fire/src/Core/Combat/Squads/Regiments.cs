using System.Globalization;
using Core.Battle;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The named regiments of the player (concept rework step 4, wave 4.18, A3-28; <c>data/war/regiment_titles.json</c>). A regiment of the player
/// (a squad of its faction that is no militia) earns the first title of <see cref="RegimentTitlesDef.Titles"/> whose condition it fulfils and keeps
/// it for good; a regrouping makes a new regiment without one (as with its stars, 4.6), a detachment takes its regiment's title along.
/// </summary>
/// <remarks>
/// <para><b>Conditions.</b> <c>kills</c>: its members killed <see cref="RegimentTitleDef.Count"/> fighters of the title's units in all
/// (<see cref="SquadRecord.Hunted"/>). The others are judged when a battle of the player closes after a fight, for every regiment with a member
/// that joined it, and only when the player won it (a defence held or the attackers broke; an assault that took the place or broke its
/// defenders): <c>gate_held</c> — a defence of the town in which a gate inside the theatre was struck and still stands; <c>first_on_wall</c> — the
/// regiment of a campaign whose leader first stood on the enemy's wall in that assault (<see cref="BattleLedgerKind.FirstOnWall"/>);
/// <c>hall_taken</c> — the assault of a stronghold whose hall was won (4.14); <c>horde_survived</c> — the defence against the Great Horde.</para>
/// <para><b>The banner.</b> A regiment of the player that breaks (<see cref="Morale"/>) loses its banner: it starts its fights
/// <see cref="RegimentTitlesDef.LostBannerMoralePermille"/> lower (<see cref="Veterans.Morale(Simulation, int, int, byte, bool)"/>) until it fights
/// in a battle the player wins. Taking it back from the enemy is step 5.</para>
/// <para><b>The fallen.</b> A member of a regiment of the player that falls for good (not carried off wounded) is told with its name and its
/// regiment's number (<see cref="CombatEventKind.RegimentFallen"/>): the chronicle keeps the regiment's page.</para>
/// </remarks>
public static class Regiments
{
    /// <summary>The rules, or null without <c>data/war/regiment_titles.json</c> (then no title, no banner is lost).</summary>
    public static RegimentTitlesDef? Rules(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.RegimentTitles;
    }

    /// <summary>True when <paramref name="squad"/> is a regiment of the player: its faction's squad that is no militia.</summary>
    public static bool IsRegiment(SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(squad);
        return squad.Faction == FactionIds.Player && squad.Role != SquadType.Militia;
    }

    /// <summary>The title of <paramref name="squad"/>, or null.</summary>
    public static RegimentTitleDef? TitleOf(Simulation sim, SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(squad);
        return Rules(sim)?.Get(squad.Title);
    }

    /// <summary>How many regiments of the player hold a title now (the bots' metric).</summary>
    public static int TitledCount(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Combat.SquadsList.Count(s => IsRegiment(s) && s.Title is not null) ?? 0;
    }

    /// <summary>A member of squad <paramref name="index"/> of the player killed a fighter of <paramref name="victim"/>: the hunt counts it.</summary>
    internal static void OnKill(Simulation sim, GameWorld world, int index, DefId victim)
    {
        if (Rules(sim)?.Hunt is not { } hunt || !IsRegiment(world.Combat.SquadsList[index]) || !Hunts(sim, hunt, victim))
        {
            return;
        }

        SquadRecord squad = world.Combat.SquadsList[index];
        world.Combat.SquadsList[index] = squad with { Hunted = squad.Hunted + 1 };
        if (squad.Hunted + 1 >= hunt.Count)
        {
            Grant(sim, world, index, hunt);
        }
    }

    /// <summary>Squad <paramref name="index"/> just broke: a regiment of the player loses its banner (once, until its next won battle).</summary>
    internal static void OnRouted(Simulation sim, GameWorld world, int index)
    {
        SquadRecord squad = world.Combat.SquadsList[index];
        if (Rules(sim) is null || !IsRegiment(squad) || squad.BannerLost)
        {
            return;
        }

        world.Combat.SquadsList[index] = squad with { BannerLost = true };
        Report(sim, world, CombatEventKind.RegimentBannerLost, squad.Leader, EntityId.None, squad.Title ?? string.Empty, squad.RegimentId);
        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Regiment {id} broke and lost its banner", LogField.Of("id", squad.RegimentId));
    }

    /// <summary>
    /// The leader of <paramref name="squad"/>, a regiment of the player's campaign, stands on a wall: the first in the open assault of the
    /// campaign's target goes into its ledger (<see cref="BattleLedgerKind.FirstOnWall"/>).
    /// </summary>
    internal static void OnWall(Simulation sim, GameWorld world, SquadRecord squad)
    {
        if (Rules(sim) is null || !IsRegiment(squad))
        {
            return;
        }

        foreach (PartyRecord party in world.Factions.PartiesList)
        {
            if (party.Id == squad.Party && party.Kind == PartyKind.Player)
            {
                if (BattleRules.AssaultTheatre(world, party.Target) is { IsOpen: true } theatre && theatre.Ledger.FirstOnWall == 0)
                {
                    theatre.Ledger.Add(new BattleLedgerLine(sim.Tick, BattleLedgerKind.FirstOnWall, squad.Leader, EntityId.None, default, squad.Id, 0,
                        BattleSide.Attacker, HitKind.Melee, string.Empty));
                }

                return;
            }
        }
    }

    /// <summary>A fighter <paramref name="entity"/> of the player fell for good (still in the stores): when a member of a regiment, its event.</summary>
    internal static void OnFell(Simulation sim, GameWorld world, EntityId entity, EntityId killer)
    {
        if (Rules(sim) is null)
        {
            return;
        }

        int index = world.Combat.SquadIndexOf(entity);
        if (index < 0 || !IsRegiment(world.Combat.SquadsList[index]))
        {
            return;
        }

        string name = BattleRules.City(sim).NameOf(entity);
        if (name.Length > 0)
        {
            Report(sim, world, CombatEventKind.RegimentFallen, entity, killer, name, world.Combat.SquadsList[index].RegimentId);
        }
    }

    /// <summary>
    /// A battle of the player closes after a fight with <paramref name="outcome"/> (<see cref="BattleRules"/>): when the player won, every regiment
    /// of the player that fought in it takes its banner back and may earn its title (see the class remarks).
    /// </summary>
    internal static void OnBattleClosed(Simulation sim, GameWorld world, BattleTheatre theatre, BattleOutcome outcome)
    {
        if (Rules(sim) is not { } rules || !PlayerWon(theatre, outcome))
        {
            return;
        }

        bool gate = theatre.Kind == BattleKind.Defense && GateHeld(sim, world, theatre);
        bool horde = theatre.Kind == BattleKind.Defense && AgainstHorde(world, theatre);
        bool hall = theatre.Kind == BattleKind.Assault && HallWon(sim, world, theatre.Setup.Settlement);
        int first = theatre.Kind == BattleKind.Assault ? theatre.Ledger.FirstOnWall : 0;
        List<SquadRecord> squads = world.Combat.SquadsList;
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            if (!IsRegiment(squad) || !squad.Members.Any(theatre.Ledger.HasJoined))
            {
                continue;
            }

            if (squad.BannerLost)
            {
                squads[i] = squad = squad with { BannerLost = false };
                sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Regiment {id} takes its banner back", LogField.Of("id", squad.RegimentId));
            }

            if (squad.Title is not null)
            {
                continue;
            }

            foreach (RegimentTitleDef title in rules.Titles)
            {
                bool met = title.Condition switch
                {
                    RegimentTitlesDef.GateHeld => gate,
                    RegimentTitlesDef.HordeSurvived => horde,
                    RegimentTitlesDef.HallTaken => hall,
                    RegimentTitlesDef.FirstOnWall => first == squad.Id,
                    _ => false,
                };
                if (met)
                {
                    Grant(sim, world, i, title);
                    break;
                }
            }
        }

        world.Combat.TouchSquads();
    }

    /// <summary>True when <paramref name="outcome"/> of <paramref name="theatre"/> is the player's win: a defence held or its attackers broke; an assault took the place or broke its defenders.</summary>
    public static bool PlayerWon(BattleTheatre theatre, BattleOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        return theatre.Kind == BattleKind.Assault
            ? outcome is BattleOutcome.Taken or BattleOutcome.DefendersRouted
            : outcome is BattleOutcome.Held or BattleOutcome.AttackersRouted;
    }

    // The title goes to squad `index` when it has none yet: the event and the log.
    private static void Grant(Simulation sim, GameWorld world, int index, RegimentTitleDef title)
    {
        SquadRecord squad = world.Combat.SquadsList[index];
        if (squad.Title is not null)
        {
            return;
        }

        world.Combat.SquadsList[index] = squad with { Title = title.Id };
        world.Combat.TouchSquads();
        Report(sim, world, CombatEventKind.RegimentTitled, squad.Leader, EntityId.None, title.Id, squad.RegimentId);
        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Regiment {id} earns its title {title}", LogField.Of("id", squad.RegimentId),
            LogField.Of("title", title.Id));
    }

    private static bool Hunts(Simulation sim, RegimentTitleDef hunt, DefId victim)
    {
        string id = victim.IsValid ? sim.Content.Get(victim).Id : string.Empty;
        return (hunt.Units ?? []).Contains(id, StringComparer.Ordinal);
    }

    // A gate of the defended town inside the theatre was struck in the battle and still stands.
    private static bool GateHeld(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        foreach (EntityId fortification in theatre.Setup.Fortifications)
        {
            if (!world.Buildings.TryGet(fortification, out Building b) || Siege.SiegeHooks.WorkingLevel(sim.Content, b)?.Defense?.Kind != "gate"
                || !world.Durabilities.TryGet(fortification, out Siege.Durability d) || d.Hp <= 0)
            {
                continue;
            }

            foreach (BattleLedgerLine line in theatre.Ledger.Lines)
            {
                if (line.Kind == BattleLedgerKind.BuildingHit && line.Subject == fortification)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The battle is the defence against the Great Horde: its marching party, or the party from its stronghold when it was beaten off in this battle.
    private static bool AgainstHorde(GameWorld world, BattleTheatre theatre)
    {
        HordeState horde = world.Factions.Horde;
        int party = theatre.Setup.Party;
        if (party == BattleSetup.None)
        {
            return false;
        }

        if (horde.Party != 0 && horde.Party == party)
        {
            return true;
        }

        if (horde.Stage != HordeStage.Beaten || horde.BeatenTick < theatre.Setup.StartTick)
        {
            return false;
        }

        foreach (PartyRecord p in world.Factions.PartiesList)
        {
            if (p.Id == party)
            {
                return p.Kind == PartyKind.Raid && p.Source == horde.Stronghold && p.Faction == horde.Faction;
            }
        }

        return false;
    }

    private static bool HallWon(Simulation sim, GameWorld world, int settlement) =>
        settlement != BattleSetup.None && StrategicSettlements.TryGet(world, settlement, out SettlementRecord s) && ChiefHallRules.IsChiefLevel(sim.Content, s)
        && world.Factions.ChiefHalls.Of(settlement).Won;

    private static void Report(Simulation sim, GameWorld world, CombatEventKind kind, EntityId subject, EntityId other, string name, int regiment)
    {
        bool placed = sim.Positions.TryGet(subject, out Position p);
        world.AddCombatEvent(sim.Tick, kind, subject, other, name, regiment.ToString(CultureInfo.InvariantCulture), placed ? p.TileX : -1, placed ? p.TileY : -1);
    }
}
