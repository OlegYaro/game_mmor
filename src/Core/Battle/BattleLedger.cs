using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;

namespace Core.Battle;

/// <summary>What a line of a theatre's ledger records (iteration 2, Б21, 03_combat_design §17.4). Saved by name; append only.</summary>
public enum BattleLedgerKind : byte
{
    /// <summary>A fighter came into the battle: <see cref="BattleLedgerLine.Item"/> its unit, its side, the resident's name (or empty).</summary>
    Joined = 0,

    /// <summary>A fighter fell (<see cref="BattleRules.OnFell"/>): <see cref="BattleLedgerLine.Other"/> the killer, the unit, the side, the name, the cause.</summary>
    Fell = 1,

    /// <summary>A raider (<see cref="BattleLedgerLine.Subject"/>) took a stack out of a storage (<see cref="BattleLedgerLine.Other"/>) through the port.</summary>
    LootTaken = 2,

    /// <summary>A stack came back into the city (<see cref="BattleLedgerLine.Other"/> the storage, or none) from a fallen thief (<see cref="BattleLedgerLine.Subject"/>).</summary>
    LootReturned = 3,

    /// <summary>A raider took gold out of the treasury (<see cref="BattleLedgerLine.Item"/> the gold item).</summary>
    GoldTaken = 4,

    /// <summary>Ammunition used up through the port (arrows, the cauldron's wood, a ladder's wood).</summary>
    Spent = 5,

    /// <summary>A campaign's supplies taken out of the storages through the port.</summary>
    SuppliesTaken = 6,

    /// <summary>A campaign's supplies carried home into the storages (<see cref="BattleLedgerLine.Count"/> what arrived).</summary>
    SuppliesReturned = 7,

    /// <summary>A camp's plunder brought into the city (<see cref="BattleLedgerLine.Count"/> what arrived; gold: the gold item).</summary>
    Delivered = 8,

    /// <summary>The villagers went to the shelters (<see cref="BattleLedgerLine.Count"/> 1) or back to their work (0).</summary>
    Shelter = 9,

    /// <summary>A villager (<see cref="BattleLedgerLine.Subject"/>) was called to the militia.</summary>
    Drafted = 10,

    /// <summary>A member of the militia (<see cref="BattleLedgerLine.Subject"/>) was sent back to its work.</summary>
    Released = 11,

    /// <summary>A building (<see cref="BattleLedgerLine.Subject"/>) lost <see cref="BattleLedgerLine.Count"/> health through the port, <see cref="BattleLedgerLine.Value"/> left.</summary>
    BuildingHit = 12,

    /// <summary>
    /// A building (<see cref="BattleLedgerLine.Subject"/>) left the map during the battle; the result counts it lost. Step 2 (CUT-24): the
    /// razed huts that wrote it are cut and no rule writes it now; the kind and its save name stay.
    /// </summary>
    BuildingLost = 13,

    /// <summary>A captive (<see cref="BattleLedgerLine.Subject"/>) was taken from faction <see cref="BattleLedgerLine.Count"/> by faction <see cref="BattleLedgerLine.Value"/>.</summary>
    Captive = 14,

    /// <summary>A morale cause of a routed squad (<see cref="BattleLedgerLine.Name"/> its text key, the side).</summary>
    RoutCause = 15,

    /// <summary>
    /// The place was taken (<see cref="BattleRules.OnTaken"/>): <see cref="BattleLedgerLine.Name"/> the chief's deed
    /// (<see cref="Heroes.ChiefDeeds"/>), <see cref="BattleLedgerLine.Item"/> the relation reason with the beaten faction.
    /// </summary>
    Taken = 16,

    /// <summary>
    /// Step 4, wave 4.18 (A3-28): a regiment of the attacking player stood first on the enemy's wall (<see cref="BattleLedgerLine.Subject"/> its leader,
    /// <see cref="BattleLedgerLine.Count"/> the squad's id); written once per theatre.
    /// </summary>
    FirstOnWall = 17,
}

/// <summary>
/// One line of a theatre's ledger (iteration 2, Б21, 03_combat_design §17.4 and §17.9): a value, written at the moment the thing
/// happened, in integers. Fields a kind does not use are <see cref="EntityId.None"/>, <c>default</c>, 0 or empty.
/// </summary>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Subject">The entity it is about.</param>
/// <param name="Other">The other entity (the storage, the killer).</param>
/// <param name="Item">The item, or the unit of a fighter.</param>
/// <param name="Count">How many (or the kind's first number).</param>
/// <param name="Value">The kind's second number.</param>
/// <param name="Side">The side of a fighter.</param>
/// <param name="Cause">What struck (a fall, a building hit).</param>
/// <param name="Name">A resident's name, a deed or a text key.</param>
public readonly record struct BattleLedgerLine(long Tick, BattleLedgerKind Kind, EntityId Subject, EntityId Other, DefId Item, int Count, int Value,
    BattleSide Side, HitKind Cause, string Name) : IStateHashable
{
    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt64(Tick);
        writer.WriteByte((byte)Kind);
        Subject.WriteState(writer);
        Other.WriteState(writer);
        writer.WriteInt32(Item.Value);
        writer.WriteInt32(Count);
        writer.WriteInt32(Value);
        writer.WriteByte((byte)Side);
        writer.WriteByte((byte)Cause);
        writer.WriteString(Name ?? string.Empty);
    }
}

