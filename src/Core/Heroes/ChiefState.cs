using Core.Content;
using Core.Determinism;

namespace Core.Heroes;

/// <summary>A piece of gear the smith works on (wave 5a, AP11): ready at <paramref name="ReadyTick"/>.</summary>
/// <param name="Gear">The gear.</param>
/// <param name="ReadyTick">Tick the piece is ready and goes to the chief.</param>
public readonly record struct ForgeOrder(DefId Gear, long ReadyTick);

/// <summary>A freed captive waiting at its place for a free house (wave 5a, AP6).</summary>
/// <param name="Point">Index of the place of power (point of interest).</param>
/// <param name="Profession">The captive's profession.</param>
/// <param name="UntilTick">Tick it gives up and goes to the people.</param>
public readonly record struct WaitingCaptive(int Point, DefId Profession, long UntilTick);

/// <summary>The fighters a place of power's guard lost to the player and has not made up yet (wave 5a, AP5).</summary>
/// <param name="Point">Index of the place of power.</param>
/// <param name="LostPoints">Guard points lost.</param>
/// <param name="UntilTick">Tick the guard is whole again.</param>
public readonly record struct PlaceWound(int Point, int LostPoints, long UntilTick);

/// <summary>
/// A decree of the chief (frame K-3, wave 5b, <see cref="EdictRules"/>): in force from <paramref name="StartTick"/> while the tick is
/// below <paramref name="UntilTick"/>, then resting until its rest is over (the record is dropped then).
/// </summary>
/// <param name="Edict">Decree id.</param>
/// <param name="StartTick">Tick it was issued.</param>
/// <param name="UntilTick">First tick it is no longer in force.</param>
public readonly record struct EdictRecord(string Edict, long StartTick, long UntilTick);

/// <summary>
/// The state of the hero as chief (wave 5a, frame K-3 «вождь», format v24, ADR 0026): fame (= the hero's experience; the level
/// follows from it), the talents chosen in order, the spare gear of the armory, the blueprints known, the forge's orders, the
/// captives waiting for a house, the wounds of the places of power, the day's big deals; and wave 5b: the decrees in force or at
/// rest (<see cref="EdictRules"/>), the party's goal, mode, milestones and outcome, the ruin clock and the setbacks
/// (<see cref="PartyRules"/>). The worn gear is the hero's <see cref="Inventory.Equipment"/>.
/// </summary>
public sealed class ChiefState
{
    /// <summary>The default party mode (Q2: a soft catastrophe).</summary>
    public const string DefaultMode = PartyModeDef.DefaultId;

    private readonly List<DefId> _talents = [];
    private readonly List<DefId> _armory = [];
    private readonly List<DefId> _blueprints = [];
    private readonly List<ForgeOrder> _forge = [];
    private readonly List<WaitingCaptive> _captives = [];
    private readonly List<PlaceWound> _wounds = [];
    private readonly List<EdictRecord> _edicts = [];

    /// <summary>Fame earned (never falls).</summary>
    public int Fame { get; internal set; }

    /// <summary>The talents chosen, in the order they were chosen.</summary>
    public IReadOnlyList<DefId> Talents => _talents;

    /// <summary>Spare gear (not worn), in the order it came.</summary>
    public IReadOnlyList<DefId> Armory => _armory;

    /// <summary>Gear whose blueprints the chief knows, ascending by id value.</summary>
    public IReadOnlyList<DefId> Blueprints => _blueprints;

    /// <summary>The forge's orders, in the order they were given.</summary>
    public IReadOnlyList<ForgeOrder> ForgeOrders => _forge;

    /// <summary>Captives waiting for a free house, in the order they were freed.</summary>
    public IReadOnlyList<WaitingCaptive> WaitingCaptives => _captives;

    /// <summary>Wounds of the places of power, ascending by point.</summary>
    public IReadOnlyList<PlaceWound> Wounds => _wounds;

    /// <summary>Game day of <see cref="BigDeals"/>; -1 before the first big deal.</summary>
    public long BigDealDay { get; internal set; } = -1;

    /// <summary>Big deals that brought fame on <see cref="BigDealDay"/>.</summary>
    public int BigDeals { get; internal set; }

    /// <summary>Repelled raids that left a trophy (the next trophy is <see cref="ChiefBalanceDef.Trophies"/> at this index).</summary>
    public int TrophiesGiven { get; internal set; }

    /// <summary>Decrees in force or at rest, in the order they were issued (wave 5b).</summary>
    public IReadOnlyList<EdictRecord> Edicts => _edicts;

    /// <summary>The party's goal id; empty: the data's default (wave 5b).</summary>
    public string Goal { get; internal set; } = string.Empty;

