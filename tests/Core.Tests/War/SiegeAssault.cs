using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Siege;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>How well a settlement is fortified in <see cref="SiegeAssault"/>.</summary>
internal enum Fortification
{
    /// <summary>No walls: the defenders stand on the ground.</summary>
    None,

    /// <summary>Palisade, wooden gate, wooden towers.</summary>
    Palisade,

    /// <summary>Stone wall, banded gate, stone towers.</summary>
    Stone,
}

/// <summary>What a <see cref="SiegeAssault"/> came to.</summary>
/// <param name="DefendersLost">Defenders killed.</param>
/// <param name="Defenders">Defenders at the start.</param>
/// <param name="AttackersLost">Raiders killed.</param>
/// <param name="FirstGateBlowTick">Tick of the first blow on the gate; -1 when none.</param>
/// <param name="BreachTick">Tick the gate broke; -1 when it held.</param>
/// <param name="EndTick">Tick the fight ended (the raid retreats at half its fighters, or the defenders are gone).</param>
/// <param name="LaddersUp">Ladders that stood.</param>
internal sealed record AssaultOutcome(int DefendersLost, int Defenders, int AttackersLost, long FirstGateBlowTick, long BreachTick, long EndTick, int LaddersUp)
{
    /// <summary>Ticks from the first blow on the gate to the breach; -1 when it held or nobody struck it.</summary>
    public long BreachTicks => FirstGateBlowTick >= 0 && BreachTick >= 0 ? BreachTick - FirstGateBlowTick : -1;

    public int DefendersLostPermille => Defenders == 0 ? 0 : DefendersLost * 1000 / Defenders;
}

/// <summary>
/// The «лучше замок» check of <c>docs/research/siege-walls.md</c>: the same 300-point raid (6 orc warriors, 4 orc archers)
/// against 8 guards and 4 archers behind no walls, a palisade or a stone wall. The raid's tactics stand in for slice C3:
/// the plan of <see cref="ISiegeHooks.PlanAssault"/> (a ladder against the wall nearest the entry, the gate), one warrior
/// carries the ladder to its foot and sets it up, the others go for the gate, the archers shoot from 6 tiles; the defenders
/// hold posts like the orders of slice C5 would put them: archers on the towers and the wall, guards behind the gate. The
/// raid retreats when half of it has fallen (raids.json 500‰).
/// </summary>
internal sealed class SiegeAssault
{
    public const int Side = 11;

    private readonly List<EntityId> _defenders = [];
    private readonly List<EntityId> _raiders = [];
    private readonly List<Carrier> _carriers = [];
    private readonly List<EntityId> _rams = [];
    private readonly Dictionary<EntityId, int> _posts = [];
    private readonly bool _active;
    private readonly int _center;
    private readonly EntityId _gate;

