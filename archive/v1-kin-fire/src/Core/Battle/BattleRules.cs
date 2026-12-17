using System.Globalization;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Logging;
using Core.Raids;
using Core.Sim;

namespace Core.Battle;

/// <summary>
/// The life of a battle theatre (iteration 2, Б21, owner's decision 05.11.2026 OD-E01, 03_combat_design §17.2, §17.9, ADR 0038).
/// </summary>
/// <remarks>
/// <para><b>Open.</b> The raid and the campaign open their theatre on their own transitions: a raid on the city at its warning
/// (<see cref="OpenDefense"/>), the player's campaign once it has made its field camp (<see cref="OpenAssault"/>). At most
/// <c>battle.json maxTheatres</c> live at once, one per party. Opening builds the <see cref="BattleSetup"/> from the world: the bounds
/// (the defence: the territory plus <c>raids.json entryMarginTiles</c>, always with the entry; the assault: the camp and the field camp
/// plus <c>battle.json deployZoneTiles</c>), the fortifications and engines inside with their health, the squads, the militia's cap
/// and both sides' power. A theatre that is never opened changes nothing in the game.</para>
/// <para><b>Defence.</b> Threat (the city works, the guards stand at the alarm's posts; the villagers do not hide yet, 03 §17.15 Q3 (б))
/// → deployment <c>battle.json deployLeadTicks</c> before the raid arrives or at once by «К обороне» (<see cref="Prepare"/>): the
/// villagers go to the shelters through the port → fight once a raider is on the map → result once the raid has left the table or
/// turned home and none of its fighters stands alive inside the bounds. At the result the militia goes home through the port and, with
/// <c>battle.json releaseOnResult</c>, the alarm ends at once when no other raid comes.</para>
/// <para><b>Assault.</b> The theatre follows the campaign's phase: its camp → approaches, its storm → storm, its withdrawal →
/// withdrawal; the result once the campaign is over or withdraws with nobody of it inside the bounds.</para>
/// <para><b>Always.</b> Twice <c>raids.json maxSiegeTicks</c> after the fighting began the theatre closes by
/// <see cref="BattleOutcome.TimeOut"/> (03 §17.12: no theatre stays open for ever). While it fights, every fighter of either side
/// inside the bounds is entered in the ledger once. At the close the <see cref="BattleResult"/> is built from the ledger and the world
/// and <see cref="BattleOutcomeRules.Apply"/> applies it; the theatre stays in <see cref="BattlePhase.Result"/> for that tick (the game
/// shows the result card from it) and leaves in the next. Events <see cref="CombatEventKind.BattleOpened"/>,
/// <see cref="CombatEventKind.BattlePhaseChanged"/>, <see cref="CombatEventKind.BattleClosed"/>.</para>
/// </remarks>
public static class BattleRules
{
    /// <summary>Log category of the battle theatres.</summary>
    public const string LogCategory = "battle";

    /// <summary>Why the alarm ended at a battle's result (<see cref="AlarmRules.End"/>).</summary>
    public const string ResultReason = "battle_result";

    /// <summary>The kind of the «К обороне» command (<see cref="Prepare"/>), for saves and replays.</summary>
    public const string PrepareKind = "battle_prepare";

    private const int Permille = 1000;

    /// <summary>The theatres, by id.</summary>
    public static IReadOnlyList<BattleTheatre> Theatres(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Combat.Battles.Theatres;
    }

    /// <summary>The open defence of the player's city, or null.</summary>
    public static BattleTheatre? CityTheatre(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (BattleTheatre theatre in world.Combat.Battles.Theatres)
        {
            if (theatre.IsOpen && theatre.Kind == BattleKind.Defense)
            {
                return theatre;
            }
        }

        return null;
    }

    /// <summary>The open assault (of settlement <paramref name="settlement"/>, or any with <see cref="BattleSetup.None"/>), or null.</summary>
    public static BattleTheatre? AssaultTheatre(GameWorld world, int settlement = BattleSetup.None)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (BattleTheatre theatre in world.Combat.Battles.Theatres)
        {
            if (theatre.IsOpen && theatre.Kind == BattleKind.Assault && (settlement == BattleSetup.None || theatre.Setup.Settlement == settlement))
            {
                return theatre;
            }
        }

