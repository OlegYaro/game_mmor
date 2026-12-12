using Core.Determinism;

namespace Core.Raids;

/// <summary>
/// A stage of the player's campaign (concept rework step 4, wave 4.15, A3-04, <see cref="CampaignPlanRules"/>): Разведка → Подготовка → Осада → Штурм → Зал
/// вождя. Append only; saved by name (<see cref="CampaignPlanRules.StageNames"/>).
/// </summary>
public enum CampaignStage : byte
{
    /// <summary>No stage (no plan).</summary>
    None = 0,

    /// <summary>«Разведка»: the camp's mock-up to the detail the data ask for, before the army sets out.</summary>
    Scouting = 1,

    /// <summary>«Подготовка»: the army sets out with what the mock-up asks for (a train, an engine at a gate).</summary>
    Preparation = 2,

    /// <summary>«Осада»: days of the siege with an order (or the garrison's surrender).</summary>
    Siege = 3,

    /// <summary>«Штурм»: the walls passed — a gate or wall broken, or the garrison fallen.</summary>
    Storm = 4,

    /// <summary>«Зал вождя»: a stronghold's chief fell, fled or yielded (a stronghold only).</summary>
    Hall = 5,

    /// <summary>Every stage is settled.</summary>
    Done = 6,
}

/// <summary>
/// The stages of the player's campaign (concept rework step 4, wave 4.15, A3-04; <see cref="CampaignPlanRules"/>): a record on the strategic layer
/// (<see cref="Factions.PartyRecord.Plan"/>), made when the campaign is called and kept while it is out. Immutable: a change replaces the record in the
/// party. Hashed after <see cref="HashMarker"/> and saved only while a party has one (a game without stages hashes and saves as before).
/// </summary>
/// <param name="Stage">The stage the campaign is at now (<see cref="CampaignStage.Done"/> once every stage is settled).</param>
/// <param name="Met">Stages whose goal was met (bit <c>1 &lt;&lt; stage</c>): their fame was given.</param>
/// <param name="Missed">Stages the campaign passed without their goal (bit <c>1 &lt;&lt; stage</c>).</param>
/// <param name="Glory">The fame the stages gave this campaign.</param>
public sealed record CampaignPlan(CampaignStage Stage, int Met = 0, int Missed = 0, int Glory = 0) : IStateHashable
{
    /// <summary>Opens the parties' plans in the <c>factions</c> hash (never a list count), only while a party has one.</summary>
    public const int HashMarker = -503;

    /// <summary>The bit of <paramref name="stage"/> in <see cref="Met"/> and <see cref="Missed"/>.</summary>
    public static int Bit(CampaignStage stage) => 1 << (int)stage;

    /// <summary>True when the goal of <paramref name="stage"/> was met.</summary>
    public bool IsMet(CampaignStage stage) => (Met & Bit(stage)) != 0;

    /// <summary>True when <paramref name="stage"/> was passed without its goal.</summary>
    public bool IsMissed(CampaignStage stage) => (Missed & Bit(stage)) != 0;

    /// <summary>True once <paramref name="stage"/> is settled (met or missed).</summary>
    public bool IsSettled(CampaignStage stage) => ((Met | Missed) & Bit(stage)) != 0;

    /// <inheritdoc />
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte((byte)Stage);
        writer.WriteInt32(Met);
        writer.WriteInt32(Missed);
        writer.WriteInt32(Glory);
    }
}

/// <summary>
/// The mock-up of a camp (concept rework step 4, wave 4.15, A3-04, <see cref="CampaignPlanRules.MockupOf"/>): what the player's looks at it tell, by
/// detail. Read only, computed on demand from the intel (<see cref="IntelRecord"/>) and the camp's layout.
/// </summary>
/// <param name="Settlement">The camp.</param>
/// <param name="Looks">Looks at it (a garrison seen without a counted look reads as one).</param>
/// <param name="Detail">The detail the looks reach (0: nothing known; <see cref="Content.CampaignStagesDef.DetailLooks"/>).</param>
/// <param name="MostDetail">The most detail the data have.</param>
/// <param name="GarrisonLow">From detail 1: the garrison now, low end (aged as the intel ages); -1 before.</param>
/// <param name="GarrisonHigh">From detail 1: its high end; -1 before.</param>
/// <param name="GateLevel">From detail 1: the gate's level (0 without one); -1 before.</param>
/// <param name="WallLevel">From detail 1: the walls' level (0 without walls); -1 before.</param>
/// <param name="Towers">From detail 2: towers; -1 before.</param>
/// <param name="Cauldron">From detail 2: a cauldron over the gate.</param>
/// <param name="Shooters">From detail 2: shooters seen; -1 before.</param>
/// <param name="Weak">From detail 3: the side of the wall with the fewest towers and no gate; -1 before (or without walls).</param>
/// <param name="Engines">From detail 3: engines seen.</param>
public sealed record CampMockup(int Settlement, int Looks, int Detail, int MostDetail, int GarrisonLow, int GarrisonHigh, int GateLevel, int WallLevel, int Towers,
    bool Cauldron, int Shooters, int Weak, int Engines)
{
    /// <summary>True when the camp has a gate or walls the mock-up knows of.</summary>
    public bool Walled => GateLevel > 0 || WallLevel > 0;
}

/// <summary>
/// «Что взять» (concept rework step 4, wave 4.15, A3-04, <see cref="CampaignPlanRules.Advise"/>): what a campaign on a camp should take, read off its mock-up
/// and the fighters that would go. A pure function: never rolls, never changes the state.
/// </summary>
/// <param name="Mockup">The camp's mock-up it is read off.</param>
/// <param name="Items">What to take or do, most needed first (<see cref="CampaignPlanRules"/>'s item keys).</param>
/// <param name="Ladders">Ladders to raise on the walls (0 without walls known).</param>
/// <param name="Stock">Units of the train's siege stock the ladders cost.</param>
/// <param name="Wagon">The smallest train with food for the days asked and stock for the ladders; <see cref="WagonSize.None"/> without trains in the data.</param>
/// <param name="HasEngine">True when an engine goes with the fighters.</param>
/// <param name="Band">The strength in words of the fighters against the camp.</param>
public sealed record CampaignAdvice(CampMockup Mockup, IReadOnlyList<string> Items, int Ladders, int Stock, WagonSize Wagon, bool HasEngine, StrengthBand Band);