    public SiegeAssault(Fortification fortification, int raidScale = 1, int defenderScale = 1, Simulation? sim = null, int maxLadders = 6,
        int warriors = DefaultWarriors, int archers = DefaultArchers, int forge = 2, int rams = 0, bool cauldron = false, bool active = false)
    {
        _active = active;
        int group = warriors + archers;
        // Wave 4: the stand's forge arms by its level, as if its smith were at it (JobTestWorld.QuietArmed).
        Sim = sim ?? NewSiege(Core.Tests.Jobs.JobTestWorld.QuietArmed);
        Fortification = fortification;
        GameWorld world = Sim.World!;
        (int x0, int y0) = FlatArea(Sim, Side, Side, level: false);
        int x1 = x0 + Side - 1;
        int y1 = y0 + Side - 1;
        int gateX = x0 + (Side / 2) - 1;
        _center = Tile(Sim, x0 + (Side / 2), y0 + (Side / 2));
        int level = fortification == Fortification.Stone ? 2 : 1;
        if (fortification != Fortification.None)
        {
            for (int x = x0; x <= x1; x++)
            {
                Fort(Sim, "wall", x, y0, level: level);
            }

            for (int y = y0 + 1; y < y1; y++)
            {
                Fort(Sim, "wall", x0, y, level: level);
                Fort(Sim, "wall", x1, y, level: level);
            }

            // South side: wall, tower, gate, tower, wall.
            Fort(Sim, "tower", gateX - 2, y1 - 1, level: level);
            Fort(Sim, "tower", gateX + 2, y1 - 1, level: level);
            for (int x = x0; x <= x1; x++)
            {
                if (x < gateX - 2 || x > gateX + 3)
                {
                    Fort(Sim, "wall", x, y1, level: level);
                }
            }

            _gate = Fort(Sim, "gate", gateX, y1, level: level);
            Fort(Sim, "wall_stairs", x0 + 1, y0 + 1);
            Fort(Sim, "wall_stairs", x0 + 1, y1 - 1);
        }

        // The settlement's forge is at level 2 by default: the defenders' weapons of the research's example (siege-walls.md).
        Fort(Sim, "forge", x0 + 4, y0 + 2, level: forge);

        // Wave 3 (К10): the archers' arrows are boards in the settlement's storage, a board for about twenty shots.
        CombatTestWorld.StockArrows(Sim, 200);

        // Defenders: archers on the towers and the south wall, guards behind the gate (holding: no sally through the gate).
        (int X, int Y)[] archerPosts = [(gateX - 2, y1), (gateX + 3, y1), (x0 + 1, y1), (x1 - 1, y1)];
        (int X, int Y)[] guardPosts = [.. Enumerable.Range(0, 8).Select(i => (gateX - 1 + (i % 4), y1 - 2 - (i / 4)))];
        for (int s = 0; s < defenderScale; s++)
        {
            foreach ((int ax, int ay) in archerPosts)
            {
                _defenders.Add(Post(Soldier(Sim, "archer", ax, ay - (fortification == Fortification.None ? 1 : 0) - s), CombatStance.Hold));
            }

            foreach ((int gx, int gy) in guardPosts)
            {
                _defenders.Add(Post(Soldier(Sim, "guard", gx, gy - (2 * s)), CombatStance.Hold));
            }
        }

        // The raid: groups of orc warriors and archers (30 points each) come from 12 tiles south of the gate.
        int entry = Tile(Sim, gateX, Math.Min(world.Size - 2, y1 + 12));
        for (int s = 0; s < raidScale; s++)
        {
            for (int i = 0; i < group; i++)
            {
                (int rx, int ry) = PassableNear(Sim, gateX - 2 + (i % 5) + (((s % 3) - 1) * 6), Math.Min(world.Size - 2, y1 + 11 + (i / 5) + ((group + 4) / 5 * (s / 3))));
                _raiders.Add(Spawn(Sim, i < warriors ? "orc_warrior" : "orc_archer", Orc, rx, ry));
            }
        }

        if (fortification != Fortification.None)
        {
            world.Factions.PartiesList.Add(new PartyRecord(FactionTable.FirstPartyId, Orc, PartyKind.Raid, 2, 1, 30 * group * raidScale,
                [new PartyUnitCount(Id(Sim, "orc_warrior"), warriors * raidScale), new PartyUnitCount(Id(Sim, "orc_archer"), archers * raidScale)], PartyState.Engaged, 0, 0, 0, 0,
                entry, _raiders.Count, -1));
            AssaultPlan plan = world.SiegeHooks.PlanAssault(Sim, FactionTable.FirstPartyId, entry);
            world.Factions.PartiesList.Clear();
            Assert.Equal(_gate, plan.ObjectiveBuilding);
            for (int k = 0; k < Math.Min(maxLadders, plan.LadderWallTiles.Count); k++)
            {
                int wall = plan.LadderWallTiles[k];
                _carriers.Add(new Carrier { Unit = _raiders[k * group % _raiders.Count], Wall = wall, Foot = LadderRules.FootTileOf(Sim, wall) });
            }
        }

        // Wave 5b-1: the raid's rams go for the gate with the warriors; the gate may have a ready cauldron (the active defense fits it).
        for (int r = 0; r < rams; r++)
        {
            (int rx, int ry) = PassableNear(Sim, gateX + r, Math.Min(world.Size - 2, y1 + 9));
            EntityId ram = Spawn(Sim, "orc_ram", Orc, rx, ry);
            _rams.Add(ram);
            Assert.True(CombatRules.SetOrder(Sim, ram, new CombatOrder(CombatOrderKind.Objective, Tile(Sim, gateX, y1), _gate, CombatStance.Aggressive, Sim.Tick)));
        }

        if (cauldron && _gate != EntityId.None)
        {
            world.Combat.CauldronsList.Add(new CauldronRecord(_gate, Sim.Tick, CauldronRecord.NeverPoured));
            Core.Tests.Buildings.BuildingTestWorld.Give(Sim, "wood", 60); // the fire under the cauldron: a wood a pour
        }

        foreach (EntityId defender in _defenders)
        {
            _posts[defender] = world.CombatOrders.Get(defender).Tile;
        }

        int size = world.Size;
        int gateTile = _gate != EntityId.None ? Tile(Sim, gateX, y1) : _center;
        for (int i = 0; i < _raiders.Count; i++)
        {
            bool archer = i % group >= warriors;
            int objective = archer ? Tile(Sim, gateX, Math.Min(size - 2, y1 + 6)) : gateTile;
            Carrier? carrier = _carriers.Find(c => c.Unit == _raiders[i]);
            objective = carrier?.Foot ?? objective;

            // A ladder carrier walks to the foot without stopping to fight (a move order); the others fight on their way.
            CombatOrderKind kind = carrier is not null ? CombatOrderKind.Move : CombatOrderKind.Objective;
            Assert.True(CombatRules.SetOrder(Sim, _raiders[i], new CombatOrder(kind, objective, EntityId.None, CombatStance.Aggressive, Sim.Tick)));
        }
    }

