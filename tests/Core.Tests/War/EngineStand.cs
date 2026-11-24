using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Siege;
using Core.Siege.Engines;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>How the mantlet of a <see cref="MantletStand"/> is used.</summary>
internal enum MantletUse
{
    /// <summary>No mantlet: the ladder carriers walk up alone.</summary>
    None,

    /// <summary>The mantlet walks ahead of the carriers, who follow it and keep in its arc (a player's order «за мантелетом»).</summary>
    Escort,

    /// <summary>The mantlet walks ahead on its own and the carriers go their own way (the control: a decoy, not a cover).</summary>
    Alone,
}

/// <summary>What a <see cref="MantletStand"/> came to.</summary>
/// <param name="Lost">Health the carriers lost (the dead count all of theirs).</param>
/// <param name="Health">Health the carriers had.</param>
/// <param name="Fallen">Carriers killed.</param>
/// <param name="MantletHp">Health the mantlet lost.</param>
internal sealed record MantletOutcome(int Lost, int Health, int Fallen, int MantletHp)
{
    public int LostPermille => Health == 0 ? 0 : Lost * 1000 / Health;
}

/// <summary>
/// The stand of the mantlet (06_plan Б14, крит. В5): ladder carriers walk 16 tiles to the foot of a wall under three archers and stand
/// there while the ladder goes up, with the mantlet ahead of them, with a mantlet that walks alone, or without one. The combat stream is
/// shifted by the seed. The carriers are the raid's orc warriors, the archers the player's (they hold their tiles, the arrows are boards
/// in the storage).
/// </summary>
internal sealed class MantletStand
{
    private const int DrawsPerSeed = 7;
    private const int Carriers = 4;
    private const int HoldTicks = 150;

    private readonly Simulation _sim;
    private readonly MantletUse _use;
    private readonly List<EntityId> _carriers = [];
    private readonly List<EntityId> _archers = [];
    private readonly EntityId _mantlet;
    private readonly int _x;
    private readonly int _y;
    private readonly int _destY;

    public MantletStand(MantletUse use, int seed, int archers = 3)
    {
        _use = use;
        _sim = NewSiege(Jobs.JobTestWorld.Quiet);
        (_x, _y) = FlatArea(_sim, 16, 26, level: false);
        _destY = _y + 7;
        StockArrows(_sim, 200);
        Xoshiro256StarStar combat = _sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }

        for (int i = 0; i < archers; i++)
        {
            EntityId archer = Spawn(_sim, "unit_archer", FactionIds.Player, _x + 5 + (i * 2), _y + 2);
            Assert.True(CombatRules.SetOrder(_sim, archer, new CombatOrder(CombatOrderKind.Hold, Tile(_sim, _x + 5 + (i * 2), _y + 2), EntityId.None, CombatStance.Hold, _sim.Tick)));
            _archers.Add(archer);
        }

        (int dx, int dy)[] starts = [(-1, 0), (1, 0), (0, 1), (0, 2)];
        int startY = _y + 21;
        for (int i = 0; i < Carriers; i++)
        {
            EntityId carrier = Spawn(_sim, "orc_warrior", Orc, _x + 8 + starts[i].dx, startY + starts[i].dy);
            _carriers.Add(carrier);
        }