/// <summary>
/// The ledger of a battle theatre (iteration 2, Б21, 03_combat_design §17.4, §17.9): the lines the port, the deaths and the theatre's
/// own steps write, in the order they happened (tick, then the order of the calls, which follows the entity order of the systems).
/// The <see cref="BattleResult"/> is built from it when the theatre closes. Adding a line allocates nothing beyond the list's growth;
/// ammunition and supplies of the same item in the same tick share one line.
/// </summary>
public sealed class BattleLedger : IStateHashable
{
    private readonly List<BattleLedgerLine> _lines = [];
    private readonly HashSet<EntityId> _joined = [];
    private readonly HashSet<EntityId> _fallen = [];

    /// <summary>The lines, oldest first.</summary>
    public IReadOnlyList<BattleLedgerLine> Lines => _lines;

    /// <summary>True when <paramref name="entity"/> came into the battle (a <see cref="BattleLedgerKind.Joined"/> line).</summary>
    public bool HasJoined(EntityId entity) => _joined.Contains(entity);

    /// <summary>True when <paramref name="entity"/> fell in the battle (a <see cref="BattleLedgerKind.Fell"/> line).</summary>
    public bool HasFallen(EntityId entity) => _fallen.Contains(entity);

    /// <summary>The last <see cref="BattleLedgerKind.Shelter"/> line's value: 1 in the shelters, 0 back at work, -1 before the first.</summary>
    public int LastShelter { get; private set; } = -1;

    /// <summary>Step 4, wave 4.18: the squad of the first <see cref="BattleLedgerKind.FirstOnWall"/> line, 0 before it (derived from the lines).</summary>
    public int FirstOnWall { get; private set; }

    /// <summary>The sum of <see cref="BattleLedgerLine.Count"/> over the lines of <paramref name="kind"/>.</summary>
    public long Sum(BattleLedgerKind kind)
    {
        long sum = 0;
        foreach (BattleLedgerLine line in _lines)
        {
            sum += line.Kind == kind ? line.Count : 0;
        }

        return sum;
    }

    /// <summary>The number of lines of <paramref name="kind"/>.</summary>
    public int CountOf(BattleLedgerKind kind)
    {
        int count = 0;
        foreach (BattleLedgerLine line in _lines)
        {
            count += line.Kind == kind ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// Adds <paramref name="line"/>. Ammunition and supplies of the item and tick of the last line add to it; a second
    /// <see cref="BattleLedgerKind.Joined"/> or <see cref="BattleLedgerKind.Fell"/> of one entity is dropped.
    /// </summary>
    internal void Add(in BattleLedgerLine line)
    {
        if (line.Kind == BattleLedgerKind.Joined && !_joined.Add(line.Subject))
        {
            return;
        }

        if (line.Kind == BattleLedgerKind.Fell && !_fallen.Add(line.Subject))
        {
            return;
        }

        if (line.Kind is BattleLedgerKind.Spent or BattleLedgerKind.SuppliesTaken && _lines.Count > 0)
        {
            BattleLedgerLine last = _lines[^1];
            if (last.Kind == line.Kind && last.Tick == line.Tick && last.Item == line.Item)
            {
                _lines[^1] = last with { Count = last.Count + line.Count };
                return;
            }
        }

        LastShelter = line.Kind == BattleLedgerKind.Shelter ? line.Count : LastShelter;
        FirstOnWall = line.Kind == BattleLedgerKind.FirstOnWall && FirstOnWall == 0 ? line.Count : FirstOnWall;
        _lines.Add(line);
    }

    /// <summary>Replaces every line with <paramref name="lines"/> (a load; checked by the caller).</summary>
    internal void Load(IEnumerable<BattleLedgerLine> lines)
    {
        _lines.Clear();
        _joined.Clear();
        _fallen.Clear();
        LastShelter = -1;
        FirstOnWall = 0;
        foreach (BattleLedgerLine line in lines)
        {
            _lines.Add(line);
            LastShelter = line.Kind == BattleLedgerKind.Shelter ? line.Count : LastShelter;
            FirstOnWall = line.Kind == BattleLedgerKind.FirstOnWall && FirstOnWall == 0 ? line.Count : FirstOnWall;
            if (line.Kind == BattleLedgerKind.Joined)
            {
                _joined.Add(line.Subject);
            }
            else if (line.Kind == BattleLedgerKind.Fell)
            {
                _fallen.Add(line.Subject);
            }
        }
    }

    /// <summary>Writes the number of lines, then each.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(_lines.Count);
        foreach (BattleLedgerLine line in _lines)
        {
            line.WriteState(writer);
        }
    }
}