    /// <summary>The party's mode (wave 5b).</summary>
    public string Mode { get; internal set; } = DefaultMode;

    /// <summary>Milestones of the goal reached (wave 5b).</summary>
    public int Milestone { get; internal set; }

    /// <summary>The party's outcome: <see cref="PartyRules.None"/>, <see cref="PartyRules.Victory"/> or <see cref="PartyRules.Defeat"/> (wave 5b).</summary>
    public string Outcome { get; internal set; } = PartyRules.None;

    /// <summary>Tick of <see cref="Outcome"/>; -1 without one.</summary>
    public long OutcomeTick { get; internal set; } = -1;

    /// <summary>Tick since which the settlement has had no resident (counted after the founding); -1 while it has one (wave 5b).</summary>
    public long RuinSinceTick { get; internal set; } = -1;

    /// <summary>Times the settlement was set back (the soft mode, wave 5b).</summary>
    public int Setbacks { get; internal set; }

    /// <summary>
    /// Concept rework step 1 (A2-38): «лёгкая разведка», chosen with the party — the camp a raid came from is explored when the raid ends, as
    /// before decision Р5; off by default (a scout goes on the raid's track, <see cref="Raids.Scouting"/>).
    /// </summary>
    public bool EasyScouting { get; internal set; }

    /// <summary>True while every field has its default (a new game, or a save before format v24): then it adds nothing to the state hash.</summary>
    public bool IsDefault => Fame == 0 && _talents.Count == 0 && _armory.Count == 0 && _blueprints.Count == 0 && _forge.Count == 0 && _captives.Count == 0
        && _wounds.Count == 0 && BigDealDay == -1 && BigDeals == 0 && TrophiesGiven == 0 && _edicts.Count == 0 && Goal.Length == 0
        && Mode == DefaultMode && Milestone == 0 && Outcome == PartyRules.None && OutcomeTick == -1 && RuinSinceTick == -1 && Setbacks == 0 && !EasyScouting;

    internal List<DefId> TalentList => _talents;

    // The effects of the chosen talents (ChiefRules), valid while EffectCacheCount equals the number of talents.
    internal int[]? EffectCache { get; set; }

    internal int EffectCacheCount { get; set; } = -1;

    internal List<DefId> ArmoryList => _armory;

    internal List<DefId> BlueprintList => _blueprints;

    internal List<ForgeOrder> ForgeList => _forge;

    internal List<WaitingCaptive> CaptiveList => _captives;

    internal List<PlaceWound> WoundList => _wounds;

    internal List<EdictRecord> EdictList => _edicts;

    // Bumped whenever the decrees change (EdictRules), so the effects' cache (ChiefRules) is rebuilt.
    internal int EdictVersion { get; set; }

    // The decrees' version and the tick the cached effects stay valid until (the first end of a decree in force).
    internal int EffectCacheEdicts { get; set; } = -1;

    internal long EffectCacheUntil { get; set; } = -1;

    /// <summary>Replaces everything with a saved state (the lists are copied).</summary>
    internal void Load(ChiefSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Fame = snapshot.Fame;
        Reset(_talents, snapshot.Talents);
        EffectCache = null;
        EffectCacheCount = -1;
        Reset(_armory, snapshot.Armory);
        Reset(_blueprints, snapshot.Blueprints);
        Reset(_forge, snapshot.ForgeOrders);
        Reset(_captives, snapshot.WaitingCaptives);
        Reset(_wounds, snapshot.Wounds);
        BigDealDay = snapshot.BigDealDay;
        BigDeals = snapshot.BigDeals;
        TrophiesGiven = snapshot.TrophiesGiven;
        Reset(_edicts, snapshot.Edicts);
        EdictVersion++;
        Goal = snapshot.Goal;
        Mode = snapshot.Mode;
        Milestone = snapshot.Milestone;
        Outcome = snapshot.Outcome;
        OutcomeTick = snapshot.OutcomeTick;
        RuinSinceTick = snapshot.RuinSinceTick;
        Setbacks = snapshot.Setbacks;
        EasyScouting = snapshot.EasyScouting;
    }

    /// <summary>A copy of everything for a save.</summary>
    public ChiefSnapshot Snapshot() => new(Fame, [.. _talents], [.. _armory], [.. _blueprints], [.. _forge], [.. _captives], [.. _wounds], BigDealDay, BigDeals,
        TrophiesGiven, [.. _edicts], Goal, Mode, Milestone, Outcome, OutcomeTick, RuinSinceTick, Setbacks, EasyScouting);