        _mantlet = use == MantletUse.None ? EntityId.None : Spawn(_sim, "siege_mantlet", Orc, use == MantletUse.Escort ? _x + 8 : _x + 12, startY - 1);
    }

    public MantletOutcome Run()
    {
        long holdSince = -1;
        for (int i = 0; i < 4000; i++)
        {
            Orders(ref holdSince);
            _sim.Step();
            if (holdSince >= 0 && _sim.Tick - holdSince >= HoldTicks)
            {
                break;
            }
        }

        int health = _carriers.Sum(c => UnitHp(_sim, "orc_warrior"));
        int lost = _carriers.Sum(c => CombatRules.IsAlive(_sim, c) ? UnitHp(_sim, "orc_warrior") - CombatantOf(_sim, c).Hp : UnitHp(_sim, "orc_warrior"));
        int mantletLost = _mantlet == EntityId.None ? 0 : CombatRules.IsAlive(_sim, _mantlet) ? UnitHp(_sim, "siege_mantlet") - CombatantOf(_sim, _mantlet).Hp : UnitHp(_sim, "siege_mantlet");
        return new MantletOutcome(lost, health, _carriers.Count(c => !CombatRules.IsAlive(_sim, c)), mantletLost);
    }

    // The mantlet goes to the foot; with the escort the carriers go to the tiles right behind it (re-ordered every 5 ticks, as a player who
    // keeps them close would), else to the foot; once they stand there the ladder is «going up» for HoldTicks.
    private void Orders(ref long holdSince)
    {
        if (_sim.Tick % 5 != 0 || holdSince >= 0)
        {
            return;
        }

        int target = Tile(_sim, _x + 8, _destY);
        bool mantletAlive = _mantlet != EntityId.None && CombatRules.IsAlive(_sim, _mantlet);
        if (mantletAlive)
        {
            CombatRules.SetOrder(_sim, _mantlet, new CombatOrder(CombatOrderKind.Move, Tile(_sim, _use == MantletUse.Escort ? _x + 8 : _x + 12, _destY - 1), EntityId.None, CombatStance.Hold, _sim.Tick));
        }

        (int dx, int dy)[] behind = [(-1, 1), (1, 1), (0, 2), (0, 3)];
        for (int i = 0; i < _carriers.Count; i++)
        {
            if (!CombatRules.IsAlive(_sim, _carriers[i]))
            {
                continue;
            }

            int tile = target;
            if (_use == MantletUse.Escort && mantletAlive)
            {
                (int mx, int my) = TileOf(_sim, _mantlet);
                tile = Tile(_sim, Math.Clamp(_x + 8 + behind[i].dx, 1, _sim.World!.Size - 2), Math.Min(_y + 25, my + behind[i].dy));
                if (my + behind[i].dy > _destY + 1)
                {
                    tile = Tile(_sim, _x + 8 + behind[i].dx, _destY + behind[i].dy);
                }
            }
            else
            {
                tile = Tile(_sim, _x + 8 + (i % 2 == 0 ? -1 : 1), _destY + (i / 2));
            }

            CombatRules.SetOrder(_sim, _carriers[i], new CombatOrder(CombatOrderKind.Move, tile, EntityId.None, CombatStance.Hold, _sim.Tick));
        }

        bool there = _carriers.Where(c => CombatRules.IsAlive(_sim, c)).All(c => TileOf(_sim, c).Y <= _destY + 4);
        if (there && _carriers.Any(c => CombatRules.IsAlive(_sim, c)))
        {
            holdSince = _sim.Tick;
        }
    }
}

/// <summary>What a <see cref="BallistaStand"/> came to.</summary>
/// <param name="RamKilled">The ram fell.</param>
/// <param name="RamKilledTick">Tick the ram fell; -1 when it lived.</param>
/// <param name="GateFellTick">Tick the gate fell; -1 when it held.</param>
/// <param name="Bolts">Bolts the tower's ballista loosed.</param>
internal sealed record BallistaOutcome(bool RamKilled, long RamKilledTick, long GateFellTick, int Bolts)
{
    /// <summary>The ram fell and the gate stood at that moment.</summary>
    public bool RamBeforeGate => RamKilled && (GateFellTick < 0 || RamKilledTick < GateFellTick);
}

/// <summary>
/// The stand of the ballista (06_plan Б14, сценарий 11): a raid of a ram and four warriors goes for a gate of the first level with two
/// archers on the tower beside it (the second level, fitted with a ballista or not) and four guards behind it. The raid is lost or home
/// when the ram is dead or the gate has fallen; the combat stream is shifted by the seed.
/// </summary>
internal sealed class BallistaStand
{
    private const int DrawsPerSeed = 11;

    private readonly Simulation _sim;
    private readonly EntityId _gate;
    private readonly EntityId _ram;
    private readonly EntityId _tower;

    public BallistaStand(bool ballista, int seed, int warriors = 4)
    {
        _sim = NewSiege(Jobs.JobTestWorld.QuietArmed);
        GameWorld world = _sim.World!;
        Assert.True(_sim.Content.TryGetId("town", out DefId town));
        world.ReachedEra = town;
        const int Side = 11;
        (int x0, int y0) = FlatArea(_sim, Side, Side + 14, level: false);
        int x1 = x0 + Side - 1;
        int y1 = y0 + Side - 1;
        int gateX = x0 + (Side / 2) - 1;
        BallistaFitDef fit = _sim.Content.Siege.BallistaFit!;

        // The ring of SiegeAssault: wall on three sides, on the south side wall, a tower (the second level, to take the ballista), the
        // gate of the first level, a second tower, wall.
        for (int x = x0; x <= x1; x++)
        {
            Fort(_sim, "wall", x, y0);
            if (x < gateX - 2 || x > gateX + 3)
            {
                Fort(_sim, "wall", x, y1);
            }
        }

        for (int y = y0 + 1; y < y1; y++)
        {
            Fort(_sim, "wall", x0, y);
            Fort(_sim, "wall", x1, y);
        }

        _tower = Fort(_sim, "tower", gateX - 2, y1 - 1, level: fit.TowerLevel);
        Fort(_sim, "tower", gateX + 2, y1 - 1, level: fit.TowerLevel);
        _gate = Fort(_sim, "gate", gateX, y1);
        Fort(_sim, "wall_stairs", x0 + 1, y0 + 1);
        StockArrows(_sim, 200);
        for (int i = 0; i < 4; i++)
        {
            Post(Soldier(_sim, "guard", gateX - 1 + i, y1 - 2));
        }

        if (ballista)
        {
            foreach (ItemAmountDef cost in fit.FitCost)
            {
                Give(_sim, cost.Item, cost.Count);
            }

            _sim.Enqueue(new FitBallistaCommand(_tower));
        }

        Post(Soldier(_sim, "archer", gateX - 2, y1 - 1));
        Post(Soldier(_sim, "archer", gateX - 2, y1 - 1));

        // The fit is ready before the raid comes (the raid is announced days ahead).
        for (int i = 0; i < fit.FitTicks + 5; i++)
        {
            _sim.Step();
        }

        Xoshiro256StarStar combat = _sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }

