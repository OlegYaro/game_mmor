using Core.Determinism;
using Core.Sim;

namespace Core.Factions;

/// <summary>Where the Great Horde of a game is (wave 4b, Г7, <see cref="HordeRules"/>). Values are hashed; save names in <see cref="HordeState.StageNames"/>. Append only.</summary>
public enum HordeStage : byte
{
    /// <summary>No Horde: nobody declared one yet, or the last one was not beaten off and the chiefs may declare again.</summary>
    None = 0,

    /// <summary>A chief declared it: the letter came, the camps gather until <see cref="HordeState.MarchTick"/>.</summary>
    Declared = 1,

    /// <summary>It marches on the player's town as the raid party <see cref="HordeState.Party"/>.</summary>
    Marching = 2,

    /// <summary>It was beaten off: the stronghold is weakened until <see cref="HordeState.WeakUntilTick"/>; no Horde comes again.</summary>
    Beaten = 3,
}

/// <summary>The save block of <see cref="HordeState"/>: the stage by its name, the faction by its number.</summary>
/// <param name="Stage">One of <see cref="HordeState.StageNames"/>.</param>
/// <param name="Faction">The faction whose chief declared the Horde; 0 without one.</param>
/// <param name="Stronghold">The settlement number of the chief's stronghold; 0 without one.</param>
/// <param name="DeclaredTick">Tick it was declared; -1 without one.</param>
/// <param name="MarchTick">Tick it marches; -1 without one.</param>
/// <param name="Party">The raid party of the marching Horde; 0 otherwise.</param>
/// <param name="Fighters">Fighters it marched with; 0 before it marched.</param>
/// <param name="BeatenTick">Tick it was beaten off; -1 before.</param>
/// <param name="WeakUntilTick">Tick the stronghold's weakness ends; -1 without one.</param>
/// <param name="WeakGarrison">The garrison the weakened stronghold does not grow beyond until <paramref name="WeakUntilTick"/>.</param>
/// <param name="Failed">Hordes the player did not beat off (each set the settlement back).</param>
public sealed record HordeDto(string Stage, int Faction, int Stronghold, long DeclaredTick, long MarchTick, int Party, int Fighters, long BeatenTick,
    long WeakUntilTick, int WeakGarrison, int Failed);

