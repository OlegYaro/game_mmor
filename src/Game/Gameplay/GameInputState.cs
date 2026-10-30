namespace Game.Gameplay;

/// <summary>What the mouse and keyboard control in the world (<c>docs/research/command-ux.md</c>, FR-UI-11).</summary>
/// <remarks>
/// 30.10.2026 (variant B of <c>command-ux.md</c>): there is no command mode any more. Fighters are selected and ordered in the
/// hero mode (<see cref="CommandMode"/>), the value 1 is left out on purpose.
/// </remarks>
public enum InputMode
{
    /// <summary>The hero: WASD and clicks steer it, the camera follows it; a click on a fighter selects it, the right button orders the selection.</summary>
    Hero = 0,

    /// <summary>
    /// The world map (M5 slice C5, key M): the big map is open over the world; a click on explored land picks a travel target,
    /// the companions are picked in its panel and "В путь" sends the travel. The world does not react to the mouse or the keys.
    /// </summary>
    WorldMap = 2,
}

/// <summary>
/// Shared flags between the input handlers of the world (hero control, build mode, inspector) so that only one of
/// them reacts to a mouse click or key at a time. Lives on <see cref="GameRoot"/>.
/// </summary>
public sealed class GameInputState
{
    /// <summary>Who the player steers now (the hero, or the world map is open).</summary>
    public InputMode Mode { get; set; }

    /// <summary>
    /// True while the hero is out of the player's hands (30.10.2026): it sits in the shelter or walks there (the alarm), or the
    /// player chose to command its own raid from afar (<see cref="Ui.PlayerRaidPanel.HeroCommandsChanged"/>). Clicks and WASD
    /// do not steer the hero then; WASD pans the free camera. Set by <see cref="CommandMode"/>.
    /// </summary>
    public bool HeroHandsOff { get; set; }

    /// <summary>True while the build mode owns the mouse (preview, placement, move); hero clicks are ignored.</summary>
    public bool BuildModeActive { get; set; }

    /// <summary>True while a modal panel is open and the world must not react to the keyboard or mouse.</summary>
    public bool WorldInputBlocked { get; set; }

    /// <summary>True while the world map is open (<see cref="InputMode.WorldMap"/>).</summary>
    public bool WorldMapActive => Mode == InputMode.WorldMap;
}
