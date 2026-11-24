using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Siege;
using Core.Sim;

namespace Game.World;

/// <summary>How worn a wall or a tower looks (wave 4a, Б14): from whole to a breach that both sides walk through.</summary>
public enum WallWear
{
    /// <summary>Above two thirds of its health, or no wall at all: nothing shows.</summary>
    Whole = 0,

    /// <summary>Between a third and two thirds: cracks run down the faces.</summary>
    Cracked = 1,

    /// <summary>Below a third: deep cracks, chipped blocks and rubble at the foot.</summary>
    Broken = 2,

    /// <summary>No health left: a heap of rubble, ground to walk on (<see cref="WallTileKind.Breach"/>).</summary>
    Breached = 3,
}

/// <summary>Reads the wear of the walls and towers for the siege layer; the thresholds are the picture's, the damage itself is Core's.</summary>
public static class WallDamage
{
    /// <summary>Thousandths of health up to which a wall shows cracks.</summary>
    public const int CrackedUpTo = 660;

    /// <summary>Thousandths of health up to which a wall shows deep cracks and rubble.</summary>
    public const int BrokenUpTo = 330;

    /// <summary>The wear of a wall with <paramref name="hp"/> of <paramref name="maxHp"/> health.</summary>
    public static WallWear Of(int hp, int maxHp)
    {
        if (hp <= 0)
        {
            return WallWear.Breached;
        }

        long share = maxHp <= 0 ? 1000 : (long)hp * 1000 / maxHp;
        return share <= BrokenUpTo ? WallWear.Broken : share <= CrackedUpTo ? WallWear.Cracked : WallWear.Whole;
    }

    /// <summary>
    /// The wear of <paramref name="building"/>: a wall or a tower with durability shows it; a gate (it is not breached, it opens), a hall
    /// and everything else stay <see cref="WallWear.Whole"/>.
    /// </summary>
    public static WallWear Of(Simulation sim, GameWorld world, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Durabilities.TryGet(building, out Durability durability) || !world.Buildings.TryGet(building, out Building b))
        {
            return WallWear.Whole;
        }

        BuildingDef def = Construction.DefOf(sim.Content, b);
        if (def.Levels[Math.Clamp(b.Level - 1, 0, def.Levels.Count - 1)].Defense?.Kind is not ("wall" or "tower"))
        {
            return WallWear.Whole;
        }

        return Of(durability.Hp, Fortifications.MaxHp(sim, building));
    }
}
