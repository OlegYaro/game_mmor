using System.Text.Json.Serialization;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Sim;

namespace Core.Battle;

/// <summary>An entity in the theatre's save block (index and generation).</summary>
/// <param name="Index">Entity index.</param>
/// <param name="Generation">Entity generation.</param>
public sealed record BattleEntityDto(int Index, int Generation);

/// <summary>What the theatre saw of its party (<see cref="BattlePartyView"/>) in the save block.</summary>
public sealed record BattlePartyDto(int Source, int InitialCount, int Fallen, int SoldiersLost, int ResidentsLost, int StacksTaken, int Survivors, int Outcome);

/// <summary>A ledger line in the save block: kinds, sides and causes by name, the item by its content id (null for none).</summary>
public sealed record BattleLedgerLineDto(long Tick, string Kind, BattleEntityDto Subject, BattleEntityDto Other, string? Item, int Count, int Value, string Side,
    string Cause, string Name);

/// <summary>
/// One theatre in the save block: its setup's fields, its phase, the fortifications' health, the party seen, the outcome and the ledger;
/// iteration 2 (Б23) <paramref name="Delegated"/> only while the player's side is given to its commander (an older file reads as not); step 4,
/// wave 4.3 <paramref name="Scale"/> only for a small raid (<see cref="BattleScale"/> by name; none reads as a full battle).
/// </summary>
public sealed record BattleTheatreDto(
    int Id,
    string Kind,
    long StartTick,
    int CenterTile,
    int HalfWidth,
    int HalfHeight,
    int EntryTile,
    int AttackerFaction,
    int DefenderFaction,
    int Settlement,
    int Party,
    IReadOnlyList<int> AttackerSquads,
    IReadOnlyList<int> DefenderSquads,
    IReadOnlyList<BattleEntityDto> Fortifications,
    IReadOnlyList<int> FortificationHp,
    IReadOnlyList<BattleEntityDto> Engines,
    int MilitiaCap,
    int AttackerPower,
    int DefenderPower,
    int AttackerIntelAge,
    int DefenderIntelAge,
    string Phase,
    long PhaseTick,
    long FightTick,
    BattlePartyDto Seen,
    string? Outcome,
    IReadOnlyList<BattleLedgerLineDto> Ledger,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Delegated = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Scale = null);

/// <summary>
/// The theatres' block of a save (iteration 2, Б21, ADR 0038): in format v24 a tail block with the natural default «no theatre», written
/// only while one lives or after the first (<see cref="BattleTheatreState.Write"/>); a file without it reads as none.
/// </summary>
/// <param name="NextId">The id the next theatre gets.</param>
/// <param name="Theatres">The theatres, by id.</param>
public sealed record BattleTheatresDto(int NextId, IReadOnlyList<BattleTheatreDto> Theatres);

/// <summary>
/// The battle theatres of a game (iteration 2, Б21, 03_combat_design §17.9, ADR 0038): at most <c>battle.json maxTheatres</c>, by id, and
/// the id of the next. Part of the <c>combat</c> hash, only once used (<see cref="CombatState.WriteState"/>), and saved as its own block
/// (<see cref="Write"/>, <see cref="Read"/>). <see cref="BattleRules"/> changes it. Also keeps the simulation's port (derived, never saved).
/// </summary>
public sealed class BattleTheatreState : IStateHashable
{
    /// <summary>The id of the first theatre.</summary>
    public const int FirstId = 1;

    private readonly List<BattleTheatre> _theatres = [];
    private IBattleCity? _port;

    /// <summary>The theatres, by id.</summary>
    public IReadOnlyList<BattleTheatre> Theatres => _theatres;

    /// <summary>The id the next theatre gets.</summary>
    public int NextId { get; private set; } = FirstId;

    /// <summary>True while no theatre was ever opened: the state of every game before the theatres.</summary>
    public bool IsDefault => _theatres.Count == 0 && NextId == FirstId;

