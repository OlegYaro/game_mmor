using System.Reflection;
using Core.Sim;
using Core.Tests.Content;
using Game.Gameplay;
using Game.Ui;

namespace Core.Tests.Architecture;

/// <summary>
/// Metric 4 of the table of concept rework step 2, «мало знания» (STEP2-PLAN.md §6 «Как меряем»; wave 2.8; STEP2-GAUGE.md numbers the
/// clicks 4 and lists this one apart): what a player has to learn — the city's core keys, the game commands of Core and the windows of the dock. The bounds are the counts at the end of
/// step 2, so a key, a command or a window more shows at once; the plan's goals stand beside them.
/// <list type="bullet">
/// <item>Keys: the city's core of <c>data/ui/keys.json</c> (the camera's pan and zoom and the service keys left aside, as
/// <see cref="Battle.KeysDataTests"/> counts them). Before step 2: 44; goal 18.</item>
/// <item>Commands: every <see cref="ISimCommand"/> of Core but the developer's (the console's <c>Dev*</c> and the test helpers that no
/// button sends: a marker, a removed entity, the fog lifted, an item given, a resident spawned). Before step 2 (commit 2b49080a, the same
/// count): 73; the plan's goal «about 50» (STEP2-PLAN.md §4: step 1 added two, the captives, the subjugation and the party's mode go in
/// steps 3б, 4 and 5).</item>
/// <item>Windows: the dock's windows besides the build shelf (<see cref="HubRouter.Hubs"/>). Before step 2: 5 hubs; goal 3.</item>
/// </list>
/// </summary>
public sealed class KnowledgeGaugeTests(ITestOutputHelper output)
{
    /// <summary>The city's core keys at most (the plan's goal, reached in wave 2.7).</summary>
    public const int MaxCityKeys = 18;

    /// <summary>
    /// The game commands at most: the count at the end of step 2 (the plan: about 50), 54, and one more of step 3a wave 3a.1: the
    /// clearing order <c>clear_area</c> (A1-16, «Расчистить участок», in the owner's list of step 3a ideas; STEP3A-GAUGE.md), and one more of
    /// wave 3a.2: the road order <c>build_road</c> (A1-18, A1-19: roads, the square and taking roads away in one command; the owner's
    /// decision of 06.12.2026 «дороги да», Р7/AX3), and one more of wave 3a.5: the wall ring <c>place_ring</c> (A1-27 «Обвести кольцо», in the
    /// owner's list of step 3a ideas: walls, towers and gates in one gesture instead of a dozen line drags; it replaces actions, it adds no rule:
    /// the pieces are the same walls, towers, gates and blueprints, and the cancel is the old <c>cancel_building</c>), and two more of wave 3a.6:
    /// the steward's course <c>set_steward_course</c> and the pin <c>pin</c> (UX-09 «Староста», in the owner's list of step 3a ideas: one knob of
    /// four positions takes the routine — who chops, the holds of the goods — off the player's hands, the pin keeps a knob he set by hand; a hold
    /// set by hand pins itself, so the player who never touches the course meets neither: the default «ровно» does nothing). Step 3b wave 3б.6
    /// keeps the count: the captive's two orders became one <c>captive_order</c> (release, ransom, three ways to ask, release and follow) and
    /// the scout's orders came as one <c>scout_order</c> («Вернуть»). Step 4 wave 4.1 makes room for the big army without raising the bound: the
    /// five orders of command mode became one <c>unit_order</c> and <c>clear_squad</c> a <c>set_squad</c> of nobody, 54 in all
    /// (<see cref="MergedInStepFour"/>; the step's plan ends at 55).
    /// </summary>
    public const int MaxGameCommands = 59;

    /// <summary>
    /// The game commands now, to the one (step 4 wave 4.1: 54; wave 4.13: 53, <c>set_raid_mode</c> merged into <c>campaign_set</c>). A wave of
    /// step 4 that merges or adds a command moves it as the step's command plan says (STEP4-PLAN 3.5); <see cref="MaxGameCommands"/> stays the bound.
    /// </summary>
    public const int GameCommandsNow = 53;

