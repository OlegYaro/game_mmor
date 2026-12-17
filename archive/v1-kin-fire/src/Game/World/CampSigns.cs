using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Sim;

namespace Game.World;

/// <summary>
/// The signs of a camp's intent that a scout sees (wave 4a, Б17, 03_combat_design §8.3): the engine yard where the camp works on a siege
/// engine, and the bonfire that flares up while a war party gathers.
/// </summary>
/// <param name="Settlement">The camp's number.</param>
/// <param name="Yard">The engine in its yard (unfinished with the share saved, or finished), or null without a yard.</param>
/// <param name="YardX">Column of the tile the yard stands on.</param>
/// <param name="YardY">Row of the tile the yard stands on.</param>
/// <param name="FirePermille">How high the gathering fire burns, 0 while no party gathers.</param>
/// <param name="BonfireX">Column of the camp's bonfire, or -1 without one.</param>
/// <param name="BonfireY">Row of the camp's bonfire, or -1 without one.</param>
public readonly record struct CampSign(int Settlement, EngineYard? Yard, int YardX, int YardY, int FirePermille, int BonfireX, int BonfireY);

/// <summary>Reads the signs of the camps on the map for the siege layer; nothing here changes the game.</summary>
public static class CampSigns
{
    /// <summary>Id of the bonfire building of an orc camp.</summary>
    public const string BonfireId = "orc_bonfire";

    /// <summary>Tiles from a camp's centre the yard is looked for at, nearest ring first (a search bound, not balance).</summary>
    public const int YardRings = 6;

    /// <summary>
    /// Step 3b, wave 3б.10: the share of a flare a stand's camp-fire burns with while no party gathers (a calm flame, a thousandth of the way to the
    /// full flare, so its size is the fire's own). A drawing constant, not balance.
    /// </summary>
    public const int StandFirePermille = 1;

    /// <summary>First ring the yard is looked for at: clear of the camp's hall and huts.</summary>
    public const int YardFirstRing = 3;

    /// <summary>The signs of every camp on the map that the player has seen and that shows any, in settlement order.</summary>
    public static IReadOnlyList<CampSign> Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        List<CampSign> signs = [];
        if (sim.World is not { } world)
        {
            return signs;
        }

        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (!Stands(s) || s.IsSubjugated || !Known(sim, world, s))
            {
                continue;
            }

            EngineYard? yard = SettlementMaterializer.EngineYardOf(sim, s);
            int fire = SettlementMaterializer.GatheringFirePermille(sim, s);

            // Step 3b, wave 3б.10 (A2-17): the camp-fire of a stand standing is seen from the map once the stand is found, gathering or not: a calm flame
            // of the normal size, at the bonfire when it is on the map, else at the stand's centre (where its template puts the bonfire).
            bool stand = s.IsStand;
            if (stand)
            {
                fire = Math.Max(fire, StandFirePermille);
            }

            if (yard is null && fire == 0)
            {
                continue;
            }

            (int bx, int by) = BonfireOf(sim, world, s.Id);
            if (stand && bx < 0)
            {
                (bx, by) = (s.X, s.Y);
            }

            (int yx, int yy) = yard is null ? (-1, -1) : YardTile(world, s);
            signs.Add(new CampSign(s.Id, yard, yx, yy, bx < 0 ? 0 : fire, bx, by));
        }

        return signs;
    }

    /// <summary>
    /// Step 3b, wave 3б.10: true when the settlement stands for the signs: an active camp, or a raid's stand not yet left (a stand far away is strategic,
    /// never active, and still stands).
    /// </summary>
    public static bool Stands(SettlementRecord s) => s.IsStand ? s.State != SettlementState.Destroyed : s.State == SettlementState.Active;

    /// <summary>
    /// Step 3b, wave 3б.10: true when the player knows the camp's place for the signs and the shield over it: <see cref="Scouted"/> for a camp; for a raid's
    /// stand the same as «found» (<see cref="Scouting.IsKnownCamp"/>: its tile seen once, or an intel record), so what the letter «Клан поставил стоянку» and the
    /// map mark show, the ground shows too.
    /// </summary>
    public static bool Known(Simulation sim, GameWorld world, SettlementRecord s)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return s.IsStand ? Core.Raids.Scouting.IsKnownCamp(sim, s.Id) : Scouted(world, s);
    }

    /// <summary>True when the player has seen the camp: its centre is in sight now, or an intel record of it exists.</summary>
    public static bool Scouted(GameWorld world, SettlementRecord s)
    {
        ArgumentNullException.ThrowIfNull(world);
        FogState fog = world.Fog.GetState(s.X, s.Y);
        return fog == FogState.Visible || (fog != FogState.Unknown && world.Factions.Intel.TryGet(FactionIds.Player, s.Id, out _));
    }

    // The bonfire building of camp `settlement`, or (-1, -1).
    private static (int X, int Y) BonfireOf(Simulation sim, GameWorld world, int settlement)
    {
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].Settlement == settlement && string.Equals(Construction.DefOf(sim.Content, buildings[i]).Id, BonfireId, StringComparison.Ordinal))
            {
                return (buildings[i].X, buildings[i].Y);
            }
        }

        return (-1, -1);
    }

    /// <summary>
    /// The tile the yard of camp <paramref name="s"/> stands on: the first free tile (nobody and no building on it) on the rings round its
    /// centre, ring by ring, row by row; the centre's own tile when everything is taken.
    /// </summary>
    public static (int X, int Y) YardTile(GameWorld world, SettlementRecord s)
    {
        ArgumentNullException.ThrowIfNull(world);
        for (int r = YardFirstRing; r <= YardFirstRing + YardRings; r++)
        {
            for (int y = s.Y - r; y <= s.Y + r; y++)
            {
                for (int x = s.X - r; x <= s.X + r; x++)
                {
                    if (Math.Max(Math.Abs(x - s.X), Math.Abs(y - s.Y)) == r && x >= 0 && y >= 0 && x < world.Size && y < world.Size
                        && world.Tiles.GetOccupant(x, y) == EntityId.None)
                    {
                        return (x, y);
                    }
                }
            }
        }

        return (s.X, s.Y);
    }
}
