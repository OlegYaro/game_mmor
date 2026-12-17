using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Sim;

namespace Game.World;

/// <summary>
/// Step 3b wave 3б.3 (VIS-25): where the dust of a raid that has been announced rises, and how heavy it is.
/// </summary>
/// <param name="Tile">The tile the raiders will appear at: the party's approach tile, the entry tile when it has none.</param>
/// <param name="HeatPermille">0 to 1000: how near the arrival is (the dust thickens as the raid comes closer), never below <see cref="RaidApproachRules.FirstDustPermille"/>.</param>
public readonly record struct ApproachDust(int Tile, int HeatPermille);

/// <summary>
/// Step 3b wave 3б.3 (VIS-25): one fighter of a raid on the player's map, for the column drawn over the fog.
/// </summary>
/// <param name="Entity">The fighter.</param>
/// <param name="TileX">Column of its tile.</param>
/// <param name="TileY">Row of its tile.</param>
/// <param name="Position">Its position in the fixed-point units of Core.</param>
/// <param name="Retreating">True while its party walks out with its loot (the survivors going away), false while it walks in.</param>
/// <param name="Torch">True when it carries a torch (one in <see cref="RaidApproachRules.TorchEvery"/>).</param>
/// <param name="InFog">True when its tile is unexplored: the world layers draw nobody there, so the column draws it.</param>
public readonly record struct ColumnFigure(EntityId Entity, int TileX, int TileY, Position Position, bool Retreating, bool Torch, bool InFog);

/// <summary>
/// Step 3b wave 3б.3 (VIS-25, WLD-11): how a raid is seen coming by land and going away, only the view. The raid is announced some hours
/// ahead (<see cref="Alarm"/> news, the same the herald gives); from then on its dust rises over the fog at the place it will appear
/// (<see cref="DustOf"/>). When it is on the map its fighters walk in from that place: where the land is unexplored nothing draws them, so the
/// column is drawn over the fog (<see cref="Column"/>), a torch in the hand of every third as the light fails (<see cref="IsDusk"/>), and the
/// survivors walk off into the fog the same way. Godot-free, so it is tested.
/// </summary>
public static class RaidApproachRules
{
    /// <summary>[на глаз] The dust is at least this thick (of 1000) the moment the raid is announced.</summary>
    public const int FirstDustPermille = 300;

    /// <summary>[на глаз] The game hour (0 is dawn) from which the light fails and the raiders carry torches.</summary>
    public const int DuskFromHour = 16;

    /// <summary>[на глаз] One raider in this many carries a torch (by its entity number, so the same ones all the way).</summary>
    public const int TorchEvery = 3;

    /// <summary>True from <see cref="DuskFromHour"/> on, or from the first night hour when the data lets the night begin earlier (the day ends at hour 24).</summary>
    public static bool IsDusk(int hour, int nightStartHour) => hour >= Math.Min(DuskFromHour, nightStartHour);

    /// <summary>
    /// The dust of the earliest raid on the player that is announced (it gathers or marches, and the warning is out) and not yet on the map, or
    /// null: the dust rises from the news until the raiders appear.
    /// </summary>
    public static ApproachDust? DustOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        PartyRecord? coming = null;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Core.Buildings.Building.PlayerSettlement && party.Kind != PartyKind.Player
                && (party.State is PartyState.Gathering or PartyState.Marching) && sim.Tick >= party.WarnTick && party.EntryTile >= 0
                && (coming is null || party.ArriveTick < coming.ArriveTick))
            {
                coming = party;
            }
        }

        if (coming is null)
        {
            return null;
        }

        long span = Math.Max(1L, coming.ArriveTick - coming.WarnTick);
        int heat = (int)Math.Clamp((sim.Tick - coming.WarnTick) * 1000L / span, FirstDustPermille, 1000);
        return new ApproachDust(coming.ApproachTile >= 0 ? coming.ApproachTile : coming.EntryTile, heat);
    }

    /// <summary>
    /// The fighters of the raids that are on the player's map (walking in, fighting or retreating), alive, in entity order, into
    /// <paramref name="into"/> (cleared first); returns their number.
    /// </summary>
    public static int Column(Simulation sim, List<ColumnFigure> into)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (sim.World is not { } world)
        {
            return 0;
        }

        var onMap = new Dictionary<int, bool>();
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Core.Buildings.Building.PlayerSettlement && party.Kind != PartyKind.Player
                && (party.State is PartyState.Engaged or PartyState.Retreating))
            {
                onMap[party.Id] = party.State == PartyState.Retreating;
            }
        }

        if (onMap.Count == 0)
        {
            return 0;
        }

        ReadOnlySpan<EntityId> entities = world.PartyMembers.Entities;
        Span<PartyMember> roles = world.PartyMembers.Values;
        int size = world.Size;
        for (int i = 0; i < entities.Length; i++)
        {
            if (!onMap.TryGetValue(roles[i].Party, out bool retreating) || !world.Combatants.TryGet(entities[i], out Combatant combatant) || combatant.Hp <= 0
                || !sim.Positions.TryGet(entities[i], out Position position) || position.TileX < 0 || position.TileY < 0 || position.TileX >= size || position.TileY >= size)
            {
                continue;
            }

            bool inFog = world.Fog.GetState(position.TileX, position.TileY) == FogState.Unknown;
            into.Add(new ColumnFigure(entities[i], position.TileX, position.TileY, position, retreating, entities[i].Index % TorchEvery == 0, inFog));
        }

        return into.Count;
    }
}
