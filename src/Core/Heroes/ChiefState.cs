using Core.Content;
using Core.Determinism;

namespace Core.Heroes;

/// <summary>The fighters a place of power's guard lost to the player and has not made up yet (wave 5a, AP5).</summary>
/// <param name="Point">Index of the place of power.</param>
/// <param name="LostPoints">Guard points lost.</param>
/// <param name="UntilTick">Tick the guard is whole again.</param>
public readonly record struct PlaceWound(int Point, int LostPoints, long UntilTick);

/// <summary>
/// The state of the hero as chief (wave 5a, frame K-3 «вождь», format v24, ADR 0026): fame (= the hero's experience; the level
/// follows from it), the talents chosen in order, the spare gear of the armory, the wounds of the places of power, the day's big
/// deals; and wave 5b: the decrees (<see cref="EdictRules"/>: step 2 wave 2.4b, CUT-08, the toggles that are on and the end of the
/// era's feast), the party's goal, mode, milestones and outcome, the ruin clock and the setbacks (<see cref="PartyRules"/>). The worn
/// gear is the hero's <see cref="Inventory.Equipment"/>. Step 2, wave 2.2 (CUT-09): the gear's blueprints and the forge's orders went
/// with the forging; wave 2.4a (CUT-25): the captives waiting for a house went with the places' captives.
/// </summary>
public sealed class ChiefState
{
    /// <summary>The default party mode (Q2: a soft catastrophe).</summary>
    public const string DefaultMode = PartyModeDef.DefaultId;

    private readonly List<DefId> _talents = [];
    private readonly List<DefId> _armory = [];
    private readonly List<PlaceWound> _wounds = [];
    private readonly List<string> _edicts = [];
    private readonly List<int> _campBanners = [];
    private readonly List<DefId> _freeEngines = [];
    private readonly List<string> _techs = [];

    /// <summary>Marker of the war's trophies in the state hash (step 4, wave 4.18, A3-30), written only when there is one.</summary>
    public const int TrophyHashMarker = -507;

    /// <summary>Step 4, wave 4.18 (A3-30): the camps whose banners hang in the hall (their settlement numbers, in the order taken).</summary>
    public IReadOnlyList<int> CampBanners => _campBanners;

    /// <summary>Step 4, wave 4.18 (A3-30): the banners of the strongholds' chiefs who fell or yielded (4.14).</summary>
    public int ChiefBanners { get; internal set; }

    /// <summary>Step 4, wave 4.18 (A3-30): the engines of the arsenal, one free build each, in the order taken.</summary>
    public IReadOnlyList<DefId> FreeEngines => _freeEngines;

    /// <summary>Step 4, wave 4.18 (A3-30): the technologies the captive masters taught, in the order learnt.</summary>
    public IReadOnlyList<string> Techs => _techs;

    /// <summary>True when the war left any trophy (<see cref="CampBanners"/>, <see cref="ChiefBanners"/>, <see cref="FreeEngines"/>, <see cref="Techs"/>).</summary>
    public bool HasTrophies => _campBanners.Count > 0 || ChiefBanners != 0 || _freeEngines.Count > 0 || _techs.Count > 0;

    internal List<int> CampBannerList => _campBanners;

    internal List<DefId> FreeEngineList => _freeEngines;

    internal List<string> TechList => _techs;

    /// <summary>Fame earned (never falls).</summary>
    public int Fame { get; internal set; }

    /// <summary>The talents chosen, in the order they were chosen.</summary>
    public IReadOnlyList<DefId> Talents => _talents;

    /// <summary>Spare gear (not worn), in the order it came.</summary>
    public IReadOnlyList<DefId> Armory => _armory;

    /// <summary>Wounds of the places of power, ascending by point.</summary>
    public IReadOnlyList<PlaceWound> Wounds => _wounds;

    /// <summary>Game day of <see cref="BigDeals"/>; -1 before the first big deal.</summary>
    public long BigDealDay { get; internal set; } = -1;

    /// <summary>Big deals that brought fame on <see cref="BigDealDay"/>.</summary>
    public int BigDeals { get; internal set; }

    /// <summary>Repelled raids that left a trophy (the next trophy is <see cref="ChiefBalanceDef.Trophies"/> at this index).</summary>
    public int TrophiesGiven { get; internal set; }

    /// <summary>The decrees that are on, in data order (wave 5b; step 2 wave 2.4b, CUT-08: permanent toggles).</summary>
    public IReadOnlyList<string> Edicts => _edicts;

    /// <summary>The first tick the feast of an era is no longer in force; -1 while none is (wave 4b, Г9).</summary>
    public long FeastUntilTick { get; internal set; } = -1;

    /// <summary>The party's mode (wave 5b).</summary>
    public string Mode { get; internal set; } = DefaultMode;

    /// <summary>
    /// Milestones of the chronicle's arc reached, counted over its acts in order (wave 5b; step 2 wave 2.5: one arc for every party,
    /// <see cref="PartyRules.Arc"/>).
    /// </summary>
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
    public bool IsDefault => Fame == 0 && _talents.Count == 0 && _armory.Count == 0
        && _wounds.Count == 0 && BigDealDay == -1 && BigDeals == 0 && TrophiesGiven == 0 && _edicts.Count == 0 && FeastUntilTick == -1
        && Mode == DefaultMode && Milestone == 0 && Outcome == PartyRules.None && OutcomeTick == -1 && RuinSinceTick == -1 && Setbacks == 0 && !EasyScouting
        && !HasTrophies;

