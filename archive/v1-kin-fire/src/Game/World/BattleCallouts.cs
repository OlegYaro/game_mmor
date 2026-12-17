using Core.Combat;
using Core.Content;

namespace Game.World;

/// <summary>A big word over the place of a battle's turn (VIS-05): its locale key, the tile it stands over and whether it is bad news for the player.</summary>
/// <param name="Key">The locale key of the words («ВОРОТА ПАЛИ!»).</param>
/// <param name="X">Tile column of the place.</param>
/// <param name="Y">Tile row of the place.</param>
/// <param name="Bad">True when the player lost something (their gate, wall or engine), false when the enemy did.</param>
public readonly record struct BattleCallout(string Key, int X, int Y, bool Bad);

/// <summary>
/// VIS-05: the turns of a siege that get a big word over their place, read from Core's combat events, not through the cinema — a gate broken
/// («ВОРОТА ПАЛИ!» for the player's own, «ВОРОТА ВЫБИТЫ!» for the enemy's), a wall or a tower broken through («ПРОЛОМ!») and a siege engine
/// destroyed («ТАРАН РАЗБИТ!», «КАТАПУЛЬТА РАЗБИТА!» …, by the engine's kind). Godot-free for the tests.
/// </summary>
public static class BattleCallouts
{
    /// <summary>Seconds a word stays on the screen.</summary>
    public const double LifeSeconds = 2.4;

    /// <summary>Most words on the screen at once (the pool's bound).</summary>
    public const int MaxShown = 4;

    /// <summary>The word for <paramref name="e"/>, or null when it gets none (another kind, or no place on the map).</summary>
    public static BattleCallout? Of(CombatEvent e, ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(content);
        if (e.X < 0 || e.Y < 0)
        {
            return null;
        }

        bool enemy = e.Reason == "enemy";
        switch (e.Kind)
        {
            case CombatEventKind.GateBroken:
                return new BattleCallout(enemy ? "ui.fx.callout.enemy_gate" : "ui.fx.callout.gate", e.X, e.Y, !enemy);
            case CombatEventKind.WallBreached:
                return new BattleCallout("ui.fx.callout.breach", e.X, e.Y, !enemy);
            case CombatEventKind.EngineDestroyed:
                return content.TryGet(e.Name, out UnitDef unit) && unit.Engine is { } engine
                    ? new BattleCallout("ui.fx.callout.engine." + engine, e.X, e.Y, e.Reason == "player")
                    : null;
            default:
                return null;
        }
    }
}
