using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Siege;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// The sights of the assault both ways (wave 5b-1, ADR 0028; 06_siege_research §5.2): the cauldron over every gate that has one (its
/// steam curling; faint while it is still fitted), the oil splashing in front of the gate when it pours, a stone falling from the wall
/// onto the climber, and the ladder a soldier carries on his shoulder to the enemy wall. Decoration over Core's state and events:
/// nothing here changes the game, and the timing is the drawing's own.
/// </summary>
public partial class SiegeLayer : Node2D
{
    /// <summary>Pixels the cauldron sits above the gate's ground (on the lintel).</summary>
    public const float CauldronRise = 24f;

    /// <summary>Pixels above the feet the carried ladder rests (the shoulder).</summary>
    public const float ShoulderRise = 11f;

    /// <summary>Pixels the stone falls from (the wall top above the ladder's foot).</summary>
    public const float StoneDrop = 22f;

    /// <summary>Seconds a stone takes to fall.</summary>
    public const double StoneSeconds = 0.28;

    /// <summary>Most splashes and stones on the screen at once (the pool's bound).</summary>
    public const int MaxEffects = 24;

    private readonly Dictionary<EntityId, Sprite2D> _cauldrons = [];
    private readonly Dictionary<EntityId, Sprite2D> _carried = [];
    private readonly List<Effect> _effects = [];
    private readonly HashSet<EntityId> _stale = [];
    private Simulation? _sim;
    private WorldArt? _art;
    private Texture2D? _atlas;
    private AtlasCell? _cauldron;
    private AtlasCell? _splash;
    private AtlasCell? _stone;
    private readonly Dictionary<string, AtlasCell> _ladderCells = [];
    private long _lastCombat;
    private double _clock;

    /// <summary>Where a fighter's feet are drawn now (the layers glide between ticks), or null; set by the game root.</summary>
    public Func<EntityId, Vector2?>? DrawnFeet { get; set; }

    /// <summary>Cauldrons drawn now (one per gate that has one).</summary>
    public int CauldronCount => _cauldrons.Count;

    /// <summary>Ladders carried on a shoulder drawn now.</summary>
    public int CarriedCount => _carried.Count;

    /// <summary>Oil splashes and falling stones on the screen now.</summary>
    public int EffectCount => _effects.Count;

    /// <summary>True while the layer follows a simulation.</summary>
    public bool IsBound => _sim is not null;

    /// <summary>The sprite of the cauldron over <paramref name="gate"/>, or null.</summary>
    public Sprite2D? CauldronSpriteOf(EntityId gate) => _cauldrons.TryGetValue(gate, out Sprite2D? sprite) ? sprite : null;

    /// <summary>Starts showing the siege of <paramref name="simulation"/>; replaces any earlier binding.</summary>
    public void Bind(Simulation simulation, WorldArt art)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(art);
        Unbind();
        if (!art.Table.TryGet(ArtIds.Cauldron, out AtlasCell cauldron) || CellAnimation.LoadAtlas(art.Table, cauldron.Atlas) is not { } atlas)
        {
            GD.PushError($"SiegeLayer: the '{ArtIds.Cauldron}' cell is missing; the siege works are not drawn.");
            return;
        }

        _sim = simulation;
        _art = art;
        _atlas = atlas;
        _cauldron = cauldron;
        _splash = art.Table.TryGet(ArtIds.OilSplash, out AtlasCell splash) ? splash : null;
        _stone = art.Table.TryGet(ArtIds.Stone, out AtlasCell stone) ? stone : null;
        foreach (string dir in CellAnimation.FacingSuffixes)
        {
            if (art.Table.TryGet(ArtIds.CarriedLadder + dir, out AtlasCell cell))
            {
                _ladderCells[dir] = cell;
            }
        }