    internal List<DefId> TalentList => _talents;

    // The effects of the chosen talents (ChiefRules), valid while EffectCacheCount equals the number of talents.
    internal int[]? EffectCache { get; set; }

    internal int EffectCacheCount { get; set; } = -1;

    internal List<DefId> ArmoryList => _armory;

    internal List<PlaceWound> WoundList => _wounds;

    internal List<string> EdictList => _edicts;

    // Bumped whenever the decrees or the feast change (EdictRules), so the effects' cache (ChiefRules) is rebuilt.
    internal int EdictVersion { get; set; }

    // The decrees' version and the tick the cached effects stay valid until (the end of the feast in force).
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
        Reset(_wounds, snapshot.Wounds);
        BigDealDay = snapshot.BigDealDay;
        BigDeals = snapshot.BigDeals;
        TrophiesGiven = snapshot.TrophiesGiven;
        Reset(_edicts, snapshot.Edicts);
        FeastUntilTick = snapshot.FeastUntilTick;
        EdictVersion++;
        Mode = snapshot.Mode;
        Milestone = snapshot.Milestone;
        Outcome = snapshot.Outcome;
        OutcomeTick = snapshot.OutcomeTick;
        RuinSinceTick = snapshot.RuinSinceTick;
        Setbacks = snapshot.Setbacks;
        EasyScouting = snapshot.EasyScouting;
        WarTrophies trophies = snapshot.Trophies ?? WarTrophies.None;
        Reset(_campBanners, trophies.CampBanners);
        ChiefBanners = trophies.ChiefBanners;
        Reset(_freeEngines, trophies.FreeEngines);
        Reset(_techs, trophies.Techs);
    }

    /// <summary>A copy of everything for a save.</summary>
    public ChiefSnapshot Snapshot() => new(Fame, [.. _talents], [.. _armory], [.. _wounds], BigDealDay, BigDeals,
        TrophiesGiven, [.. _edicts], Mode, Milestone, Outcome, OutcomeTick, RuinSinceTick, Setbacks, EasyScouting, FeastUntilTick,
        HasTrophies ? new WarTrophies([.. _campBanners], ChiefBanners, [.. _freeEngines], [.. _techs]) : null);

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
        foreach (string edict in _edicts)
        {
            writer.WriteString(edict);
        }

        writer.WriteInt64(FeastUntilTick);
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

        // Step 4, wave 4.18 (A3-30): the war's trophies, only once there is one.
        if (HasTrophies)
        {
            writer.WriteInt32(TrophyHashMarker);
            writer.WriteInt32(_campBanners.Count);
            foreach (int camp in _campBanners)
            {
                writer.WriteInt32(camp);
            }

            writer.WriteInt32(ChiefBanners);
            WriteIds(writer, _freeEngines);
            writer.WriteInt32(_techs.Count);
            foreach (string tech in _techs)
            {
                writer.WriteString(tech);
            }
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
/// <param name="Wounds">Wounds of the places of power, ascending by point.</param>
/// <param name="BigDealDay">Day of the big deals.</param>
/// <param name="BigDeals">Big deals that day.</param>
/// <param name="TrophiesGiven">Trophies given.</param>
/// <param name="Edicts">Decrees that are on, in data order.</param>
/// <param name="Mode">The party's mode.</param>
/// <param name="Milestone">Milestones of the arc reached.</param>
/// <param name="Outcome">The party's outcome.</param>
/// <param name="OutcomeTick">Tick of the outcome.</param>
/// <param name="RuinSinceTick">Tick since which the settlement has had no resident; -1 while it has one (wave 5b).</param>
/// <param name="Setbacks">Times the settlement was set back (wave 5b).</param>
/// <param name="EasyScouting">The party's «лёгкая разведка» (concept rework step 1, A2-38).</param>
/// <param name="FeastUntilTick">The end of the era's feast in force; -1 without one (step 2 wave 2.4b).</param>
/// <param name="Trophies">The war's trophies (step 4, wave 4.18), or null without any.</param>
public sealed record ChiefSnapshot(
    int Fame,
    IReadOnlyList<DefId> Talents,
    IReadOnlyList<DefId> Armory,
    IReadOnlyList<PlaceWound> Wounds,
    long BigDealDay,
    int BigDeals,
    int TrophiesGiven,
    IReadOnlyList<string> Edicts,
    string Mode,
    int Milestone,
    string Outcome,
    long OutcomeTick,
    long RuinSinceTick = -1,
    int Setbacks = 0,
    bool EasyScouting = false,
    long FeastUntilTick = -1,
    WarTrophies? Trophies = null);

/// <summary>The war's trophies of <see cref="ChiefState"/> (step 4, wave 4.18, A3-30; a save, a restore); the fields mirror its properties.</summary>
/// <param name="CampBanners">The camps whose banners were taken, in the order taken.</param>
/// <param name="ChiefBanners">The banners of the strongholds' chiefs.</param>
/// <param name="FreeEngines">The engines of the arsenal, in the order taken.</param>
/// <param name="Techs">The technologies taught, in the order learnt.</param>
public sealed record WarTrophies(IReadOnlyList<int> CampBanners, int ChiefBanners, IReadOnlyList<DefId> FreeEngines, IReadOnlyList<string> Techs)
{
    /// <summary>No trophy.</summary>
    public static WarTrophies None { get; } = new([], 0, [], []);
}
