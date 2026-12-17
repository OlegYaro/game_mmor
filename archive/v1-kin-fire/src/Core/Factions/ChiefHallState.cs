using Core.Determinism;
using Core.Entities;
using Core.Sim;

namespace Core.Factions;

/// <summary>What became of a stronghold's chief (concept rework step 4, wave 4.14, A3-33, <see cref="ChiefHallRules"/>).</summary>
public enum ChiefFate : byte
{
    /// <summary>He stands (or is off the map with his stronghold).</summary>
    None = 0,

    /// <summary>He fell in a fight: his banner is the player's.</summary>
    Fallen = 1,

    /// <summary>He got away through the back gate: no banner.</summary>
    Fled = 2,

    /// <summary>He yielded: to the player's chief in a duel, or with his garrison to the envoys.</summary>
    Yielded = 3,
}

/// <summary>How the duel of the player's chief with a stronghold's went (wave 4.14).</summary>
public enum ChiefDuel : byte
{
    /// <summary>No duel yet.</summary>
    None = 0,

    /// <summary>The player's chief won: the stronghold's chief and his garrison yielded.</summary>
    Won = 1,

    /// <summary>The player's chief lost and went down; the battle goes on without him.</summary>
    Lost = 2,
}

/// <summary>
/// The hall of the chief of stronghold <see cref="Settlement"/> (wave 4.14): kept only once something happened to him.
/// </summary>
/// <param name="Settlement">The stronghold's number.</param>
/// <param name="Fate">What became of its chief.</param>
/// <param name="Rallied">He rallied the garrison to the hall in this materialization.</param>
/// <param name="FleeUntil">While he runs for the back gate, the tick he is gone at; 0 otherwise.</param>
/// <param name="Duel">How the duel went.</param>
/// <param name="Won">The stronghold fell (plundered, taken or destroyed) with its chief fallen, fled or yielded: the hall is won.</param>
public readonly record struct ChiefHall(int Settlement, ChiefFate Fate, bool Rallied, long FleeUntil, ChiefDuel Duel, bool Won)
{
    /// <summary>True when nothing happened in the hall (such an entry is not kept).</summary>
    public bool IsDefault => Fate == ChiefFate.None && !Rallied && FleeUntil == 0 && Duel == ChiefDuel.None && !Won;
}

/// <summary>The save line of one <see cref="ChiefHall"/>.</summary>
/// <param name="Settlement">The stronghold's number.</param>
/// <param name="Fate">Its chief's fate by name (<c>none</c>, <c>fallen</c>, <c>fled</c>, <c>yielded</c>).</param>
/// <param name="Rallied">He rallied the garrison in this materialization.</param>
/// <param name="FleeUntil">The tick he is gone at while he runs; 0 otherwise.</param>
/// <param name="Duel">The duel by name (<c>none</c>, <c>won</c>, <c>lost</c>).</param>
/// <param name="Won">The hall is won.</param>
public sealed record ChiefHallDto(int Settlement, string Fate, bool Rallied, long FleeUntil, string Duel, bool Won);