    /// <summary>Writes the next id, the number of theatres, then each.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(NextId);
        writer.WriteInt32(_theatres.Count);
        foreach (BattleTheatre theatre in _theatres)
        {
            theatre.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public BattleTheatresDto? Write(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return IsDefault ? null : new BattleTheatresDto(NextId, [.. _theatres.Select(t => ToDto(content, t))]);
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the theatres of <paramref name="sim"/>, after its world (the faction table) is
    /// restored; null for none. Refused, with the state left empty, when the block is inconsistent: more than <c>maxTheatres</c>, ids
    /// out of order, an unknown kind, phase, side or item, a phase that does not belong to the kind, ticks in the future or out of order,
    /// an outcome without the result or a result without it, the health list not matching the fortifications, an open theatre whose raid
    /// or campaign is not in the table.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, BattleTheatresDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "battle theatres in a simulation without a world";
        }

        BattleTheatreState state = world.Combat.Battles;
        state._theatres.Clear();
        state.NextId = FirstId;
        if (dto is null)
        {
            return null;
        }

        var loaded = new List<BattleTheatre>();
        if (dto.NextId < FirstId || dto.Theatres is null || dto.Theatres.Count > sim.Content.Battle.MaxTheatres)
        {
            return $"battle theatres: next id {dto.NextId} or {dto.Theatres?.Count} theatres out of range";
        }

        int previous = FirstId - 1;
        foreach (BattleTheatreDto t in dto.Theatres)
        {
            if (t.Id <= previous || t.Id >= dto.NextId)
            {
                return $"battle theatre {t.Id}: id out of order";
            }

            previous = t.Id;
            if (FromDto(sim, t, out BattleTheatre? theatre) is { } problem)
            {
                return $"battle theatre {t.Id}: {problem}";
            }

            loaded.Add(theatre!);
        }

        state._theatres.AddRange(loaded);
        state.NextId = dto.NextId;
        return null;
    }

    internal IBattleCity Port(Simulation sim) => _port ??= new Economy.CityPort(sim);

    internal void Add(BattleTheatre theatre)
    {
        _theatres.Add(theatre);
        NextId = theatre.Id + 1;
    }

    // The theatres in their result lived their last tick.
    internal void RemoveClosed() => _theatres.RemoveAll(t => t.Phase == BattlePhase.Result);

    private static BattleTheatreDto ToDto(ContentCatalog content, BattleTheatre t)
    {
        BattleSetup s = t.Setup;
        BattlePartyView p = t.Party;
        return new BattleTheatreDto(s.Id, BattleNames.Kinds[(int)s.Kind], s.StartTick, s.CenterTile, s.HalfWidth, s.HalfHeight, s.EntryTile, s.AttackerFaction,
            s.DefenderFaction, s.Settlement, s.Party, [.. s.AttackerSquads], [.. s.DefenderSquads], [.. s.Fortifications.Select(Entity)], [.. t.FortificationHp],
            [.. s.Engines.Select(Entity)], s.MilitiaCap, s.AttackerPower, s.DefenderPower, s.AttackerIntelAge, s.DefenderIntelAge,
            BattleNames.Phases[(int)t.Phase], t.PhaseTick, t.FightTick,
            new BattlePartyDto(p.Source, p.InitialCount, p.Fallen, p.SoldiersLost, p.ResidentsLost, p.StacksTaken, p.Survivors, p.Outcome),
            t.Outcome is { } o ? BattleNames.Outcomes[(int)o] : null,
            [.. t.Ledger.Lines.Select(l => new BattleLedgerLineDto(l.Tick, BattleNames.LedgerKinds[(int)l.Kind], Entity(l.Subject), Entity(l.Other),
                l.Item.Value > 0 ? content.Get(l.Item).Id : null, l.Count, l.Value, BattleNames.Sides[(int)l.Side], BattleNames.HitKinds[(int)l.Cause], l.Name))],
            t.Delegated ? true : null,
            t.Scale == BattleScale.Full ? null : BattleNames.Scales[(int)t.Scale]);
    }