        int startY = Math.Min(world.Size - 2, y1 + 18);
        (int rx, int ry) = PassableNear(_sim, gateX, startY);
        _ram = Spawn(_sim, "orc_ram", Orc, rx, ry);
        Assert.True(CombatRules.SetOrder(_sim, _ram, new CombatOrder(CombatOrderKind.Objective, Tile(_sim, gateX, y1), _gate, CombatStance.Aggressive, _sim.Tick)));
        for (int i = 0; i < warriors; i++)
        {
            (int wx, int wy) = PassableNear(_sim, gateX - 1 + i, startY + 1);
            EntityId warrior = Spawn(_sim, "orc_warrior", Orc, wx, wy);
            Assert.True(CombatRules.SetOrder(_sim, warrior, new CombatOrder(CombatOrderKind.Objective, Tile(_sim, gateX, y1), _gate, CombatStance.Aggressive, _sim.Tick)));
        }
    }

    public BallistaOutcome Run(int limit = 6000)
    {
        GameWorld world = _sim.World!;
        long ramDead = -1;
        long gateDown = -1;
        for (int i = 0; i < limit; i++)
        {
            _sim.Step();
            ramDead = ramDead < 0 && !CombatRules.IsAlive(_sim, _ram) ? _sim.Tick : ramDead;
            gateDown = gateDown < 0 && world.Durabilities.TryGet(_gate, out Durability d) && d.Hp == 0 ? _sim.Tick : gateDown;
            if (ramDead >= 0 || gateDown >= 0)
            {
                break;
            }
        }

        int bolts = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EngineFired && e.Subject == _tower);
        return new BallistaOutcome(ramDead >= 0, ramDead, gateDown, bolts);
    }

    private EntityId Post(EntityId fighter)
    {
        (int x, int y) = TileOf(_sim, fighter);
        Assert.True(CombatRules.SetOrder(_sim, fighter, new CombatOrder(CombatOrderKind.Hold, Tile(_sim, x, y), EntityId.None, CombatStance.Hold, _sim.Tick)));
        return fighter;
    }
}

/// <summary>What a <see cref="CatapultStand"/> came to.</summary>
/// <param name="Stones">Stones shot until the wall fell; -1 when it stood.</param>
internal sealed record CatapultOutcome(int Stones);

/// <summary>
/// The stand of the catapult (06_plan Б14, сценарий 11): a crewed catapult of the raid against a wall of the second level; the stones until
/// it falls into a breach. The combat stream is shifted by the seed.
/// </summary>
internal static class CatapultStand
{
    private const int DrawsPerSeed = 13;

    public static CatapultOutcome Run(int seed)
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        UnitDef catapultUnit = sim.Content.Get<UnitDef>(Id(sim, "siege_catapult"));
        (int x, int y) = FlatArea(sim, 11, 17, level: false);
        Ring(sim, x, y, 9, wallLevel: 2);
        int wallTile = Tile(sim, x + 6, y + 8);
        EntityId wall = world.Tiles.GetOccupant(x + 6, y + 8);
        Xoshiro256StarStar combat = sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }

        EntityId catapult = Spawn(sim, "siege_catapult", Orc, x + 6, y + 14);
        foreach ((int dx, int dy) in new[] { (5, 13), (7, 13), (5, 14) })
        {
            EntityId crew = Spawn(sim, "orc_warrior", Orc, x + dx, y + dy);
            Assert.True(CombatRules.SetOrder(sim, crew, new CombatOrder(CombatOrderKind.Hold, Tile(sim, x + dx, y + dy), EntityId.None, CombatStance.Hold, sim.Tick)));
        }

        Assert.True(CombatRules.SetOrder(sim, catapult, new CombatOrder(CombatOrderKind.Objective, wallTile, wall, CombatStance.Aggressive, sim.Tick)));
        for (int i = 0; i < 3000 + catapultUnit.PackTicks; i++)
        {
            sim.Step();
            if (world.Durabilities.Get(wall).Hp == 0)
            {
                return new CatapultOutcome(world.CombatEvents.Count(e => e.Kind == CombatEventKind.EngineFired && e.Subject == catapult));
            }
        }

        return new CatapultOutcome(-1);
    }
}