    /// <summary>Orc warriors in a group of the raid by default (the research's 300 points: 6 warriors, 4 archers).</summary>
    public const int DefaultWarriors = 6;

    /// <summary>Orc archers in a group of the raid by default.</summary>
    public const int DefaultArchers = 4;

    public Simulation Sim { get; }

    public Fortification Fortification { get; }

    public IReadOnlyList<EntityId> Defenders => _defenders;

    public IReadOnlyList<EntityId> Raiders => _raiders;

    /// <summary>The raid's rams (wave 5b-1).</summary>
    public IReadOnlyList<EntityId> Rams => _rams;

    /// <summary>One tick of the stand-in raid tactics (and of the active defense, wave 5b-1), then one simulation tick.</summary>
    public void Step()
    {
        GameWorld world = Sim.World!;
        if (_active)
        {
            Defend();
        }

        foreach (Carrier carrier in _carriers)
        {
            if (carrier.Released || !CombatRules.IsAlive(Sim, carrier.Unit))
            {
                continue;
            }

            Position p = Sim.Positions.Get(carrier.Unit);
            if (carrier.Ladder == EntityId.None && Tile(Sim, p.TileX, p.TileY) == carrier.Foot)
            {
                carrier.Ladder = LadderRules.TryPlace(Sim, carrier.Unit, carrier.Wall);
            }

            // Once its ladder stands, the carrier goes for the center: over the ladder or through the gate.
            if (carrier.Ladder != EntityId.None && world.Ladders.TryGet(carrier.Ladder, out Ladder ladder) && ladder.State == LadderState.Up)
            {
                CombatRules.SetOrder(Sim, carrier.Unit, new CombatOrder(CombatOrderKind.Objective, _center, EntityId.None, CombatStance.Aggressive, Sim.Tick));
                carrier.Released = true;
            }
        }

        Sim.Step();
    }

    /// <summary>
    /// Runs until the raid retreats (half of it fallen; with <paramref name="retreat"/> false it fights to the last or until the
    /// gate breaks), the defenders are all down, or <paramref name="limit"/> ticks.
    /// </summary>
    public AssaultOutcome Run(int limit = 12_000, bool retreat = true)
    {
        GameWorld world = Sim.World!;
        long firstBlow = -1;
        long breach = -1;
        int laddersUp = 0;
        for (int i = 0; i < limit; i++)
        {
            Step();
            if (_gate != EntityId.None && world.Durabilities.TryGet(_gate, out Durability d))
            {
                firstBlow = firstBlow < 0 && d.Hp < Fortifications.MaxHp(Sim, _gate) ? Sim.Tick : firstBlow;
                breach = breach < 0 && d.Hp == 0 ? Sim.Tick : breach;
            }

            laddersUp = Math.Max(laddersUp, world.Ladders.Values.ToArray().Count(l => l.State == LadderState.Up));
            bool over = retreat ? Lost(_raiders) * 2 >= _raiders.Count : Lost(_raiders) == _raiders.Count || breach >= 0;
            if (over || (_defenders.Count > 0 && Lost(_defenders) == _defenders.Count))
            {
                break;
            }
        }

        return new AssaultOutcome(Lost(_defenders), _defenders.Count, Lost(_raiders), firstBlow, breach, Sim.Tick, laddersUp);
    }

