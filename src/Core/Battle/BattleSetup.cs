using Core.Entities;

namespace Core.Battle;

/// <summary>What kind of battle a theatre holds (iteration 2, Б21, 03_combat_design §17.8). Saved with the theatre; append only.</summary>
public enum BattleKind : byte
{
    /// <summary>A raid (a retaliation, the Great Horde) on the player's city.</summary>
    Defense = 0,

    /// <summary>The player's own campaign against a settlement, from its approaches (the field camp) on.</summary>
    Assault = 1,

    /// <summary>Reserved for v1: two armies meeting on the world map (interception, ambush). No theatre of this kind is opened yet.</summary>
    Field = 2,
}

/// <summary>
/// The description of a battle at its start (iteration 2, Б21, contract of step 3a-0, 03_combat_design §17.4, ADR 0038): built once
/// when a theatre opens and saved with it. It holds references and starting numbers, never a copy of the world: the battle runs on
/// the same map and tick as the city. Lists are in entity or squad order (deterministic).
/// </summary>
/// <param name="Id">The theatre's id (unique in the game, from 1).</param>
/// <param name="Kind">Defence or assault.</param>
/// <param name="StartTick">Tick the theatre opened.</param>
/// <param name="CenterTile">Tile index of the centre of the theatre's bounds.</param>
/// <param name="HalfWidth">Half the width of the bounds, in tiles (the camera's bounds and «left the field»).</param>
/// <param name="HalfHeight">Half the height of the bounds, in tiles.</param>
/// <param name="EntryTile">Tile index of the raid's entry, or of the player's field camp.</param>
/// <param name="AttackerFaction">The attacking faction (0 is the player).</param>
/// <param name="DefenderFaction">The defending faction.</param>
/// <param name="Settlement">The settlement fought over, or -1 for the player's city.</param>
/// <param name="Party">The raid party or the player's campaign, or -1 for none.</param>
/// <param name="AttackerSquads">The attackers' squads.</param>
/// <param name="DefenderSquads">The defenders' squads.</param>
/// <param name="Fortifications">Walls, gates and towers inside the bounds, by entity order.</param>
/// <param name="Engines">Siege engines of both sides inside the bounds, by entity order.</param>
/// <param name="MilitiaCap">Most militia that may be called (the data's share of the residents).</param>
/// <param name="AttackerPower">The attackers' power at the start (03_combat_design §11.1).</param>
/// <param name="DefenderPower">The defenders' power at the start.</param>
/// <param name="AttackerIntelAge">Age in ticks of what the attackers knew of the defenders (03_combat_design §4.4); -1: nothing.</param>
/// <param name="DefenderIntelAge">Age in ticks of what the defenders knew of the attackers; -1: nothing.</param>
public sealed record BattleSetup(
    int Id,
    BattleKind Kind,
    long StartTick,
    int CenterTile,
    int HalfWidth,
    int HalfHeight,
    int EntryTile,
    int AttackerFaction,
    int DefenderFaction,
    int Settlement,
    int Party,
    IReadOnlyList<int> AttackerSquads,
    IReadOnlyList<int> DefenderSquads,
    IReadOnlyList<EntityId> Fortifications,
    IReadOnlyList<EntityId> Engines,
    int MilitiaCap,
    int AttackerPower,
    int DefenderPower,
    int AttackerIntelAge,
    int DefenderIntelAge)
{
    /// <summary>The value of <see cref="Settlement"/> and <see cref="Party"/> that names none (the player's city, no party).</summary>
    public const int None = -1;

    /// <summary>True when the battle is fought at the player's own city.</summary>
    public bool AtPlayerCity => Settlement == None;
}
