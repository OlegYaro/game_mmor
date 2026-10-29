namespace Game.Gameplay;

/// <summary>What the mouse and keyboard control in the world (<c>docs/research/command-mode.md</c>, FR-UI-11).</summary>
public enum InputMode
{
    /// <summary>The hero: WASD and clicks steer it, the camera follows it.</summary>
    Hero = 0,

    /// <summary>Command mode: a free camera, a box selects fighters, the right button orders them.</summary>
    Command = 1,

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
    /// <summary>Who the player steers now. Set through <see cref="CommandMode.SetMode"/>, which also moves the camera.</summary>
    public InputMode Mode { get; set; }

    /// <summary>True in command mode: the hero input, resident picking and build mode stay quiet.</summary>
    public bool CommandModeActive => Mode == InputMode.Command;

    /// <summary>True while the build mode owns the mouse (preview, placement, move); hero clicks are ignored.</summary>
    public bool BuildModeActive { get; set; }

    /// <summary>True while a modal panel is open and the world must not react to the keyboard or mouse.</summary>
    public bool WorldInputBlocked { get; set; }

    /// <summary>True while the world map is open (<see cref="InputMode.WorldMap"/>).</summary>
    public bool WorldMapActive => Mode == InputMode.WorldMap;
}
