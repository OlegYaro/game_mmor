using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Siege;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>The camp an assault of <see cref="CampAssault"/> storms (07_critic_siege С24: three configurations of the camp).</summary>
internal enum CampConfig
{
    /// <summary>The first level's camp: palisade, wooden gate, no towers, no cauldron; the full garrison.</summary>
    Palisade,

    /// <summary>The war camp's layout: palisade with two towers at the gate and a cauldron over it; the same garrison.</summary>
    Fortified,

    /// <summary>The first level's camp whose war party is out raiding: half the garrison.</summary>
    Away,
}

/// <summary>How the player storms the camp in <see cref="CampAssault"/> (06_siege_research §7.3: campaign_direct, campaign_ladders).</summary>
internal enum AssaultTactic
{
    /// <summary>The ram and every soldier storm the gate (<c>command_breach</c>); the archers cover it.</summary>
    Direct,

    /// <summary>A ladder at the weakest stretch of wall (<c>command_ladder</c>), every soldier up it; the archers cover.</summary>
    Ladders,

    /// <summary>The ram with a few soldiers at the gate, the others up one ladder at the weakest stretch; the archers cover.</summary>
    Combined,
}

/// <summary>What a <see cref="CampAssault"/> came to.</summary>
/// <param name="Won">The camp's garrison fell while the player still had soldiers.</param>
/// <param name="PlayerLost">The player's soldiers and archers killed.</param>
/// <param name="Player">The player's soldiers and archers at the start.</param>
/// <param name="GarrisonLost">The camp's fighters killed.</param>
/// <param name="Garrison">The camp's fighters at the start.</param>
/// <param name="LaddersPlaced">Ladders the player set up.</param>
/// <param name="LaddersClimbed">Of them, the ladders someone of the player got up onto the wall over.</param>
/// <param name="RamReachedGate">The ram struck the gate before it fell (false without a ram).</param>
/// <param name="Ticks">Ticks the assault took.</param>
/// <param name="Pours">Pours of the camp's cauldron.</param>
internal sealed record CampAssaultOutcome(bool Won, int PlayerLost, int Player, int GarrisonLost, int Garrison, int LaddersPlaced, int LaddersClimbed,
    bool RamReachedGate, long Ticks, int Pours)
{
    public int PlayerLostPermille => Player == 0 ? 0 : PlayerLost * 1000 / Player;
}

/// <summary>
/// The player's own assault on an orc camp with the tools of wave 5b-1 (ADR 0028, the anti-calculator М2 of 06_siege_research §7.3
/// in the form of 07_critic_siege С24): the real camp of the 512² test map with a garrison of fixed points, the player's soldiers,
/// archers and (for some tactics) a ram in front of it, the orders a player gives — a storm of the gate, ladders at the weakest
/// stretch, archers covering — and nothing else. The combat stream is shifted by the seed.
/// </summary>
internal sealed class CampAssault
{
    /// <summary>The garrison's raid points of the full camp (the first level's, 8 fighters of 30 points).</summary>
    public const int GarrisonPoints = 240;

    /// <summary>The player's soldiers (unit_guard): with the archers as many fighters as the garrison has (М2: «при равных очках сил»).</summary>
    public const int Guards = 5;

    /// <summary>The player's archers.</summary>
    public const int Archers = 3;

    /// <summary>Combat draws skipped per seed before the assault.</summary>
    private const int DrawsPerSeed = 11;

    private readonly List<EntityId> _player = [];
    private readonly List<EntityId> _garrison;
    private readonly EntityId _ram = EntityId.None;
    private readonly EntityId _gate;