    private sealed class Carrier
    {
        public EntityId Unit { get; init; }

        public int Wall { get; init; }

        public int Foot { get; init; }

        public EntityId Ladder { get; set; }

        public bool Released { get; set; }
    }

    private int Lost(List<EntityId> fighters) => fighters.Count(f => !CombatRules.IsAlive(Sim, f));

    // Wave 5b-1, the active defense (М4 of 06_siege_research §7.3) as a player gives it: the guards nearest a ram at the gate go out for
    // it once its escort is thinned out (an attack order, the sortie) and back to their posts once it is gone; the gate has a cauldron.
    // Orders are given only when they change.
    private void Defend()
    {
        GameWorld world = Sim.World!;
        int size = world.Size;
        var busy = new HashSet<EntityId>();
        List<EntityId> guards = [.. _defenders.Where(d => CombatRules.IsAlive(Sim, d) && !Sim.Content.Get<Core.Content.UnitDef>(world.Combatants.Get(d).Unit).IsRanged)];
        Building gate = _gate != EntityId.None ? world.Buildings.Get(_gate) : default;
        foreach (EntityId ram in _rams.Where(r => CombatRules.IsAlive(Sim, r)))
        {
            Position at = Sim.Positions.Get(ram);
            int escort = _raiders.Count(r => CombatRules.IsAlive(Sim, r) && Distance(r, at.TileX, at.TileY) <= 3);
            if (_gate == EntityId.None || AgentMovement.Distance(at.TileX, at.TileY, gate.X, gate.Y) > 3 || escort >= 4)
            {
                continue; // a sortie only against a ram its escort has left: an escorted one gets the oil
            }

            foreach (EntityId guard in guards.Where(g => !busy.Contains(g)).OrderBy(g => Distance(g, at.TileX, at.TileY)).ThenBy(g => g.Index).Take(4))
            {
                busy.Add(guard);
                if (!world.CombatOrders.TryGet(guard, out CombatOrder o) || o.Kind != CombatOrderKind.Attack || o.Target != ram)
                {
                    CombatRules.SetOrder(Sim, guard, new CombatOrder(CombatOrderKind.Attack, -1, ram, CombatStance.Aggressive, Sim.Tick, ByPlayer: true));
                }
            }
        }

        foreach (EntityId guard in guards.Where(g => !busy.Contains(g)))
        {
            int post = _posts[guard];
            if (world.CombatOrders.TryGet(guard, out CombatOrder o) && o.Tile != post && o.Kind is CombatOrderKind.Attack or CombatOrderKind.Move or CombatOrderKind.Hold
                && (o.Kind == CombatOrderKind.Attack || o.Tile != post))
            {
                CombatRules.SetOrder(Sim, guard, new CombatOrder(CombatOrderKind.Move, post, EntityId.None, CombatStance.Hold, Sim.Tick, ByPlayer: true));
            }
        }
    }

    private int Distance(EntityId fighter, int x, int y)
    {
        Position p = Sim.Positions.Get(fighter);
        return AgentMovement.Distance(p.TileX, p.TileY, x, y);
    }

    private EntityId Post(EntityId fighter, CombatStance stance)
    {
        Position p = Sim.Positions.Get(fighter);
        Assert.True(CombatRules.SetOrder(Sim, fighter, new CombatOrder(CombatOrderKind.Hold, Tile(Sim, p.TileX, p.TileY), EntityId.None, stance, Sim.Tick)));
        return fighter;
    }
}