    /// <summary>
    /// The kinds step 4 merged away — wave 4.1 into <c>unit_order</c> and <c>set_squad</c>, wave 4.13 <c>set_raid_mode</c> into <c>campaign_set</c>
    /// (the hero's raid): none of them may come back.
    /// </summary>
    public static readonly IReadOnlyList<string> MergedInStepFour =
        ["command_move", "command_attack", "command_hold", "command_release", "command_follow", "clear_squad", "set_raid_mode"];

    /// <summary>The windows of the dock (the plan's goal, reached in wave 2.6b).</summary>
    public const int Windows = 3;

    /// <summary>The commands only the developer sends: the test and console helpers no button of the game sends.</summary>
    public static readonly IReadOnlySet<string> HelperKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        SpawnMarkerCommand.KindName, DestroyEntityCommand.KindName, RevealAllCommand.KindName, GiveItemCommand.KindName, SpawnResidentCommand.KindName,
    };

    /// <summary>The kinds of the game commands of Core, sorted.</summary>
    public static IReadOnlyList<string> GameCommandKinds() =>
        [.. typeof(Simulation).Assembly.GetTypes()
            .Where(t => typeof(ISimCommand).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false } && !t.Name.StartsWith("Dev", StringComparison.Ordinal))
            .Select(t => (string)t.GetField("KindName", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!)
            .Where(k => !HelperKinds.Contains(k))
            .Order(StringComparer.Ordinal)];

    [Fact]
    [Trait("Req", "FR-UI")]
    [Trait("Req", "NFR-04")]
    public void APlayerLearnsEighteenKeysAboutFiftyCommandsAndThreeWindows()
    {
        KeysFile keys = KeysFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, KeysFile.Folder, KeysFile.FileName)));
        // The moving keys are left aside: the camera's pan and zoom, and W, A, S, D that walk the chief outside the battle (the owner's rule
        // of 12.12.2026, P-348; the same four keys the camera had before).
        string[] camera = ["camera_up", "camera_left", "camera_down", "camera_right", "zoom_in", "zoom_out", "hero_up", "hero_left", "hero_down", "hero_right"];
        string[] service = ["language", "photo_mode", "console"];
        string[] cityKeys = [.. keys.Keys.Where(k => k.Context == KeyContext.City && !camera.Contains(k.Action) && !service.Contains(k.Action)).Select(k => k.Key).Distinct()];
        IReadOnlyList<string> commands = GameCommandKinds();
        Hub[] windows = [.. HubRouter.Hubs.Where(h => h != Hub.Build)];
        output.WriteLine($"city keys {cityKeys.Length}: {string.Join(' ', cityKeys)}");
        output.WriteLine($"game commands {commands.Count}: {string.Join(' ', commands)}");
        output.WriteLine($"windows {windows.Length}: {string.Join(' ', windows)}");

        Assert.True(cityKeys.Length <= MaxCityKeys, $"{cityKeys.Length} core keys in the city, at most {MaxCityKeys}");
        Assert.True(commands.Count <= MaxGameCommands, $"{commands.Count} game commands, at most {MaxGameCommands} (the end of step 2)");
        Assert.Equal(GameCommandsNow, commands.Count);
        Assert.Contains(UnitOrderCommand.KindName, commands);
        Assert.All(MergedInStepFour, kind => Assert.DoesNotContain(kind, commands));
        Assert.Equal(Windows, windows.Length);

        // The helpers are real commands of Core (a renamed kind would hide a game command in the list above).
        Type[] all = [.. typeof(Simulation).Assembly.GetTypes().Where(t => typeof(ISimCommand).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)];
        Assert.All(HelperKinds, kind => Assert.Contains(all, t => (string?)t.GetField("KindName", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) == kind));
    }
}