        return null;
    }

    /// <summary>The theatre (open or in its result) that follows party <paramref name="party"/>, or null.</summary>
    public static BattleTheatre? TheatreOfParty(GameWorld world, int party)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (BattleTheatre theatre in world.Combat.Battles.Theatres)
        {
            if (theatre.Setup.Party == party)
            {
                return theatre;
            }
        }

        return null;
    }

    /// <summary>
    /// The raid <paramref name="party"/> ends (to be called by its end before the record may leave the table, step 3a-2): the open theatre
    /// that follows it sees the record as it ends, so a raid whose last fighters fell before this tick's raids (a command's kill) closes
    /// with its fallen counted. Nothing without such a theatre.
    /// </summary>
    internal static void OnPartyEnds(GameWorld world, PartyRecord party)
    {
        if (TheatreOfParty(world, party.Id) is { IsOpen: true } theatre)
        {
            theatre.Party = ViewOf(world, party);
        }
    }

    /// <summary>
    /// True while the villagers keep working under the alarm: the city's defence is still in its threat (03 §17.15 Q3 (б): they take
    /// shelter from the deployment on). False without a theatre — the alarm shelters them at once, as before the theatres.
    /// </summary>
    public static bool DelaysShelter(GameWorld world) => CityTheatre(world) is { Phase: BattlePhase.Threat };

    /// <summary>
    /// What the city asks of the battle (03 §17.9): true while <paramref name="entity"/> is in the militia or fights, alive, in an open
    /// theatre's fighting phase. The job board leaves such a resident alone.
    /// </summary>
    public static bool IsEngaged(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        if (AlarmRules.IsMilitia(sim, entity))
        {
            return true;
        }

        foreach (BattleTheatre theatre in world.Combat.Battles.Theatres)
        {
            if (theatre.Phase is BattlePhase.Fight or BattlePhase.Assault or BattlePhase.Withdraw && theatre.Ledger.HasJoined(entity)
                && !theatre.Ledger.HasFallen(entity) && CombatRules.IsAlive(sim, entity))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The city's port (<see cref="IBattleCity"/>) of <paramref name="sim"/>: the one way battle code changes the economy and the residents.</summary>
    public static IBattleCity City(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World ?? throw new InvalidOperationException("The battle port needs a game world.");
        return world.Combat.Battles.Port(sim);
    }

    /// <summary>
    /// Opens the defence of the player's city against raid <paramref name="party"/> (to be called at its warning, step 3a-2): the
    /// theatre starts in its threat, or in its deployment or fight when the raid is that close already. Null when it cannot be opened (no
    /// such raid on the city, no territory, already followed, or <c>battle.json maxTheatres</c> are open); the log says why.
    /// </summary>
    public static BattleTheatre? OpenDefense(Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !TryGetParty(world, party, out PartyRecord record) || record.Target != Building.PlayerSettlement
            || record.Kind == PartyKind.Player || record.State is not (PartyState.Gathering or PartyState.Marching or PartyState.Engaged))
        {
            return Refuse(sim, party, "no raid on the city");
        }

        if (Construction.GetTerritory(sim) is not { } territory)
        {
            return Refuse(sim, party, "no territory");
        }

        if (WhyNotOpen(sim, world, party) is { } why)
        {
            return Refuse(sim, party, why);
        }

        int size = world.Size;
        int half = (int)Math.Min(size, territory.Radius + (long)sim.Content.Raids.EntryMarginTiles);
        if (record.EntryTile >= 0)
        {
            half = Math.Max(half, Chebyshev(territory.CenterX, territory.CenterY, record.EntryTile % size, record.EntryTile / size) + 1);
        }

        // Step 3b (VIS-25): the fighters appear and leave further out, at the approach tile: the field takes them in from there.
        if (record.ApproachTile >= 0)
        {
            int around = Chebyshev(territory.CenterX, territory.CenterY, record.ApproachTile % size, record.ApproachTile / size) + RaidParty.SpawnRings + 1;
            half = (int)Math.Min(size, Math.Max(half, around));
        }

        int center = (territory.CenterY * size) + territory.CenterX;
        long lead = sim.Content.Battle.DeployLeadTicks;
        BattlePhase phase = record.State == PartyState.Engaged ? BattlePhase.Fight
            : sim.Tick >= record.ArriveTick - lead ? BattlePhase.Deploy : BattlePhase.Threat;
        int defenderIntel = sim.Tick >= record.WarnTick ? (int)Math.Min(int.MaxValue, sim.Tick - record.WarnTick) : -1;
        BattleTheatre? theatre = Open(sim, world, BattleKind.Defense, center, half, half, record.EntryTile, record.Faction, FactionIds.Player, BattleSetup.None,
            record, phase, -1, defenderIntel);
        if (theatre is not null)
        {
            theatre.Scale = ScaleOf(sim.Content, record); // step 4, wave 4.3 (CUT-20): set once, at the opening
        }

        return theatre;
    }

    /// <summary>
    /// Step 4, wave 4.3 (CUT-20, Р15): how big the defence against raid <paramref name="party"/> is — <see cref="BattleScale.Small"/> when it brings
    /// at most <c>battle.json smallRaidMaxFighters</c> fighters (those that entered the map once it is on it, else its composition) and no siege engine;
    /// <see cref="BattleScale.Full"/> otherwise, and always with the line at 0.
    /// </summary>
    public static BattleScale ScaleOf(ContentCatalog content, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(party);
        int most = content.Battle.SmallRaidMaxFighters;
        int fighters = party.InitialCount > 0 ? party.InitialCount : RaidParty.CountOf(party.Composition);
        if (most <= 0 || fighters > most)
        {
            return BattleScale.Full;
        }

        foreach (PartyUnitCount entry in party.Composition)
        {
            if (content.Get<UnitDef>(entry.Unit).Engine is not null)
            {
                return BattleScale.Full;
            }
        }

        return BattleScale.Small;
    }

    /// <summary>
    /// Opens the assault of the player's campaign <paramref name="party"/> on its target (to be called once it has made its field
    /// camp, step 3a-2). Null when it cannot be opened (no such campaign in its camp or storm, already followed, or
    /// <c>battle.json maxTheatres</c> are open).
    /// </summary>
    public static BattleTheatre? OpenAssault(Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !TryGetParty(world, party, out PartyRecord record) || !record.IsCampaign
            || record.Phase is not (CampaignPhase.Camp or CampaignPhase.Assault) || !StrategicSettlements.TryGet(world, record.Target, out SettlementRecord camp))
        {
            return Refuse(sim, party, "no campaign at its camp");
        }

        if (WhyNotOpen(sim, world, party) is { } why)
        {
            return Refuse(sim, party, why);
        }

        int size = world.Size;
        int fieldCamp = record.CampTile >= 0 ? record.CampTile : (camp.Y * size) + camp.X;
        int half = (int)Math.Min(size, Chebyshev(camp.X, camp.Y, fieldCamp % size, fieldCamp / size) + (long)sim.Content.Battle.DeployZoneTiles);
        BattlePhase phase = record.Phase == CampaignPhase.Assault ? BattlePhase.Assault : BattlePhase.Approach;
        int attackerIntel = world.Fog.GetState(camp.X, camp.Y) == FogState.Visible ? 0 : -1;
        return Open(sim, world, BattleKind.Assault, (camp.Y * size) + camp.X, half, half, fieldCamp, FactionIds.Player, camp.Faction, camp.Id, record,
            phase, attackerIntel, -1);
    }

    /// <summary>
    /// A fighter fell (to be called by <see cref="CombatRules"/> where it kills, before the body leaves, step 3a-1): the theatre whose
    /// bounds hold it, or in whose ledger it stands, writes it with its unit, side, name and cause. The hero only goes down: never a fall.
    /// </summary>
    public static void OnFell(Simulation sim, EntityId entity, EntityId killer, HitKind cause) => OnFell(sim, entity, killer, cause, wounded: false);

    /// <summary>
    /// <see cref="OnFell(Simulation, EntityId, EntityId, HitKind)"/>; step 4, wave 4.17 (A3-29): <paramref name="wounded"/> marks a fighter of the player
    /// carried off wounded (<see cref="Army.WoundedRules"/>): it leaves the field like the fallen, its line has <see cref="BattleLedgerLine.Value"/> 1
    /// and the result counts it among <see cref="BattleResult.Carried"/>.
    /// </summary>
    internal static void OnFell(Simulation sim, EntityId entity, EntityId killer, HitKind cause, bool wounded)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (TheatreOf(sim, entity) is not { } found)
        {
            return;
        }

        (BattleTheatre theatre, BattleSide side, Combatant c) = found;
        theatre.Ledger.Add(new BattleLedgerLine(sim.Tick, BattleLedgerKind.Fell, entity, killer, c.Unit, 0, wounded ? 1 : 0, side, cause, City(sim).NameOf(entity)));
    }

    /// <summary>
    /// Step 4, wave 4.17 (A3-29): true when an open theatre would write the fall of <paramref name="entity"/> (it joined that battle or stands within
    /// its bounds) — the battles where a fighter of the player may be carried off wounded.
    /// </summary>
    internal static bool InTheatre(Simulation sim, EntityId entity) => TheatreOf(sim, entity) is not null;

    // The open theatre whose bounds hold `entity` or in whose ledger it stands, its side and its fighter; null for none (no theatre, the hero).
    private static (BattleTheatre Theatre, BattleSide Side, Combatant Fighter)? TheatreOf(Simulation sim, EntityId entity)
    {
        if (sim.World is not { } world || world.Combat.Battles.Theatres.Count == 0 || world.Heroes.Has(entity) || !world.Combatants.TryGet(entity, out Combatant c))
        {
            return null;
        }

        foreach (BattleTheatre theatre in world.Combat.Battles.Theatres)
        {
            if (theatre.IsOpen && SideOf(theatre, c.Faction) is { } side && (theatre.Ledger.HasJoined(entity) || InBounds(sim, theatre, entity)))
            {
                return (theatre, side, c);
            }
        }

        return null;
    }

    /// <summary>A captive was taken (wave 6 rules, both ways): the open theatre of either faction writes it.</summary>
    public static void OnCaptive(Simulation sim, EntityId captive, int fromFaction, int toFaction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        foreach (BattleTheatre theatre in sim.World?.Combat.Battles.Theatres ?? [])
        {
            if (theatre.IsOpen && SideOf(theatre, fromFaction) is not null && SideOf(theatre, toFaction) is not null)
            {
                theatre.Ledger.Add(new BattleLedgerLine(sim.Tick, BattleLedgerKind.Captive, captive, EntityId.None, default, fromFaction, toFaction,
                    BattleSide.Defender, HitKind.Melee, string.Empty));
                return;
            }
        }
    }

    /// <summary>A squad of <paramref name="side"/> broke for <paramref name="causeKey"/> (morale, wave 3b): the open theatre at the player's place or settlement writes it.</summary>
    public static void OnRouted(Simulation sim, int settlement, BattleSide side, string causeKey)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentException.ThrowIfNullOrEmpty(causeKey);
        if (sim.World is not { } world)
        {
            return;
        }

        BattleTheatre? theatre = settlement == BattleSetup.None || settlement == Building.PlayerSettlement ? CityTheatre(world) : AssaultTheatre(world, settlement);
        theatre?.Ledger.Add(new BattleLedgerLine(sim.Tick, BattleLedgerKind.RoutCause, EntityId.None, EntityId.None, default, 0, 0, side, HitKind.Melee, causeKey));
    }

    /// <summary>
    /// The open assault of <paramref name="settlement"/> takes the place (<see cref="PlunderRules"/>): the deed of the chief and the
    /// relation reason with the beaten faction go into the ledger, and <see cref="BattleOutcomeRules.Apply"/> writes them at the
    /// result. False without such a theatre: the caller writes them itself, as before the theatres.
    /// </summary>
    internal static bool OnTaken(Simulation sim, int settlement, string deed, DefId reason)
    {
        if (sim.World is not { } world || AssaultTheatre(world, settlement) is not { } theatre)
        {
            return false;
        }

        theatre.Ledger.Add(new BattleLedgerLine(sim.Tick, BattleLedgerKind.Taken, EntityId.None, EntityId.None, reason, 0, 0, BattleSide.Attacker, HitKind.Melee, deed));
        return true;
    }

    /// <summary>
    /// «К обороне» (03 §17.2, the command <see cref="PrepareKind"/>; its command record and save DTO come with the save's wiring, step
    /// 3a-2): the city's defence in its threat goes into its deployment now, so the villagers take shelter earlier than
    /// <c>battle.json deployLeadTicks</c> before the raid. Refused (an event and a log line) without a defence in its threat.
    /// </summary>
    /// <returns>True when the deployment began.</returns>
    public static bool Prepare(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || CityTheatre(world) is not { Phase: BattlePhase.Threat } theatre)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, "commands", "{kind} ignored: {why}", LogField.Of("kind", PrepareKind),
                LogField.Of("why", "no defence in its threat"));
            sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, PrepareKind, AlarmRules.RefusedReason, -1, -1);
            return false;
        }

        EnterDeploy(sim, world, theatre);
        return true;
    }

    /// <summary>
    /// The <c>battle</c> system (<see cref="BattleSystem"/>, after the fight): the theatres in their result leave, then each open one
    /// follows its party, moves on to its next phase, enters the fighters, and closes. Returns at once without a theatre.
    /// </summary>
    internal static void Update(Simulation sim)
    {
        if (sim.World is not { } world || world.Combat.Battles.Theatres.Count == 0)
        {
            return;
        }

        BattleTheatreState state = world.Combat.Battles;
        state.RemoveClosed();
        for (int i = 0; i < state.Theatres.Count; i++)
        {
            BattleTheatre theatre = state.Theatres[i];
            bool found = TryGetParty(world, theatre.Setup.Party, out PartyRecord party);
            if (found)
            {
                theatre.Party = ViewOf(world, party);
            }

            if (theatre.Kind == BattleKind.Defense)
            {
                UpdateDefense(sim, world, theatre, found ? party : null);
            }
            else
            {
                UpdateAssault(sim, world, theatre, found ? party : null);
            }
        }
    }

    /// <summary>The result of <paramref name="theatre"/> once it is in its <see cref="BattlePhase.Result"/> (rebuilt after a load), or null before.</summary>
    public static BattleResult? ResultOf(Simulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if (theatre.Outcome is not { } outcome)
        {
            return null;
        }

        return theatre.Result ??= BuildResult(sim, theatre, outcome, theatre.PhaseTick);
    }

    /// <summary>True when <paramref name="entity"/> stands inside the bounds of <paramref name="theatre"/>.</summary>
    public static bool InBounds(Simulation sim, BattleTheatre theatre, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if (sim.World is not { } world || !sim.Positions.TryGet(entity, out Position p))
        {
            return false;
        }

        BattleSetup s = theatre.Setup;
        int size = world.Size;
        return Math.Abs(p.TileX - (s.CenterTile % size)) <= s.HalfWidth && Math.Abs(p.TileY - (s.CenterTile / size)) <= s.HalfHeight;
    }

    // The defence: threat → deployment → fight → result (see the class remarks).
    private static void UpdateDefense(Simulation sim, GameWorld world, BattleTheatre theatre, PartyRecord? party)
    {
        if (party is null || party.State is PartyState.Returning or PartyState.Scheduled)
        {
            Close(sim, world, theatre, DefenseOutcome(sim, theatre));
            return;
        }

        if (theatre.Phase == BattlePhase.Threat && (party.State is PartyState.Engaged or PartyState.Retreating
            || sim.Tick >= party.ArriveTick - sim.Content.Battle.DeployLeadTicks))
        {
            EnterDeploy(sim, world, theatre);
        }

        if (theatre.Phase == BattlePhase.Deploy && party.State is PartyState.Engaged or PartyState.Retreating)
        {
            SetPhase(sim, world, theatre, BattlePhase.Fight);
            BeginFight(sim, world, theatre);
        }

        if (theatre.Phase != BattlePhase.Fight)
        {
            return;
        }

        bool anyInside = Enter(sim, world, theatre);
        if (TimedOut(sim, theatre))
        {
            Close(sim, world, theatre, BattleOutcome.TimeOut);
        }
        else if (party.State == PartyState.Retreating && !anyInside)
        {
            Close(sim, world, theatre, DefenseOutcome(sim, theatre));
        }
    }

    // The assault follows the campaign's phase: camp → approaches, storm → storm, withdrawal → withdrawal; the result at its end.
    private static void UpdateAssault(Simulation sim, GameWorld world, BattleTheatre theatre, PartyRecord? party)
    {
        if (party is null || !party.IsCampaign || party.Target != theatre.Setup.Settlement || party.Phase is CampaignPhase.Muster or CampaignPhase.March)
        {
            Close(sim, world, theatre, AssaultOutcome(theatre));
            return;
        }

        BattlePhase phase = party.Phase switch
        {
            CampaignPhase.Assault => BattlePhase.Assault,
            CampaignPhase.Withdraw => BattlePhase.Withdraw,
            _ => BattlePhase.Approach,
        };
        if (phase != theatre.Phase)
        {
            SetPhase(sim, world, theatre, phase);
            if (phase == BattlePhase.Assault && theatre.FightTick < 0)
            {
                BeginFight(sim, world, theatre);
            }
        }

        if (theatre.FightTick < 0)
        {
            return;
        }

        Enter(sim, world, theatre);
        if (TimedOut(sim, theatre))
        {
            Close(sim, world, theatre, BattleOutcome.TimeOut);
        }
        else if (theatre.Phase == BattlePhase.Withdraw && !AnyMemberInside(sim, world, theatre, party.Id))
        {
            Close(sim, world, theatre, AssaultOutcome(theatre));
        }
    }

    // The fighting begins (the defence's fight, the assault's first storm): the tick is kept, and the player's squads of the theatre's side
    // (the squads at home for a defence, the campaign's for an assault) start it with the army's debt on their morale (step 2 wave 2.4a).
    private static void BeginFight(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        theatre.FightTick = sim.Tick;
        Morale.OnFightBegins(sim, world, theatre.Setup.Kind == BattleKind.Defense ? SquadRecord.NoParty : theatre.Setup.Party);
        DeployWings(sim, world, theatre);
    }

    // Step 4 wave 4.6 (A3-25): the player's regiments of the theatre's side take their wings, looking from the field camp at the target (an
    // assault) or from the city at the raid's entry (a defence).
    private static void DeployWings(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        BattleSetup setup = theatre.Setup;
        if (setup.Kind == BattleKind.Defense)
        {
            Wings.Assign(sim, world, SquadRecord.NoParty, setup.CenterTile, setup.EntryTile);
        }
        else
        {
            Wings.Assign(sim, world, setup.Party, setup.EntryTile, setup.CenterTile);
        }
    }

    private static bool TimedOut(Simulation sim, BattleTheatre theatre) =>
        theatre.FightTick >= 0 && sim.Tick - theatre.FightTick >= 2L * sim.Content.Raids.MaxSiegeTicks;

    // The deployment: the villagers go to the shelters now (with the alarm on; the alarm keeps them there in the ticks after).
    private static void EnterDeploy(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        SetPhase(sim, world, theatre, BattlePhase.Deploy);
        if (world.Combat.Alarm.On)
        {
            City(sim).Shelter(true);
        }
    }

    // Every living fighter of either side inside the bounds joins the ledger once (residents with their names); true when a fighter
    // of the attacking side stands inside.
    private static bool Enter(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        bool attackers = false;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp <= 0 || (c.Flags & CombatantConditions.Sheltered) != 0 || SideOf(theatre, c.Faction) is not { } side || !InBounds(sim, theatre, owners[i])
                || Loot.LairSites.IsOccupant(sim, owners[i], out _))
            {
                continue;
            }

            attackers |= side == BattleSide.Attacker;
            if (!theatre.Ledger.HasJoined(owners[i]))
            {
                theatre.Ledger.Add(new BattleLedgerLine(sim.Tick, BattleLedgerKind.Joined, owners[i], EntityId.None, c.Unit, 0, 0, side, HitKind.Melee,
                    City(sim).NameOf(owners[i])));
            }
        }

        return attackers;
    }

    private static bool AnyMemberInside(Simulation sim, GameWorld world, BattleTheatre theatre, int party)
    {
        foreach (EntityId member in RaidTactics.MembersOf(world, party))
        {
            if (CombatRules.IsAlive(sim, member) && InBounds(sim, theatre, member))
            {
                return true;
            }
        }

        return false;
    }

    // Repelled (as the raid's tactics count it: its fallen reached the retreat line) — held; else it withdrew.
    private static BattleOutcome DefenseOutcome(Simulation sim, BattleTheatre theatre) =>
        BattleOutcomeRules.Repelled(sim.Content, theatre.Party) ? BattleOutcome.Held : BattleOutcome.AttackersWithdrew;

    private static BattleOutcome AssaultOutcome(BattleTheatre theatre) => (CampaignOutcome)theatre.Party.Outcome switch
    {
        CampaignOutcome.Plundered or CampaignOutcome.Destroyed or CampaignOutcome.Subjugated => BattleOutcome.Taken,
        CampaignOutcome.Beaten => BattleOutcome.Held,
        CampaignOutcome.Hungry or CampaignOutcome.TimedOut => BattleOutcome.TimeOut,
        _ => BattleOutcome.AttackersWithdrew,
    };

    // The city released (a defence: the militia home, the alarm off — while the theatre is open, so the port writes it into the
    // ledger), the result built and applied, the event; the theatre stays in its result for this tick.
    private static void Close(Simulation sim, GameWorld world, BattleTheatre theatre, BattleOutcome outcome)
    {
        if (theatre.Kind == BattleKind.Defense)
        {
            if (world.Combat.Militia is not null)
            {
                AlarmRules.DismissMilitia(sim, world, ResultReason); // 03 §17.7: the militia goes home by itself at the result
            }

            if (sim.Content.Battle.ReleaseOnResult && world.Combat.Alarm.On && !OtherRaidComing(sim, world, theatre.Setup.Party))
            {
                AlarmRules.End(sim, ResultReason);
            }
        }

        if (theatre.FightTick >= 0)
        {
            Veterans.OnBattleFought(sim, world, theatre.Ledger); // step 4 wave 4.6 (A3-28): a battle fought counts for every regiment in it
            Regiments.OnBattleClosed(sim, world, theatre, outcome); // step 4 wave 4.18 (A3-28): a won battle brings banners back and titles
        }

        theatre.Outcome = outcome;
        SetPhase(sim, world, theatre, BattlePhase.Result, report: false);
        BattleResult result = BuildResult(sim, theatre, outcome, sim.Tick);
        theatre.Result = result;
        BattleOutcomeRules.Apply(sim, theatre, result);
        (int x, int y) = CenterOf(world, theatre);
        world.AddCombatEvent(sim.Tick, CombatEventKind.BattleClosed, EntityId.None, EntityId.None, BattleNames.Outcomes[(int)outcome],
            theatre.Id.ToString(CultureInfo.InvariantCulture), x, y);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "Battle {id} ({kind}) is over: {outcome}; {fallen} fell, {wounded} wounded",
            LogField.Of("id", theatre.Id), LogField.Of("kind", BattleNames.Kinds[(int)theatre.Kind]), LogField.Of("outcome", BattleNames.Outcomes[(int)outcome]),
            LogField.Of("fallen", result.Fallen.Count), LogField.Of("wounded", result.Wounded.Count));
    }

    // Another raid against the city is on the map or announced and on its way.
    private static bool OtherRaidComing(Simulation sim, GameWorld world, int party)
    {
        foreach (PartyRecord other in world.Factions.Parties)
        {
            if (other.Id != party && other.Target == Building.PlayerSettlement && other.Kind != PartyKind.Player
                && (other.State is PartyState.Engaged or PartyState.Retreating
                    || (other.State is PartyState.Gathering or PartyState.Marching && sim.Tick >= other.WarnTick)))
            {
                return true;
            }
        }

        return false;
    }

    private static void SetPhase(Simulation sim, GameWorld world, BattleTheatre theatre, BattlePhase phase, bool report = true)
    {
        theatre.Phase = phase;
        theatre.PhaseTick = sim.Tick;
        if (!report)
        {
            return;
        }

        (int x, int y) = CenterOf(world, theatre);
        world.AddCombatEvent(sim.Tick, CombatEventKind.BattlePhaseChanged, EntityId.None, EntityId.None, BattleNames.Phases[(int)phase],
            theatre.Id.ToString(CultureInfo.InvariantCulture), x, y);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Battle {id}: {phase}", LogField.Of("id", theatre.Id), LogField.Of("phase", BattleNames.Phases[(int)phase]));
    }

    private static BattleTheatre? Open(Simulation sim, GameWorld world, BattleKind kind, int center, int halfWidth, int halfHeight, int entry, int attacker,
        int defender, int settlement, PartyRecord party, BattlePhase phase, int attackerIntel, int defenderIntel)
    {
        ContentCatalog content = sim.Content;
        BattleTheatreState state = world.Combat.Battles;
        int size = world.Size;
        int cx = center % size;
        int cy = center / size;
        bool Inside(int x, int y) => Math.Abs(x - cx) <= halfWidth && Math.Abs(y - cy) <= halfHeight;

        // The fortifications of the defending side inside the bounds, with their health now.
        var fortifications = new List<EntityId>();
        var hp = new List<int>();
        int fortSettlement = settlement == BattleSetup.None ? Building.PlayerSettlement : settlement;
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        Span<Building> values = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = values[i];
            if (b.Settlement == fortSettlement && Siege.SiegeHooks.WorkingLevel(content, b)?.Defense?.Kind is "wall" or "gate" or "tower" && Inside(b.X, b.Y))
            {
                fortifications.Add(buildings[i]);
                hp.Add(world.Durabilities.TryGet(buildings[i], out Siege.Durability d) ? d.Hp : 0);
            }
        }

        // The engines of both sides inside, and the power of each side (03 §11.1: the units' power, the player's by the estimate).
        var engines = new List<EntityId>();
        long attackerPower = 0;
        long defenderPower = 0;
        bool attackersOnMap = false;
        ReadOnlySpan<EntityId> fighters = world.Combatants.Entities;
        Span<Combatant> combatants = world.Combatants.Values;
        for (int i = 0; i < fighters.Length; i++)
        {
            Combatant c = combatants[i];
            if (c.Hp <= 0 || !sim.Positions.TryGet(fighters[i], out Position p) || !Inside(p.TileX, p.TileY) || (c.Faction != attacker && c.Faction != defender))
            {
                continue;
            }

            UnitDef unit = content.Get<UnitDef>(c.Unit);
            if (unit.Engine is not null && !Raids.WagonRules.IsWagon(content, unit)) // step 4, wave 4.10: a train's wagon is no engine of the report
            {
                engines.Add(fighters[i]);
            }

            if (Combatants.IsVillager(sim, fighters[i]) || (c.Flags & CombatantConditions.Sheltered) != 0)
            {
                continue;
            }

            long power = PowerOf(content, unit);
            attackersOnMap |= c.Faction == attacker && world.PartyMembers.TryGet(fighters[i], out PartyMember m) && m.Party == party.Id;
            if (c.Faction == attacker)
            {
                attackerPower += power;
            }
            else
            {
                defenderPower += power;
            }
        }

        if (!attackersOnMap && party.Kind != PartyKind.Player)
        {
            foreach (PartyUnitCount entry2 in party.Composition)
            {
                attackerPower += PowerOf(content, content.Get<UnitDef>(entry2.Unit)) * entry2.Count;
            }
        }

        int[] squads = [.. world.Combat.Squads.Select(s => s.Number)];
        var setup = new BattleSetup(state.NextId, kind, sim.Tick, center, halfWidth, halfHeight, entry, attacker, defender, settlement, party.Id,
            kind == BattleKind.Assault ? squads : [], kind == BattleKind.Defense ? squads : [], fortifications.ToArray(), engines.ToArray(),
            kind == BattleKind.Defense ? AlarmRules.QuoteMilitia(sim).Cap : 0, Clamp(attackerPower), Clamp(defenderPower), attackerIntel, defenderIntel);
        var theatre = new BattleTheatre(setup, phase, sim.Tick, hp.ToArray()) { Party = ViewOf(world, party) };
        if (phase is BattlePhase.Fight or BattlePhase.Assault)
        {
            BeginFight(sim, world, theatre);
        }
        else
        {
            DeployWings(sim, world, theatre); // step 4 wave 4.6: the wings stand from the opening, and again when the fight begins
        }

        state.Add(theatre);
        foreach (EntityId engine in engines)
        {
            Combatant c = world.Combatants.Get(engine);
            theatre.Ledger.Add(new BattleLedgerLine(sim.Tick, BattleLedgerKind.Joined, engine, EntityId.None, c.Unit, 0, 0,
                c.Faction == attacker ? BattleSide.Attacker : BattleSide.Defender, HitKind.Melee, string.Empty));
        }

        (int x, int y) = (cx, cy);
        world.AddCombatEvent(sim.Tick, CombatEventKind.BattleOpened, EntityId.None, EntityId.None, BattleNames.Kinds[(int)kind],
            setup.Id.ToString(CultureInfo.InvariantCulture), x, y);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "Battle {id} opens: {kind} of party {party} in its {phase}; {forts} fortifications, power {a} against {d}",
            LogField.Of("id", setup.Id), LogField.Of("kind", BattleNames.Kinds[(int)kind]), LogField.Of("party", party.Id),
            LogField.Of("phase", BattleNames.Phases[(int)phase]), LogField.Of("forts", fortifications.Count), LogField.Of("a", setup.AttackerPower),
            LogField.Of("d", setup.DefenderPower));
        if (phase == BattlePhase.Deploy && world.Combat.Alarm.On)
        {
            City(sim).Shelter(true);
        }

        return theatre;
    }

    // Why no new theatre can be opened for `party` now, or null.
    private static string? WhyNotOpen(Simulation sim, GameWorld world, int party)
    {
        BattleTheatreState state = world.Combat.Battles;
        int open = 0;
        foreach (BattleTheatre theatre in state.Theatres)
        {
            if (theatre.Setup.Party == party)
            {
                return "the party has a theatre already";
            }

            open++;
        }

        return open >= sim.Content.Battle.MaxTheatres ? "too many theatres" : null;
    }

    private static BattleTheatre? Refuse(Simulation sim, int party, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "No battle theatre for party {party}: {why}", LogField.Of("party", party), LogField.Of("why", why));
        return null;
    }

    private static BattleSide? SideOf(BattleTheatre theatre, int faction) =>
        faction == theatre.Setup.AttackerFaction ? BattleSide.Attacker : faction == theatre.Setup.DefenderFaction ? BattleSide.Defender : null;

    private static BattlePartyView ViewOf(GameWorld world, PartyRecord party)
    {
        // A retreating raid's composition is the fighters that already left the map (RaidTactics.Leave): the theatre may close on them
        // in the tick the last one left, before the raid's end turns it home (iteration 2, step 3a-2).
        int survivors = party.State is PartyState.Returning or PartyState.Retreating || party.Kind == PartyKind.Player ? RaidParty.CountOf(party.Composition) : 0;
        int fallen = party.Kind == PartyKind.Player ? party.Slain : RaidParty.CountOf(party.FallenList);
        return new BattlePartyView(party.Kind == PartyKind.Player ? BattleSetup.None : party.Source, party.InitialCount, fallen, party.SoldiersLost,
            party.ResidentsLost, party.StacksTaken, survivors, (byte)party.Outcome);
    }

    private static bool TryGetParty(GameWorld world, int id, out PartyRecord party)
    {
        foreach (PartyRecord p in world.Factions.Parties)
        {
            if (p.Id == id)
            {
                party = p;
                return true;
            }
        }

        party = null!;
        return false;
    }

    private static long PowerOf(ContentCatalog content, UnitDef unit) => unit.Power > 0 ? unit.Power : content.Campaign.Estimate.PowerOf(unit.Id);

    private static int Clamp(long value) => (int)Math.Min(int.MaxValue, value);

    private static int Chebyshev(int ax, int ay, int bx, int by) => Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));

    private static (int X, int Y) CenterOf(GameWorld world, BattleTheatre theatre) => (theatre.Setup.CenterTile % world.Size, theatre.Setup.CenterTile / world.Size);

    // The result from the ledger and the world (03 §17.4): lists in ledger, then entity order.
    private static BattleResult BuildResult(Simulation sim, BattleTheatre theatre, BattleOutcome outcome, long endTick)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        BattleLedger ledger = theatre.Ledger;
        var fallen = new List<Casualty>();
        var carried = new List<Casualty>();
        var wounded = new List<EntityId>();
        var captives = new List<CaptiveMove>();
        var loot = new List<StackMove>();
        var spent = new SortedDictionary<int, int>();
        var routs = new List<string>();
        int[] routsBySide = new int[2];
        var joined = new List<BattleLedgerLine>();
        var hits = new SortedDictionary<int, (EntityId Building, int Before, int After)>();
        var lost = new List<EntityId>();
        foreach (BattleLedgerLine line in ledger.Lines)
        {
            switch (line.Kind)
            {
                case BattleLedgerKind.Joined:
                    joined.Add(line);
                    break;
                case BattleLedgerKind.Fell:
                    (line.Value == 1 ? carried : fallen).Add(new Casualty(line.Subject, line.Item, line.Side, line.Name, line.Cause)); // wave 4.17: 1 is wounded
                    break;
                case BattleLedgerKind.Captive:
                    captives.Add(new CaptiveMove(line.Subject, line.Count, line.Value));
                    break;
                case BattleLedgerKind.LootTaken:
                    loot.Add(new StackMove(line.Other, line.Subject, line.Item, line.Count));
                    break;
                case BattleLedgerKind.GoldTaken:
                    loot.Add(new StackMove(EntityId.None, line.Subject, line.Item, line.Count));
                    break;
                case BattleLedgerKind.LootReturned:
                    loot.Add(new StackMove(line.Subject, line.Other, line.Item, line.Count));
                    break;
                case BattleLedgerKind.Delivered:
                    loot.Add(new StackMove(EntityId.None, EntityId.None, line.Item, line.Count));
                    break;
                case BattleLedgerKind.Spent:
                    spent[line.Item.Value] = spent.GetValueOrDefault(line.Item.Value) + line.Count;
                    break;
                case BattleLedgerKind.BuildingHit:
                    hits[line.Subject.Index] = hits.TryGetValue(line.Subject.Index, out var h) ? h with { After = line.Value } : (line.Subject, line.Value + line.Count, line.Value);
                    break;
                case BattleLedgerKind.BuildingLost:
                    lost.Add(line.Subject);
                    break;
                case BattleLedgerKind.RoutCause:
                    if (routsBySide[(int)line.Side]++ < content.Battle.RoutCausesShown && !routs.Contains(line.Name))
                    {
                        routs.Add(line.Name);
                    }

                    break;
            }
        }

        // The wounded: survivors among those who joined below the data's share of their health.
        long woundedAt = content.Battle.WoundedHpPermille;
        foreach (BattleLedgerLine line in joined)
        {
            EntityId e = line.Subject;
            if (!ledger.HasFallen(e) && CombatRules.IsAlive(sim, e) && world.Combatants.TryGet(e, out Combatant c) && content.Get<UnitDef>(c.Unit).Engine is null
                && (long)c.Hp * Permille < (long)Combatants.MaxHp(sim, e) * woundedAt)
            {
                wounded.Add(e);
            }
        }

        wounded.Sort((a, b) => a.Index.CompareTo(b.Index));

        // The damage: the fortifications against their health at the start, then the other buildings struck and the buildings lost.
        var damage = new List<BuildingDamage>();
        var fortSet = new HashSet<EntityId>(theatre.Setup.Fortifications);
        for (int i = 0; i < theatre.Setup.Fortifications.Count; i++)
        {
            EntityId f = theatre.Setup.Fortifications[i];
            bool standing = world.Buildings.Has(f);
            int after = standing && world.Durabilities.TryGet(f, out Siege.Durability d) ? d.Hp : 0;
            int before = theatre.FortificationHp[i];
            if (!standing || after != before)
            {
                damage.Add(new BuildingDamage(f, before, after, !standing, standing && after == 0 && before > 0));
            }
        }

        foreach ((EntityId building, int before, int after) in hits.Values)
        {
            if (!fortSet.Contains(building))
            {
                bool standing = world.Buildings.Has(building);
                damage.Add(new BuildingDamage(building, before, standing ? after : 0, !standing, false));
            }
        }

        foreach (EntityId building in lost)
        {
            damage.Add(new BuildingDamage(building, 0, 0, true, false));
        }

        // The engines: lost, taken by the other side, or whole.
        var engines = new List<EngineFate>();
        foreach (EntityId engine in theatre.Setup.Engines)
        {
            BattleLedgerLine line = joined.Find(j => j.Subject == engine);
            int startFaction = line.Side == BattleSide.Attacker ? theatre.Setup.AttackerFaction : theatre.Setup.DefenderFaction;
            EngineFateKind fate = !CombatRules.IsAlive(sim, engine) || !world.Combatants.TryGet(engine, out Combatant c) ? EngineFateKind.Lost
                : c.Faction == startFaction ? EngineFateKind.Intact : EngineFateKind.Captured;
            engines.Add(new EngineFate(engine, line.Item, line.Side, fate));
        }

        ItemSpend[] spends = [.. spent.Select(s => new ItemSpend(new DefId(s.Key), s.Value))];
        (int fame, IReadOnlyList<RelationDelta> relations, int might, int adapt) = BattleOutcomeRules.Compute(sim, theatre, outcome);
        return new BattleResult(theatre.Id, outcome, endTick, fallen, wounded, captives, loot, damage, engines, spends, fame, relations, might, adapt, routs)
        {
            Carried = carried,
        };
    }
}
