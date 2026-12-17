using Core.Content;
using Core.Factions;
using Core.Sim;

namespace Game.World;

/// <summary>What a stand's ground shows.</summary>
public enum StandSightKind
{
    /// <summary>The heap of loot of a stand standing (what a camp's huts do not show).</summary>
    Loot,

    /// <summary>A burnt tent where a tent of a stand left or taken stood.</summary>
    BurntTent,

    /// <summary>The cold fire place where the stand's bonfire stood; the smoke of a fresh ruin rises from it.</summary>
    Ashes,
}

/// <summary>
/// One sight on a raid stand's ground (step 3b, wave 3б.10, A2-17).
/// </summary>
/// <param name="Settlement">The stand's number.</param>
/// <param name="Kind">What is drawn.</param>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
/// <param name="EndTick">For the ashes and the burnt tents: the tick the stand was left or taken (the smoke counts from it), or −1 when unknown.</param>
public readonly record struct StandSight(int Settlement, StandSightKind Kind, int X, int Y, long EndTick);

/// <summary>
/// The sights of the raid stands on the ground (step 3b, wave 3б.10, A2-17), read from the faction table: the heap of loot at a stand the player has
/// seen standing, and, where a stand was left or taken, its ashes and burnt tents on the places of its template (a stand off the map has no buildings
/// left to show). Godot-free, so the tests read the same list the layer draws. Nothing here changes the game.
/// </summary>
public static class StandSights
{
    /// <summary>Tile offset of the heap of loot from a stand's centre (clear of the bonfire, the posts and the tents).</summary>
    public static readonly (int Dx, int Dy) LootPlace = (2, 2);

    /// <summary>
    /// Offset from the origin of a tent of the template to the tile its burnt picture stands on (the tent's middle). A drawing constant: the
    /// template's tents are three tiles wide.
    /// </summary>
    public const int TentMiddle = 1;

    /// <summary>The sights of every stand the player knows the place of, in number order; none for a stand he has not seen.</summary>
    public static IReadOnlyList<StandSight> Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        List<StandSight> sights = [];
        if (sim.World is not { } world)
        {
            return sights;
        }

        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (!s.IsStand || !FactionIds.IsEvil(sim.Content, s.Faction))
            {
                continue;
            }

            if (s.State != SettlementState.Destroyed)
            {
                if (!s.IsSubjugated && CampSigns.Known(sim, world, s))
                {
                    sights.Add(new StandSight(s.Id, StandSightKind.Loot, s.X + LootPlace.Dx, s.Y + LootPlace.Dy, -1));
                }

                continue;
            }

            if (world.Fog.GetState(s.X, s.Y) == Core.Fog.FogState.Unknown)
            {
                continue;
            }

            long end = EndOf(world, s.Id);
            sights.Add(new StandSight(s.Id, StandSightKind.Ashes, s.X, s.Y, end));
            if (SettlementMaterializer.TemplateOf(sim.Content, s) is not { } template)
            {
                continue;
            }

            foreach (TemplateBuildingDef building in template.Buildings)
            {
                if (building.Building != CampSigns.BonfireId)
                {
                    sights.Add(new StandSight(s.Id, StandSightKind.BurntTent, s.X + building.Dx + TentMiddle, s.Y + building.Dy + TentMiddle, end));
                }
            }
        }

        return sights;
    }

    /// <summary>The tick stand <paramref name="settlement"/> was left or taken (the last such event of the journal), or −1 when the journal has none.</summary>
    public static long EndOf(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        long end = -1;
        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Settlement == settlement && e.Kind is FactionEventKind.StandLeft or FactionEventKind.StandTaken)
            {
                end = Math.Max(end, e.Tick);
            }
        }

        return end;
    }
}
