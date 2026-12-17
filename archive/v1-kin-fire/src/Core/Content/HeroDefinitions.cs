using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Hero balance (FR-HERO-01), <c>data/balance/hero.json</c>: start stats, movement, stamina, gathering, backpack and
/// equipment. Exactly one definition. All numbers are integers (ADR 0005) and provisional until the M2 balance pass.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Attack">Starting Attack.</param>
/// <param name="Defense">Starting Defense.</param>
/// <param name="Health">Starting and maximum health.</param>
/// <param name="Stamina">Starting and maximum stamina.</param>
/// <param name="StepTicks">Ticks the hero needs to cross one tile at walking speed.</param>
/// <param name="SprintPermille">Sprint speed as a share of walking speed, in thousandths (1500 is x1.5).</param>
/// <param name="SprintStaminaDrain">Stamina spent per tick while sprinting.</param>
/// <param name="StaminaRegen">Stamina regained per tick while not sprinting.</param>
/// <param name="InteractionRange">Distance in tiles within which the hero can interact with a resource or building.</param>
/// <param name="Gathering">One entry per gatherable source.</param>
/// <param name="BackpackStacks">Number of backpack stacks.</param>
/// <param name="EquipmentSlots">Names of the equipment slots, in display order.</param>
/// <param name="StartItems">Items in the backpack at the start of a game.</param>
public sealed record HeroBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Description("True while the numbers are placeholders; balance is tuned in the M2 plan (docs/MVP.md).")]
    bool Provisional,
    [property: Range(0, 1000)] int Attack,
    [property: Range(0, 1000)] int Defense,
    [property: Range(1, 100000)] int Health,
    [property: Range(1, 100000)] int Stamina,
    [property: Description("Ticks per tile at walking speed. 3 ticks at 10 Hz is about 3.3 tiles per second, a comfortable pace on the small 32x16 tile grid.")]
    [property: Range(1, 100)] int StepTicks,
    [property: Range(1000, 10000)] int SprintPermille,
    [property: Range(0, 1000)] int SprintStaminaDrain,
    [property: Range(0, 1000)] int StaminaRegen,
    [property: Range(1, 64)] int InteractionRange,
    IReadOnlyList<GatherDef> Gathering,
    [property: Range(1, 1000)] int BackpackStacks,
    [property: Description("Slot names; each of head, body, hands, legs, weapon, shield, ring1, ring2 and amulet at most once.")]
    IReadOnlyList<string> EquipmentSlots,
    IReadOnlyList<ItemAmountDef> StartItems,
    [property: Range(100, 1000)]
    [property: Description("Wave 3 (К19): the hero's gathering pace in thousandths of the gathering table's (each action takes ticksPerAction × 1000 / this); the residents' pace stays a share of the table (provisional).")]
    int GatherPermille = 1000,
    [property: Range(0, 365)]
    [property: Description("Wave 5a (К19): game days of the founding, in which the hero gathers at the table's own pace (the camp is built by hand); gatherPermille from then on.")]
    int FoundingDays = 0) : IContentDef
{
    /// <summary>Ticks one gathering action of the hero takes at <see cref="GatherPermille"/> (wave 3, К19).</summary>
    /// <summary>
    /// Ticks of one gathering action on game day <paramref name="day"/>: the table's own in the founding days (<see cref="FoundingDays"/>,
    /// К19: the first minutes are the hero's own work), <see cref="ActionTicksOf(GatherDef)"/> after them.
    /// </summary>
    public int ActionTicksOf(GatherDef def, long day)
    {
        ArgumentNullException.ThrowIfNull(def);
        return day < FoundingDays ? Math.Max(1, def.TicksPerAction) : ActionTicksOf(def);
    }

    public int ActionTicksOf(GatherDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        return (int)Math.Max(1, (long)def.TicksPerAction * 1000 / Math.Max(1, GatherPermille));
    }

    /// <summary>The allowed equipment slot names.</summary>
    public static IReadOnlyList<string> AllSlots { get; } = ["head", "body", "hands", "legs", "weapon", "shield", "ring1", "ring2", "amulet"];

    /// <summary>Consistency problems as (json path, message); empty when fine.</summary>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        for (int i = 0; i < EquipmentSlots.Count; i++)
        {
            if (!AllSlots.Contains(EquipmentSlots[i]))
            {
                yield return ($"equipmentSlots[{i}]", $"Unknown equipment slot '{EquipmentSlots[i]}'.");
            }
            else if (EquipmentSlots.Take(i).Contains(EquipmentSlots[i]))
            {
                yield return ($"equipmentSlots[{i}]", $"Duplicate equipment slot '{EquipmentSlots[i]}'.");
            }
        }

        for (int i = 0; i < Gathering.Count; i++)
        {
            if (Gathering.Take(i).Any(g => g.Source == Gathering[i].Source))
            {
                yield return ($"gathering[{i}].source", $"Duplicate gathering source '{Gathering[i].Source}'.");
            }
        }
    }
}