    private static string? FromDto(Simulation sim, BattleTheatreDto t, out BattleTheatre? theatre)
    {
        theatre = null;
        ContentCatalog content = sim.Content;
        long tick = sim.Tick;
        int kind = BattleNames.IndexOf(BattleNames.Kinds, t.Kind);
        int phase = BattleNames.IndexOf(BattleNames.Phases, t.Phase);
        int outcome = t.Outcome is null ? -1 : BattleNames.IndexOf(BattleNames.Outcomes, t.Outcome);
        int scale = t.Scale is null ? (int)BattleScale.Full : BattleNames.IndexOf(BattleNames.Scales, t.Scale);
        if (kind < 0 || (BattleKind)kind == BattleKind.Field || phase < 0 || (t.Outcome is not null && outcome < 0))
        {
            return $"unknown kind '{t.Kind}', phase '{t.Phase}' or outcome '{t.Outcome}'";
        }

        // Step 4, wave 4.3: only a defence of the city is ever small, and the scale is written only when it is.
        if (scale < 0 || (scale != (int)BattleScale.Full && (BattleKind)kind != BattleKind.Defense) || (t.Scale is not null && scale == (int)BattleScale.Full))
        {
            return $"scale '{t.Scale}' does not belong to a {t.Kind}";
        }

        bool defense = (BattleKind)kind == BattleKind.Defense;
        var p = (BattlePhase)phase;
        bool fits = p == BattlePhase.Result || (defense ? p is BattlePhase.Threat or BattlePhase.Deploy or BattlePhase.Fight
            : p is BattlePhase.Approach or BattlePhase.Assault or BattlePhase.Withdraw);
        if (!fits || (p == BattlePhase.Result) != (outcome >= 0))
        {
            return $"phase '{t.Phase}' with outcome '{t.Outcome}' does not belong to a {t.Kind}";
        }

        if (t.StartTick < 0 || t.StartTick > tick || t.PhaseTick < t.StartTick || t.PhaseTick > tick || t.FightTick > tick
            || (t.FightTick >= 0 && t.FightTick < t.StartTick) || t.FightTick < -1)
        {
            return $"ticks {t.StartTick}, {t.PhaseTick}, {t.FightTick} out of order at tick {tick}";
        }

        int size = sim.World!.Size;
        if (t.CenterTile < 0 || t.CenterTile >= size * size || t.HalfWidth < 0 || t.HalfHeight < 0 || t.Fortifications is null || t.FortificationHp is null
            || t.Fortifications.Count != t.FortificationHp.Count || t.FortificationHp.Any(h => h < 0) || t.Engines is null || t.Ledger is null || t.Seen is null)
        {
            return "bounds, fortifications or lists are invalid";
        }

        if (p != BattlePhase.Result && !PartyLives(sim.World, t.Party, defense))
        {
            return $"its {(defense ? "raid" : "campaign")} {t.Party} is not in the faction table";
        }

        var lines = new List<BattleLedgerLine>(t.Ledger.Count);
        long previous = t.StartTick;
        foreach (BattleLedgerLineDto l in t.Ledger)
        {
            int lk = BattleNames.IndexOf(BattleNames.LedgerKinds, l.Kind);
            int side = BattleNames.IndexOf(BattleNames.Sides, l.Side);
            int cause = BattleNames.IndexOf(BattleNames.HitKinds, l.Cause);
            DefId item = default;
            if (lk < 0 || side < 0 || cause < 0 || l.Tick < previous || l.Tick > tick || l.Subject is null || l.Other is null
                || (l.Item is not null && !content.TryGetId(l.Item, out item)))
            {
                return $"ledger line {l} is invalid or out of order";
            }

            previous = l.Tick;
            lines.Add(new BattleLedgerLine(l.Tick, (BattleLedgerKind)lk, Entity(l.Subject), Entity(l.Other), item, l.Count, l.Value, (BattleSide)side,
                (HitKind)cause, l.Name ?? string.Empty));
        }

        var setup = new BattleSetup(t.Id, (BattleKind)kind, t.StartTick, t.CenterTile, t.HalfWidth, t.HalfHeight, t.EntryTile, t.AttackerFaction,
            t.DefenderFaction, t.Settlement, t.Party, t.AttackerSquads?.ToArray() ?? [], t.DefenderSquads?.ToArray() ?? [],
            t.Fortifications.Select(Entity).ToArray(), t.Engines.Select(Entity).ToArray(), t.MilitiaCap, t.AttackerPower, t.DefenderPower,
            t.AttackerIntelAge, t.DefenderIntelAge);
        theatre = new BattleTheatre(setup, p, t.PhaseTick, t.FortificationHp.ToArray())
        {
            FightTick = t.FightTick,
            Party = new BattlePartyView(t.Seen.Source, t.Seen.InitialCount, t.Seen.Fallen, t.Seen.SoldiersLost, t.Seen.ResidentsLost, t.Seen.StacksTaken,
                t.Seen.Survivors, (byte)Math.Clamp(t.Seen.Outcome, 0, byte.MaxValue)),
            Outcome = outcome >= 0 ? (BattleOutcome)outcome : null,
            Delegated = t.Delegated == true,
            Scale = (BattleScale)scale,
        };
        theatre.Ledger.Load(lines);
        return null;
    }

    private static bool PartyLives(GameWorld world, int id, bool raid)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Id == id)
            {
                return raid ? party.Kind != PartyKind.Player : party.IsCampaign;
            }
        }

        return false;
    }

    private static BattleEntityDto Entity(EntityId e) => new(e.Index, e.Generation);

    private static EntityId Entity(BattleEntityDto e) => new(e.Index, e.Generation);
}