    /// <summary>
    /// Writes the state when it is not <see cref="IsDefault"/> (a marker, then every field in declaration order), nothing
    /// otherwise: a game that never earns fame keeps the state hash it had before format v24. The ruin clock and the setbacks of
    /// wave 5b follow behind their own marker, only while one of them differs from its default (the hash of a game before them
    /// stays as it was).
    /// </summary>
    public void WriteStateIfUsed(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteString("chief");
        writer.WriteInt32(Fame);
        WriteIds(writer, _talents);
        WriteIds(writer, _armory);
        WriteIds(writer, _blueprints);
        writer.WriteInt32(_forge.Count);
        foreach (ForgeOrder order in _forge)
        {
            writer.WriteInt32(order.Gear.Value);
            writer.WriteInt64(order.ReadyTick);
        }

        writer.WriteInt32(_captives.Count);
        foreach (WaitingCaptive captive in _captives)
        {
            writer.WriteInt32(captive.Point);
            writer.WriteInt32(captive.Profession.Value);
            writer.WriteInt64(captive.UntilTick);
        }

        writer.WriteInt32(_wounds.Count);
        foreach (PlaceWound wound in _wounds)
        {
            writer.WriteInt32(wound.Point);
            writer.WriteInt32(wound.LostPoints);
            writer.WriteInt64(wound.UntilTick);
        }

        writer.WriteInt64(BigDealDay);
        writer.WriteInt32(BigDeals);
        writer.WriteInt32(TrophiesGiven);
        writer.WriteInt32(_edicts.Count);
        foreach (EdictRecord edict in _edicts)
        {
            writer.WriteString(edict.Edict);
            writer.WriteInt64(edict.StartTick);
            writer.WriteInt64(edict.UntilTick);
        }

        writer.WriteString(Goal);
        writer.WriteString(Mode);
        writer.WriteInt32(Milestone);
        writer.WriteString(Outcome);
        writer.WriteInt64(OutcomeTick);
        if (RuinSinceTick != -1 || Setbacks != 0)
        {
            writer.WriteString("ruin");
            writer.WriteInt64(RuinSinceTick);
            writer.WriteInt32(Setbacks);
        }

        // Concept rework step 1 (A2-38): only a party with easy scouting writes it, so every other game hashes as before.
        if (EasyScouting)
        {
            writer.WriteString("easy_scouting");
        }
    }

    private static void WriteIds(StateWriter writer, List<DefId> ids)
    {
        writer.WriteInt32(ids.Count);
        foreach (DefId id in ids)
        {
            writer.WriteInt32(id.Value);
        }
    }

    private static void Reset<T>(List<T> list, IEnumerable<T> values)
    {
        list.Clear();
        list.AddRange(values);
    }
}

/// <summary>A copy of <see cref="ChiefState"/> (a save, a restore); the fields mirror its properties.</summary>
/// <param name="Fame">Fame.</param>
/// <param name="Talents">Chosen talents in order.</param>
/// <param name="Armory">Spare gear in order.</param>
/// <param name="Blueprints">Known blueprints, ascending.</param>
/// <param name="ForgeOrders">The forge's orders.</param>
/// <param name="WaitingCaptives">Captives waiting for a house.</param>
/// <param name="Wounds">Wounds of the places of power, ascending by point.</param>
/// <param name="BigDealDay">Day of the big deals.</param>
/// <param name="BigDeals">Big deals that day.</param>
/// <param name="TrophiesGiven">Trophies given.</param>
/// <param name="Edicts">Decrees in force.</param>
/// <param name="Goal">The party's goal.</param>
/// <param name="Mode">The party's mode.</param>
/// <param name="Milestone">Milestones reached.</param>
/// <param name="Outcome">The party's outcome.</param>
/// <param name="OutcomeTick">Tick of the outcome.</param>
/// <param name="RuinSinceTick">Tick since which the settlement has had no resident; -1 while it has one (wave 5b).</param>
/// <param name="Setbacks">Times the settlement was set back (wave 5b).</param>
/// <param name="EasyScouting">The party's «лёгкая разведка» (concept rework step 1, A2-38).</param>
public sealed record ChiefSnapshot(
    int Fame,
    IReadOnlyList<DefId> Talents,
    IReadOnlyList<DefId> Armory,
    IReadOnlyList<DefId> Blueprints,
    IReadOnlyList<ForgeOrder> ForgeOrders,
    IReadOnlyList<WaitingCaptive> WaitingCaptives,
    IReadOnlyList<PlaceWound> Wounds,
    long BigDealDay,
    int BigDeals,
    int TrophiesGiven,
    IReadOnlyList<EdictRecord> Edicts,
    string Goal,
    string Mode,
    int Milestone,
    string Outcome,
    long OutcomeTick,
    long RuinSinceTick = -1,
    int Setbacks = 0,
    bool EasyScouting = false);