/// <summary>How the hero gathers from one kind of resource node.</summary>
/// <param name="Source">Kind of node: <c>tree</c>, <c>rock</c> or <c>berry_bush</c>.</param>
/// <param name="Item">Item definition id gathered.</param>
/// <param name="TicksPerAction">Ticks one gathering action takes.</param>
/// <param name="YieldPerAction">Items gained per action.</param>
public sealed record GatherDef(
    [property: RegularExpression("^(tree|rock|berry_bush)$")] string Source,
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] int TicksPerAction,
    [property: Range(1, 100000)] int YieldPerAction) : IContentSection;

/// <summary>
/// Construction rules shared by all buildings (FR-BUILD-01), <c>data/balance/construction.json</c>: how much of the
/// paid cost comes back. Shares are thousandths of the sum of all paid levels, rounded down per resource.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="DemolishRefundPermille">Share returned when a finished building is demolished.</param>
/// <param name="CancelRefundPermille">Share returned when a placement that has not started is cancelled.</param>
/// <param name="WallLineMaxSegments">
/// Most wall segments one "upgrade the wall line" order takes (<see cref="Sim.UpgradeWallLineCommand"/>), the chosen one
/// included; the nearest ones along the line come first.
/// </param>
/// <param name="EnclosureRadius">
/// Wave 1b (SIM-017): a wall or tower may not be placed where walks from the center could no longer get further than this many
/// tiles (Chebyshev) from its footprint, past the territory or near the map's edge, whichever comes first
/// (<see cref="Buildings.Enclosure"/>). A cap of the search: a ring wider than this leaves the settlement land enough.
/// </param>
/// <param name="BlueprintLimit">Step 3a (A1-03): most blueprints waiting for their materials at once (<see cref="Buildings.Blueprints"/>).</param>
/// <param name="ClearingYieldMax">Step 3a (A1-16): most a node under a site or a clearing order gives (<see cref="Buildings.Clearing"/>).</param>
/// <param name="ClearOrderLimit">Step 3a (A1-16): most tiles the clearing orders mark at once (<see cref="Buildings.Clearing"/>).</param>
/// <param name="RingMaxSide">Step 3a, wave 3а.5 (A1-27): the longest side of a wall ring one order sets out (<see cref="Buildings.Rings"/>).</param>
/// <param name="RingTowerEvery">
/// Step 3a, wave 3а.5 (A1-27): besides the corners, a ring puts a tower on a side about every this many tiles (<see cref="Buildings.Rings"/>);
/// 0: towers at the corners only.
/// </param>
/// <param name="PosadHousingDiscountPermille">
/// Step 3a (A1-26 «Посад»): thousandths taken off the level-1 cost of a house (a building with resident places) placed outside the walls
/// that close the center in (<see cref="Buildings.Construction.PosadDiscountAt"/>); 0: no discount.
/// </param>
public sealed record ConstructionBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 1000)] int DemolishRefundPermille,
    [property: Range(0, 1000)] int CancelRefundPermille,
    [property: Range(1, 4096)] int WallLineMaxSegments,
    [property: Range(4, 1024)] int EnclosureRadius,
    [property: Range(1, 64)] [property: Description("Most blueprints that wait for their materials at once (step 3a, A1-03); a placement beyond them is refused (provisional).")] int BlueprintLimit = 8,
    [property: Range(1, 10000)] [property: Description("Most a tree, rock or bush under a site or a clearing order gives (step 3a, A1-16); the rest of its stock is gone, so a rock does not hold a site for days (provisional).")] int ClearingYieldMax = 40,
    [property: Range(1, 100000)] [property: Description("Most tiles marked by the clearing orders at once (step 3a, A1-16) (provisional).")] int ClearOrderLimit = 256,
    [property: Range(Buildings.Rings.MinSide, 256)] [property: Description("The longest side of a wall ring one order sets out, in tiles (step 3a, A1-27) (provisional).")] int RingMaxSide = 64,
    [property: Range(0, 256)] [property: Description("Besides the corners a wall ring puts a tower on a side about every this many tiles; 0: corners only (step 3a, A1-27) (provisional).")] int RingTowerEvery = 0,
    [property: Range(0, 900)] [property: Description("Thousandths taken off the level-1 cost of a house placed outside the walls that close the center in (the posad, step 3a A1-26); 0: no discount (provisional).")] int PosadHousingDiscountPermille = 0) : IContentDef;

/// <summary>File envelope for <c>data/balance/hero.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record HeroBalanceFile(
    IReadOnlyList<HeroBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/construction.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record ConstructionBalanceFile(
    IReadOnlyList<ConstructionBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
