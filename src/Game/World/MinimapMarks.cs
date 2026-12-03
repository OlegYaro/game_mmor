using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Jobs;
using Core.Siege;
using Core.Sim;

namespace Game.World;

/// <summary>What a mark of the minimap stands for (third night list, Q19, UX-27).</summary>
public enum MinimapMarkKind
{
    /// <summary>A fighter of the player: a member of a squad, an engine, a guard on command.</summary>
    Own,

    /// <summary>The hero.</summary>
    Hero,

    /// <summary>A fighter of a faction at war with the player, on a tile the player sees now.</summary>
    Enemy,

    /// <summary>A building of the player that stands still for a reason the town can mend (the badge of UX-07).</summary>
    Problem,

    /// <summary>A building of the player broken to the ground (a gate, a wall, a tower).</summary>
    Breach,
}

/// <summary>A mark of the minimap: its tile index (<c>y × size + x</c>) and what it stands for.</summary>
public readonly record struct MinimapMark(int Tile, MinimapMarkKind Kind);

/// <summary>
/// The minimap as a desk (Q19, UX-27): the marks of the player's fighters, of the enemies it sees, and of the problems of its
/// town, read from Core at the tick. Enemies stand only on tiles the player sees now (the fog keeps what it hides); peaceful
/// strangers are no enemies (<see cref="FactionRules.IsHostile"/>). A problem is a building whose badge is up
/// (<see cref="BuildingBadges.StateOf"/>) or a fortification broken to the ground. Godot-free, so it is tested.
/// </summary>
public static class MinimapMarks
{
    /// <summary>Puts the marks of <paramref name="sim"/> into <paramref name="into"/> (cleared first); returns their number.</summary>
    public static int Collect(Simulation sim, List<MinimapMark> into)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (sim.World is not { } world)
        {
            return 0;
        }

        int size = world.Size;
        var squadded = new HashSet<EntityId>();
        foreach (SquadRecord squad in Squads.All(sim))
        {
            if (squad.Faction == FactionIds.Player)
            {
                squadded.UnionWith(squad.Members);
            }
        }

        var hostile = new Dictionary<byte, bool>();
        ReadOnlySpan<EntityId> entities = world.Combatants.Entities;
        Span<Combatant> combatants = world.Combatants.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            EntityId entity = entities[i];
            Combatant combatant = combatants[i];
            if (combatant.Hp <= 0 || !sim.Positions.TryGet(entity, out Position p) || p.TileX < 0 || p.TileY < 0 || p.TileX >= size || p.TileY >= size)
            {
                continue;
            }

            int tile = (p.TileY * size) + p.TileX;
            if (combatant.Faction == FactionIds.Player)
            {
                if (world.Heroes.Has(entity))
                {
                    into.Add(new MinimapMark(tile, MinimapMarkKind.Hero));
                }
                else if (squadded.Contains(entity) || !world.Residents.Has(entity))
                {
                    into.Add(new MinimapMark(tile, MinimapMarkKind.Own));
                }

                continue;
            }

            if (world.Fog.GetState(p.TileX, p.TileY) != FogState.Visible)
            {
                continue;
            }

            if (!hostile.TryGetValue(combatant.Faction, out bool war))
            {
                war = FactionRules.IsHostile(sim, FactionIds.Player, combatant.Faction);
                hostile[combatant.Faction] = war;
            }

            if (war)
            {
                into.Add(new MinimapMark(tile, MinimapMarkKind.Enemy));
            }
        }

        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        Span<Building> values = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = values[i];
            if (b.Settlement != Building.PlayerSettlement || b.X < 0 || b.Y < 0 || b.X >= size || b.Y >= size)
            {
                continue;
            }

            int tile = (b.Y * size) + b.X;
            if (b.State == BuildingState.Active && world.Durabilities.TryGet(buildings[i], out Durability durability) && durability.Hp <= 0)
            {
                into.Add(new MinimapMark(tile, MinimapMarkKind.Breach));
            }
            else if (BuildingBadges.StateOf(BuildingStatuses.Of(sim, buildings[i])) is not null)
            {
                into.Add(new MinimapMark(tile, MinimapMarkKind.Problem));
            }
        }

        return into.Count;
    }

    /// <summary>
    /// The tile a minimap point stands on: the flat tile under world pixel (<paramref name="px"/>, <paramref name="py"/>),
    /// or null off the map (a right click outside the diamond orders nothing).
    /// </summary>
    public static (int X, int Y)? TileAt(int px, int py, int size)
    {
        (int x, int y) = Core.Geometry.IsoProjection.TileAtPixel(px, py);
        return x >= 0 && y >= 0 && x < size && y < size ? (x, y) : null;
    }
}