/// <summary>
/// The Great Horde of a game (wave 4b, Г7, AR3, 05_progression §4.4): its stage, the chief who declared it and his stronghold, its timeline,
/// its party and the stronghold's weakness after it was beaten off (<see cref="HordeRules"/>). Part of the <c>factions</c> hash after the
/// table's other blocks, only once a Horde was declared (<see cref="WriteState"/>), and saved as its own block (<see cref="Write"/>,
/// <see cref="Read"/>): a tail block of format v25 whose natural default is «no Horde yet».
/// </summary>
public sealed class HordeState : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -473;

    /// <summary>Save names of <see cref="HordeStage"/>, indexed by value (append only).</summary>
    public static IReadOnlyList<string> StageNames { get; } = ["none", "declared", "marching", "beaten"];

    /// <summary>The stage.</summary>
    public HordeStage Stage { get; private set; }

    /// <summary>The faction whose chief declared it; 0 without one.</summary>
    public byte Faction { get; private set; }

    /// <summary>The settlement number of the chief's stronghold; 0 without one.</summary>
    public int Stronghold { get; private set; }

    /// <summary>Tick it was declared; <see cref="FactionTable.Never"/> without one.</summary>
    public long DeclaredTick { get; private set; } = FactionTable.Never;

    /// <summary>Tick it marches; <see cref="FactionTable.Never"/> without one.</summary>
    public long MarchTick { get; private set; } = FactionTable.Never;

    /// <summary>The raid party of the marching Horde; 0 otherwise.</summary>
    public int Party { get; private set; }

    /// <summary>Fighters it marched with; 0 before it marched.</summary>
    public int Fighters { get; private set; }

    /// <summary>Tick it was beaten off; <see cref="FactionTable.Never"/> before.</summary>
    public long BeatenTick { get; private set; } = FactionTable.Never;

    /// <summary>Tick the stronghold's weakness ends; <see cref="FactionTable.Never"/> without one.</summary>
    public long WeakUntilTick { get; private set; } = FactionTable.Never;

    /// <summary>The garrison the weakened stronghold does not grow beyond until <see cref="WeakUntilTick"/>.</summary>
    public int WeakGarrison { get; private set; }

    /// <summary>Hordes the player did not beat off.</summary>
    public int Failed { get; private set; }

    /// <summary>True while no Horde was ever declared: the state of every game before wave 4b.</summary>
    public bool IsDefault => Stage == HordeStage.None && Failed == 0;

    /// <summary>Writes <see cref="HashMarker"/> and every field in declaration order; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteByte((byte)Stage);
        writer.WriteByte(Faction);
        writer.WriteInt32(Stronghold);
        writer.WriteInt64(DeclaredTick);
        writer.WriteInt64(MarchTick);
        writer.WriteInt32(Party);
        writer.WriteInt32(Fighters);
        writer.WriteInt64(BeatenTick);
        writer.WriteInt64(WeakUntilTick);
        writer.WriteInt32(WeakGarrison);
        writer.WriteInt32(Failed);
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public HordeDto? Write() => IsDefault ? null
        : new HordeDto(StageNames[(int)Stage], Faction, Stronghold, DeclaredTick, MarchTick, Party, Fighters, BeatenTick, WeakUntilTick, WeakGarrison, Failed);

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the Horde of <paramref name="sim"/>, after its world (the faction table) is restored; null
    /// for none (no Horde yet). Refused, with the block left at its default, when the stage is unknown, a count is negative, a Horde without a
    /// stage keeps fields, or a Horde names a faction that is not an AI faction, a stronghold that is not that faction's settlement, ticks in the
    /// future or out of order, or fields its stage does not have.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, HordeDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "the horde in a simulation without a world";
        }

        HordeState state = world.Factions.Horde;
        state.Reset();
        state.Failed = 0;
        if (dto is null)
        {
            return null;
        }

        int stage = -1;
        for (int i = 0; i < StageNames.Count; i++)
        {
            stage = string.Equals(StageNames[i], dto.Stage, StringComparison.Ordinal) ? i : stage;
        }

        if (Problem(sim, world, dto, stage) is { } problem)
        {
            return problem;
        }

        state.Stage = (HordeStage)stage;
        state.Faction = (byte)dto.Faction;
        state.Stronghold = dto.Stronghold;
        state.DeclaredTick = dto.DeclaredTick;
        state.MarchTick = dto.MarchTick;
        state.Party = dto.Party;
        state.Fighters = dto.Fighters;
        state.BeatenTick = dto.BeatenTick;
        state.WeakUntilTick = dto.WeakUntilTick;
        state.WeakGarrison = dto.WeakGarrison;
        state.Failed = dto.Failed;
        return null;
    }

    /// <summary>The chief of <paramref name="faction"/> declares the Horde from <paramref name="stronghold"/> at <paramref name="tick"/>; it marches at <paramref name="march"/>.</summary>
    internal void Declare(byte faction, int stronghold, long tick, long march)
    {
        Reset();
        (Stage, Faction, Stronghold, DeclaredTick, MarchTick) = (HordeStage.Declared, faction, stronghold, tick, march);
    }

    /// <summary>The declared Horde marches as party <paramref name="party"/> with <paramref name="fighters"/> fighters.</summary>
    internal void March(int party, int fighters) => (Stage, Party, Fighters) = (HordeStage.Marching, party, fighters);

    /// <summary>The Horde was beaten off at <paramref name="tick"/>: the stronghold keeps at most <paramref name="garrison"/> until <paramref name="until"/>.</summary>
    internal void Beat(long tick, int garrison, long until) => (Stage, Party, BeatenTick, WeakGarrison, WeakUntilTick) = (HordeStage.Beaten, 0, tick, garrison, until);

    /// <summary>The Horde was not beaten off: none now, and the chiefs may declare again.</summary>
    internal void Fail()
    {
        Reset();
        Failed++;
    }

    /// <summary>The declared Horde is called off (its stronghold fell before it marched): none now, nothing counted.</summary>
    internal void CallOff() => Reset();

    // Every field but the count of the failed Hordes back to «no Horde».
    private void Reset()
    {
        (Stage, Faction, Stronghold, DeclaredTick, MarchTick, Party, Fighters) = (HordeStage.None, 0, 0, FactionTable.Never, FactionTable.Never, 0, 0);
        (BeatenTick, WeakUntilTick, WeakGarrison) = (FactionTable.Never, FactionTable.Never, 0);
    }

    private static string? Problem(Simulation sim, GameWorld world, HordeDto dto, int index)
    {
        long now = sim.Tick;
        if (index < 0)
        {
            return $"the horde's stage '{dto.Stage}' is unknown";
        }

        HordeStage stage = (HordeStage)index;
        if (dto.Failed < 0 || dto.Fighters < 0 || dto.WeakGarrison < 0 || dto.Party < 0)
        {
            return "the horde has a negative count";
        }

        if (stage == HordeStage.None)
        {
            return dto.Faction != 0 || dto.Stronghold != 0 || dto.DeclaredTick != FactionTable.Never || dto.MarchTick != FactionTable.Never || dto.Party != 0
                || dto.Fighters != 0 || dto.BeatenTick != FactionTable.Never || dto.WeakUntilTick != FactionTable.Never || dto.WeakGarrison != 0
                ? "a horde without a stage keeps fields"
                : null;
        }

        if (!FactionIds.IsAi(sim.Content, dto.Faction) || !StrategicSettlements.TryGet(world, dto.Stronghold, out SettlementRecord stronghold)
            || stronghold.Faction != dto.Faction)
        {
            return $"the horde's faction {dto.Faction} or stronghold {dto.Stronghold} is unknown";
        }

        if (dto.DeclaredTick < 0 || dto.DeclaredTick > now || dto.MarchTick < dto.DeclaredTick)
        {
            return "the horde's ticks are in the future or out of order";
        }

        return stage switch
        {
            HordeStage.Declared when dto.Party != 0 || dto.Fighters != 0 || dto.BeatenTick != FactionTable.Never || dto.WeakUntilTick != FactionTable.Never =>
                "a declared horde has fields of a later stage",
            HordeStage.Marching when dto.Party == 0 || dto.MarchTick > now || dto.BeatenTick != FactionTable.Never || dto.WeakUntilTick != FactionTable.Never =>
                "a marching horde has no party, has not marched yet or has fields of a later stage",
            HordeStage.Beaten when dto.Party != 0 || dto.BeatenTick < dto.MarchTick || dto.BeatenTick > now || dto.WeakUntilTick < dto.BeatenTick =>
                "a beaten horde has a party or ticks out of order",
            _ => null,
        };
    }
}