    public CampAssault(CampConfig config, AssaultTactic tactic, int seed)
    {
        (Sim, _, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        Config = config;
        Tactic = tactic;
        GameWorld world = Sim.World!;
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        RaceDef orcs = Sim.Content.Races.First(r => r.Id == "orc");
        int level = config == CampConfig.Fortified ? 1 : 0;
        int points = config == CampConfig.Away ? GarrisonPoints / 2 : GarrisonPoints;
        world.Factions.SettlementsList[index] = camp with { Level = level, Garrison = points };
        Assert.Equal(config == CampConfig.Fortified ? "orc_warcamp" : "orc_camp", orcs.SettlementLevels[level].Id);
        Camp = PlayerRaidTestWorld.Materialize(Sim, camp, 18);
        Xoshiro256StarStar combat = Sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }

        _garrison = PlayerRaidTestWorld.Garrison(Sim, Camp.Id);
        _gate = SettlementMaterializer.BuildingsOf(world, Camp.Id).First(b => Construction.DefOf(Sim.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        Core.Tests.Buildings.BuildingTestWorld.Give(Sim, "wood", 200);
        StockArrows(Sim, 100);

        (int hx, int hy) = TileOf(Sim, world.HeroEntity);
        foreach ((int x, int y) in FreeTiles(Guards + Archers + 1, hx, hy))
        {
            string unit = _player.Count < Guards ? "unit_guard" : _player.Count < Guards + Archers ? "unit_archer" : "orc_ram";
            EntityId spawned = Spawn(Sim, unit, FactionIds.Player, x, y);
            if (unit == "orc_ram")
            {
                _ram = tactic == AssaultTactic.Ladders ? EntityId.None : spawned;
                if (_ram == EntityId.None)
                {
                    Sim.Entities.Destroy(spawned);
                }
            }
            else
            {
                _player.Add(spawned);
            }
        }

        // The hero stays out of the fight but near enough that the camp stays on the map.
        (int bx, int by) = PlayerRaidTestWorld.InFront(Sim, Camp, 34);
        Put(Sim, world.HeroEntity, bx, by);
        Order();
    }

    public Simulation Sim { get; }

    public SettlementRecord Camp { get; }

    public CampConfig Config { get; }

    public AssaultTactic Tactic { get; }

    /// <summary>Runs until the garrison or the player's soldiers are gone, or <paramref name="limit"/> ticks.</summary>
    public CampAssaultOutcome Run(int limit = 6000)
    {
        GameWorld world = Sim.World!;
        var placed = new HashSet<EntityId>();
        var climbed = new HashSet<EntityId>();
        bool struck = false;
        int pours = 0;
        long seen = world.CombatEvents.Count == 0 ? 0 : world.CombatEvents[^1].Sequence;
        long start = Sim.Tick;
        for (int i = 0; i < limit; i++)
        {
            Sim.Step();
            foreach (CombatEvent e in world.CombatEvents)
            {
                if (e.Sequence <= seen)
                {
                    continue;
                }

                seen = e.Sequence;
                pours += e.Kind == CombatEventKind.OilPoured ? 1 : 0;
            }

            ReadOnlySpan<EntityId> ladders = world.Ladders.Entities;
            Ladder[] values = world.Ladders.Values.ToArray();
            for (int k = 0; k < ladders.Length; k++)
            {
                EntityId ladder = ladders[k];
                Ladder value = values[k];
                if (world.Walls.Layer.At(value.WallTile).Side == PathSide.Ai)
                {
                    placed.Add(ladder);
                    if (value.State == LadderState.Up && _player.Any(p => CombatRules.IsAlive(Sim, p) && world.SiegeHooks.RaiseAt(TileIndex(p)) >= 2
                        && AgentMovement.Distance(TileIndex(p) % world.Size, TileIndex(p) / world.Size, value.WallTile % world.Size, value.WallTile / world.Size) <= 1))
                    {
                        climbed.Add(ladder);
                    }
                }
            }

            struck |= _ram != EntityId.None && world.Durabilities.TryGet(_gate, out Durability d) && d.Hp < Fortifications.MaxHp(Sim, _gate) && d.LastDamageTick == Sim.Tick
                && CombatRules.IsAlive(Sim, _ram);
            bool garrisonDown = Taken();
            bool playerDown = _player.All(p => !CombatRules.IsAlive(Sim, p) || IsArcher(p));
            if (garrisonDown || playerDown)
            {
                break;
            }
        }

        int playerLost = _player.Count(p => !CombatRules.IsAlive(Sim, p));
        int garrisonLost = _garrison.Count(g => !CombatRules.IsAlive(Sim, g));
        bool won = Taken();
        return new CampAssaultOutcome(won, playerLost, _player.Count, garrisonLost, _garrison.Count, placed.Count, climbed.Count, struck, Sim.Tick - start, pours);
    }

    // The camp is taken as the game takes it for the plunder (PlunderRules): no melee fighter of the garrison lives, and a soldier of
    // the player stands within the plunder radius of the center.
    private bool Taken()
    {
        GameWorld world = Sim.World!;
        if (_garrison.Any(g => CombatRules.IsAlive(Sim, g) && !IsArcher(g)))
        {
            return false;
        }

        int radius = SettlementMaterializer.TemplateOf(Sim.Content, Camp)!.PlunderRadiusTiles;
        return _player.Any(p => CombatRules.IsAlive(Sim, p) && !IsArcher(p)
            && AgentMovement.Distance(TileIndex(p) % world.Size, TileIndex(p) / world.Size, Camp.X, Camp.Y) <= radius);
    }

    // The archers alone cannot take a camp: the assault is lost once the last soldier falls.
    private bool IsArcher(EntityId p) => Sim.Content.Get<UnitDef>(Sim.World!.Combatants.Get(p).Unit).IsRanged;

    // The orders a player gives for the tactic (see AssaultTactic).
    private void Order()
    {
        GameWorld world = Sim.World!;
        int size = world.Size;
        List<EntityId> guards = _player.Where(p => !IsArcher(p)).ToList();
        List<EntityId> archers = _player.Where(IsArcher).ToList();
        Building gate = world.Buildings.Get(_gate);
        int entry = TileIndex(guards[0]);
        int weak = world.SiegeHooks.WeakestWall(Sim, Camp.Id, entry);
        switch (Tactic)
        {
            case AssaultTactic.Direct:
                Sim.Enqueue(new CommandBreachCommand(new UnitSelection([_ram, .. guards]), _gate));
                Cover(archers, (gate.Y * size) + gate.X);
                break;
            case AssaultTactic.Ladders:
                Sim.Enqueue(new CommandLadderCommand(new UnitSelection(guards), weak));
                Cover(archers, weak);
                break;
            default:
                Sim.Enqueue(new CommandBreachCommand(new UnitSelection([_ram, .. guards.Take(2)]), _gate));
                Sim.Enqueue(new CommandLadderCommand(new UnitSelection(guards.Skip(2)), weak));
                Cover(archers, weak);
                break;
        }
    }

    // The archers stand out in front of the target tile, within their reach of the wall.
    private void Cover(List<EntityId> archers, int target)
    {
        GameWorld world = Sim.World!;
        int size = world.Size;
        int foot = LadderRules.FootTileOf(Sim, target);
        int from = foot >= 0 ? foot : target;
        int dx = Math.Sign((from % size) - Camp.X);
        int dy = Math.Sign((from / size) - Camp.Y);
        (int x, int y) = PassableNear(Sim, (from % size) + (dx * 5), (from / size) + (dy * 5));
        Sim.Enqueue(new CommandMoveCommand(new UnitSelection(archers), x, y));
    }

    private List<(int X, int Y)> FreeTiles(int count, int hx, int hy)
    {
        GameWorld world = Sim.World!;
        var found = new List<(int X, int Y)>();
        for (int r = 1; r < 12 && found.Count < count; r++)
        {
            for (int y = hy - r; y <= hy + r && found.Count < count; y++)
            {
                for (int x = hx - r; x <= hx + r && found.Count < count; x++)
                {
                    if (Math.Max(Math.Abs(x - hx), Math.Abs(y - hy)) == r && world.Pathfinder.Grid.Contains(x, y) && world.Pathfinder.Grid.IsPassable(x, y)
                        && world.SiegeHooks.RaiseAt((y * world.Size) + x) == 0 && world.PathfinderFor(PathSide.Player).IsReachable(hx, hy, x, y))
                    {
                        found.Add((x, y));
                    }
                }
            }
        }

        Assert.Equal(count, found.Count);
        return found;
    }

    private int TileIndex(EntityId entity)
    {
        (int x, int y) = CombatTestWorld.TileOf(Sim, entity);
        return (y * Sim.World!.Size) + x;
    }
}