        _lastCombat = simulation.World?.LastCombatEventSequence ?? 0;
    }

    /// <summary>Removes every sprite and forgets the simulation.</summary>
    public void Unbind()
    {
        foreach (Sprite2D sprite in _cauldrons.Values.Concat(_carried.Values).Concat(_effects.Select(e => e.Sprite)))
        {
            if (IsInstanceValid(sprite))
            {
                sprite.QueueFree();
            }
        }

        _cauldrons.Clear();
        _carried.Clear();
        _effects.Clear();
        _ladderCells.Clear();
        _sim = null;
        _art = null;
        _atlas = null;
    }

    public override void _Process(double delta)
    {
        if (_sim?.World is not { } world || _art is null || _atlas is null)
        {
            return;
        }

        _clock += delta;
        UpdateCauldrons(world);
        UpdateCarried(world);
        ReadEvents(world);
        UpdateEffects(delta);
    }

    // One sprite per gate with a cauldron, on its lintel, steaming; faint while it is fitted.
    private void UpdateCauldrons(GameWorld world)
    {
        _stale.Clear();
        _stale.UnionWith(_cauldrons.Keys);
        foreach (CauldronRecord c in world.Combat.Cauldrons)
        {
            if (!world.Buildings.TryGet(c.Gate, out Building gate) || world.Fog.GetState(gate.X, gate.Y) == Core.Fog.FogState.Unknown)
            {
                continue;
            }

            _stale.Remove(c.Gate);
            if (!_cauldrons.TryGetValue(c.Gate, out Sprite2D? sprite))
            {
                sprite = NewSprite("Cauldron");
                _cauldrons[c.Gate] = sprite;
            }

            (int width, int height) = Construction.FootprintOf(Construction.DefOf(_sim!.Content, gate), gate.Rotation);
            Vector2 middle = BuildingGeometry.TileTop(_art!, world, gate.X + ((width - 1) / 2), gate.Y + ((height - 1) / 2));
            Place(sprite, _cauldron!, CellAnimation.FrameAt(_cauldron!, _clock), middle + new Vector2(width > height ? 8 : 0, -CauldronRise));
            sprite.Modulate = _sim.Tick >= c.ReadyTick ? Colors.White : new Color(1, 1, 1, 0.45f);
        }

        Drop(_cauldrons, _stale);
    }

    // A ladder on the shoulder of every fighter on its way to set one up (a ladder order whose wall has none yet, walking).
    private void UpdateCarried(GameWorld world)
    {
        _stale.Clear();
        _stale.UnionWith(_carried.Keys);
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        ReadOnlySpan<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (orders[i].Kind != CombatOrderKind.Ladder || LadderOrders.LadderAt(world, orders[i].Tile) != EntityId.None
                || !world.Movers.TryGet(owners[i], out Core.Heroes.Mover mover) || !mover.IsMoving || DrawnFeet?.Invoke(owners[i]) is not { } feet
                || !world.Combatants.TryGet(owners[i], out Combatant c) || _sim!.Content.Get<Core.Content.UnitDef>(c.Unit) is not { PlacesLadders: true })
            {
                continue;
            }

            string dir = Direction(world, owners[i], orders[i].Tile);
            if (!_ladderCells.TryGetValue(dir, out AtlasCell? cell))
            {
                continue;
            }

            _stale.Remove(owners[i]);
            if (!_carried.TryGetValue(owners[i], out Sprite2D? sprite))
            {
                sprite = NewSprite("CarriedLadder");
                _carried[owners[i]] = sprite;
            }

            Place(sprite, cell, 0, feet + new Vector2(0, -ShoulderRise));
            sprite.ZIndex = 1;
        }

        Drop(_carried, _stale);
    }

    // A pour splashes on the middle tiles in front of the gate; a stone falls onto the ladder's foot.
    private void ReadEvents(GameWorld world)
    {
        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence <= _lastCombat || _effects.Count >= MaxEffects)
            {
                continue;
            }

            if (e.Kind == CombatEventKind.OilPoured && _splash is not null && e.X >= 0)
            {
                foreach ((int dx, int dy) in new[] { (0, 0), (1, 0), (0, 1), (-1, 0) })
                {
                    Vector2 at = BuildingGeometry.TileTop(_art!, world, Math.Clamp(e.X + dx, 0, world.Size - 1), Math.Clamp(e.Y + dy, 0, world.Size - 1));
                    _effects.Add(new Effect(NewSprite("OilSplash"), _splash, at, at, CellAnimation.LoopSeconds(_splash)));
                }
            }
            else if (e.Kind == CombatEventKind.StoneThrown && _stone is not null && e.X >= 0)
            {
                Vector2 foot = BuildingGeometry.TileTop(_art!, world, e.X, e.Y);
                _effects.Add(new Effect(NewSprite("Stone"), _stone, foot + new Vector2(0, -StoneDrop), foot + new Vector2(0, -6), StoneSeconds));
            }
        }

        _lastCombat = world.LastCombatEventSequence;
    }

    private void UpdateEffects(double delta)
    {
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            Effect e = _effects[i];
            e.Age += delta;
            if (e.Age >= e.Seconds)
            {
                e.Sprite.QueueFree();
                _effects.RemoveAt(i);
                continue;
            }

            float t = (float)(e.Age / e.Seconds);
            int frame = e.Cell.Frames > 1 ? Math.Min(e.Cell.Frames - 1, (int)(t * e.Cell.Frames)) : 0;
            Place(e.Sprite, e.Cell, frame, e.From.Lerp(e.To, t * t));
        }
    }

    // The way the carrier walks on screen, towards the wall: the facing suffix of the ladder cell.
    private string Direction(GameWorld world, EntityId fighter, int wallTile)
    {
        Core.Entities.Position p = _sim!.Positions.TryGet(fighter, out Core.Entities.Position at) ? at : default;
        int dx = (wallTile % world.Size) - p.TileX;
        int dy = (wallTile / world.Size) - p.TileY;
        return Math.Abs(dx) >= Math.Abs(dy) ? (dx >= 0 ? "se" : "nw") : (dy >= 0 ? "sw" : "ne");
    }

    private Sprite2D NewSprite(string name)
    {
        var sprite = new Sprite2D
        {
            Name = name,
            Texture = _atlas,
            Centered = false,
            RegionEnabled = true,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        AddChild(sprite);
        return sprite;
    }

    private static void Place(Sprite2D sprite, AtlasCell cell, int frame, Vector2 at)
    {
        sprite.RegionRect = CellAnimation.FrameRegion(cell, frame);
        sprite.Position = at;
        sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
        sprite.Visible = true;
    }

    private static void Drop(Dictionary<EntityId, Sprite2D> sprites, HashSet<EntityId> stale)
    {
        foreach (EntityId id in stale)
        {
            if (IsInstanceValid(sprites[id]))
            {
                sprites[id].QueueFree();
            }

            sprites.Remove(id);
        }
    }

    private sealed class Effect(Sprite2D sprite, AtlasCell cell, Vector2 from, Vector2 to, double seconds)
    {
        public Sprite2D Sprite { get; } = sprite;

        public AtlasCell Cell { get; } = cell;

        public Vector2 From { get; } = from;

        public Vector2 To { get; } = to;

        public double Seconds { get; } = seconds;

        public double Age { get; set; }
    }

    /// <summary>The art ids the layer draws (ArtGen's <c>SiegeArt</c> cells in the objects atlas).</summary>
    public static class ArtIds
    {
        public const string Cauldron = "gate_cauldron";
        public const string OilSplash = "oil_splash";
        public const string Stone = "siege_stone";
        public const string CarriedLadder = "ladder_carried_";
    }
}