/// <summary>
/// The halls of the strongholds' chiefs (concept rework step 4, wave 4.14, A3-33, <see cref="ChiefHallRules"/>), by settlement number. Part of the
/// <c>factions</c> hash after the readiness for war, only once a hall has an entry (<see cref="WriteState"/>), and saved as its own block
/// (<see cref="Write"/>, <see cref="Read"/>): a tail block of format v105 whose natural default is «nothing happened in any hall». The chief himself is
/// a fighter of the garrison on the map (found by his unit), so no entity is kept here.
/// </summary>
public sealed class ChiefHallState : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -515;

    /// <summary>The names of <see cref="ChiefFate"/> in the save, by value.</summary>
    public static IReadOnlyList<string> FateNames { get; } = ["none", "fallen", "fled", "yielded"];

    /// <summary>The names of <see cref="ChiefDuel"/> in the save, by value.</summary>
    public static IReadOnlyList<string> DuelNames { get; } = ["none", "won", "lost"];

    private readonly List<ChiefHall> _halls = [];

    /// <summary>The halls with an entry, by ascending settlement number.</summary>
    public IReadOnlyList<ChiefHall> Halls => _halls;

    /// <summary>True while no hall has an entry.</summary>
    public bool IsDefault => _halls.Count == 0;

    // The chiefs on the map in the tick AuraTick (not saved: rebuilt from the map once a tick, see ChiefHallRules.Aura).
    internal long AuraTick { get; set; } = -1;

    internal List<(EntityId Chief, byte Faction, int X, int Y, int Permille)> AuraChiefs { get; } = [];

    /// <summary>The entry of settlement <paramref name="settlement"/>, or a default one.</summary>
    public ChiefHall Of(int settlement)
    {
        int at = Find(settlement);
        return at >= 0 ? _halls[at] : new ChiefHall(settlement, ChiefFate.None, false, 0, ChiefDuel.None, false);
    }

    /// <summary>Writes <see cref="HashMarker"/>, the count and every entry; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_halls.Count);
        foreach (ChiefHall hall in _halls)
        {
            writer.WriteInt32(hall.Settlement);
            writer.WriteByte((byte)hall.Fate);
            writer.WriteBool(hall.Rallied);
            writer.WriteInt64(hall.FleeUntil);
            writer.WriteByte((byte)hall.Duel);
            writer.WriteBool(hall.Won);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public IReadOnlyList<ChiefHallDto>? Write() =>
        IsDefault ? null : [.. _halls.Select(h => new ChiefHallDto(h.Settlement, FateNames[(int)h.Fate], h.Rallied, h.FleeUntil, DuelNames[(int)h.Duel], h.Won))];

    /// <summary>
    /// Loads the save block <paramref name="dtos"/> into the halls of <paramref name="sim"/>, after its world is restored; null for none. Refused,
    /// with the block left empty, for an unknown settlement or name, a negative tick, a settlement twice or an entry with nothing in it.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, IReadOnlyList<ChiefHallDto>? dtos)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dtos is null ? null : "the chiefs' halls in a simulation without a world";
        }

        ChiefHallState state = world.Factions.ChiefHalls;
        state._halls.Clear();
        state.AuraTick = -1;
        state.AuraChiefs.Clear();
        if (dtos is null)
        {
            return null;
        }

        var halls = new List<ChiefHall>(dtos.Count);
        foreach (ChiefHallDto? dto in dtos)
        {
            if (dto is null || !StrategicSettlements.TryGet(world, dto.Settlement, out _))
            {
                return $"the chief's hall of settlement {dto?.Settlement} has no settlement";
            }

            int fate = IndexOf(FateNames, dto.Fate);
            int duel = IndexOf(DuelNames, dto.Duel);
            if (fate < 0 || duel < 0 || dto.FleeUntil < 0)
            {
                return $"the chief's hall of settlement {dto.Settlement} is invalid";
            }

            var hall = new ChiefHall(dto.Settlement, (ChiefFate)fate, dto.Rallied, dto.FleeUntil, (ChiefDuel)duel, dto.Won);
            if (hall.IsDefault || (halls.Count > 0 && halls[^1].Settlement >= hall.Settlement))
            {
                return $"the chief's hall of settlement {dto.Settlement} is empty or out of order";
            }

            halls.Add(hall);
        }

        state._halls.AddRange(halls);
        return null;
    }

    /// <summary>Keeps <paramref name="hall"/> (an entry with nothing in it is dropped).</summary>
    internal void Set(ChiefHall hall)
    {
        int at = Find(hall.Settlement);
        if (hall.IsDefault)
        {
            if (at >= 0)
            {
                _halls.RemoveAt(at);
            }

            return;
        }

        if (at >= 0)
        {
            _halls[at] = hall;
            return;
        }

        int insert = 0;
        while (insert < _halls.Count && _halls[insert].Settlement < hall.Settlement)
        {
            insert++;
        }

        _halls.Insert(insert, hall);
    }

    private int Find(int settlement)
    {
        for (int i = 0; i < _halls.Count; i++)
        {
            if (_halls[i].Settlement == settlement)
            {
                return i;
            }
        }

        return -1;
    }

    private static int IndexOf(IReadOnlyList<string> names, string? name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
