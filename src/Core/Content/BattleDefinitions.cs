using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// The battle theatre (iteration 2, Б21, owner's decision 05.11.2026 OD-E01, 03_combat_design §17, ADR 0038),
/// <c>data/balance/battle.json</c>: the Core side of the battle mode — how many theatres live at once, when the defence's deployment
/// opens, what counts as wounded in the result, and what the result does at once. The camera, the intro and the pauses of the mode
/// are the Game's (<c>data/ui/battle.json</c>). Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="MaxTheatres">Most theatres at once (the player's own campaign and one raid on the city, ADR 0029).</param>
/// <param name="DeployLeadTicks">The defence's deployment opens this many ticks before the raid arrives (or at once by <c>battle_prepare</c>).</param>
/// <param name="WoundedHpPermille">A survivor below this share of its health (thousandths) is listed as wounded in the result.</param>
/// <param name="ReleaseOnResult">True: the alarm ends at the result when no other raid is on its way (otherwise <c>combat.json alarmQuietTicks</c>).</param>
/// <param name="DeployZoneTiles">At the approaches of an assault the player's squads deploy within this many tiles of the field camp.</param>
/// <param name="RoutCausesShown">The result keeps this many morale causes per routed squad (the tooltip of the result card).</param>
/// <param name="Delegate">
/// Iteration 2 (Б23): the commander a battle is given to by «Доверить командиру» (<c>battle_delegate</c>); without the section the city's
/// defence under the commander is the alarm's posts alone.
/// </param>
/// <param name="SmallRaidMaxFighters">
/// Step 4, wave 4.3 (CUT-20, Р15): a raid on the city of at most this many fighters and without a siege engine is a small raid
/// (<see cref="Battle.BattleScale.Small"/>): its theatre lives in Core, but the game keeps the city open; 0: no raid is small.
/// </param>
public sealed record BattleBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Description("True while the numbers are placeholders.")] bool Provisional,
    [property: Range(1, 4)] [property: Description("Most battle theatres at once (the player's campaign and one raid on the city).")] int MaxTheatres,
    [property: Range(0, 100000)] [property: Description("The defence's deployment opens this many ticks before the raid arrives (or at once by battle_prepare).")] int DeployLeadTicks,
    [property: Range(1, 1000)] [property: Description("A survivor below this share of its health (thousandths) is listed as wounded in the result.")] int WoundedHpPermille,
    [property: Description("True: the alarm ends at the result when no other raid is on its way; false: after combat.json alarmQuietTicks.")] bool ReleaseOnResult,
    [property: Range(1, 64)] [property: Description("At the approaches of an assault the player's squads deploy within this many tiles of the field camp.")] int DeployZoneTiles,
    [property: Range(0, 8)] [property: Description("The result keeps this many morale causes per routed squad.")] int RoutCausesShown,
    [property: Description("Iteration 2 (Б23): the commander a battle is given to by «Доверить командиру».")] BattleDelegateDef? Delegate = null,
    [property: Range(0, 1000)] [property: Description("Step 4 (CUT-20): a raid of at most this many fighters and without a siege engine keeps the city open (no battle mode); 0: none.")] int SmallRaidMaxFighters = 0) : IContentDef;

/// <summary>
/// The commander of the player's city defence under «Доверить командиру» (iteration 2, Б23, 03_combat_design §17.9, §17.10;
/// <c>battle.json delegate</c>): the alarm keeps its posts, and the commander calls the militia when the defenders are too weak and sends
/// the melee defenders of the posts after the raiders that got into the town. All numbers are provisional.
/// </summary>
/// <param name="MilitiaBelowPermille">
/// The militia is called (once a battle, when its price allows) while the defenders' power is below this share (thousandths) of the
/// attackers'; 0 never calls it.
/// </param>
/// <param name="InterceptTiles">A melee defender on a post goes for a raider inside the town within this many tiles of it; 0 sends nobody.</param>
/// <param name="HuntersPerRaider">At most this many defenders go for one raider.</param>
public sealed record BattleDelegateDef(
    [property: Range(0, 10000)] [property: Description("Call the militia while the defenders' power is below this share (thousandths) of the attackers'; 0 never.")] int MilitiaBelowPermille,
    [property: Range(0, 64)] [property: Description("A melee defender on a post goes for a raider inside the town within this many tiles; 0 sends nobody.")] int InterceptTiles,
    [property: Range(1, 8)] [property: Description("At most this many defenders go for one raider.")] int HuntersPerRaider) : IContentSection;

/// <summary>File envelope for <c>data/balance/battle.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record BattleBalanceFile(
    IReadOnlyList<BattleBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
