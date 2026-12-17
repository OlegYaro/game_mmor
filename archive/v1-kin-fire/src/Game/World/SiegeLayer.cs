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
/// nothing here changes the game, and the timing is the drawing's own. Iteration 2 (Б3, 03_combat_design §2.3): a blow on a gate or
/// a wall (a ram's, a catapult stone's, read from Core's channel of hits <see cref="CombatFeed"/>) throws dust and debris there.
/// </summary>
public partial class SiegeLayer : Node2D
{
    /// <summary>Bits of debris a blow on a building throws.</summary>
    public const int DebrisParticles = 10;

    /// <summary>Most debris bursts on the screen at once (the pool's bound).</summary>
    public const int MaxDebris = 6;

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
    private readonly CombatHit[] _hits = new CombatHit[64];
    private readonly List<CpuParticles2D> _debris = [];
    private readonly List<Callout> _callouts = [];

    // VIS-05: the big words are drawn at this scale of the world popup's font, this far above the place, and drift up this much.
    private const float CalloutScale = 1.1f;
    private const float CalloutRise = 30f;
    private const float CalloutDrift = 10f;

    private static Color CalloutBad => Ui.Kit.Tok.HudBad;

    private static Color CalloutGood => Ui.Kit.Tok.AccentGoldLight;
    private int _nextDebris;
    private long _lastCombat;
    private long _lastSeq;
    private double _clock;

    /// <summary>Debris bursts started since binding (blows on gates and walls; smoke tests).</summary>
    public int DebrisStarted { get; private set; }

    /// <summary>Camera shakes from blows on buildings since binding (VIS-04; smoke tests).</summary>
    public int ShakesStarted { get; private set; }

    /// <summary>Big words over a battle's turns shown since binding (VIS-05; smoke tests).</summary>
    public int CalloutsShown { get; private set; }

    /// <summary>The newest big word, or empty.</summary>
    public string LastCallout { get; private set; } = string.Empty;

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
        _lastSeq = simulation.CombatFeed.LastSeq;
        DebrisStarted = 0;
        ShakesStarted = 0;
        CalloutsShown = 0;
        LastCallout = string.Empty;
        BindWorks(art);
        BindAim(art);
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

        foreach (CpuParticles2D debris in _debris)
        {
            debris.QueueFree();
        }

        _debris.Clear();
        foreach (Callout callout in _callouts)
        {
            callout.Label.QueueFree();
        }

        _callouts.Clear();
        UnbindCollapses();
        UnbindWorks();
        UnbindAim();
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
        ReadHits(world);
        UpdateEffects(delta);
        UpdateCallouts(delta);
        ProcessWorks(world);
        UpdateCollapses(world, delta);
    }

    // The blows on buildings since the last one seen: dust and debris at the struck gate or wall (one burst per building and read), and
    // the camera shakes by the strongest blow seen on the screen (VIS-04, HitShake; none with the cinema off, like the cinema's shake).
    private void ReadHits(GameWorld world)
    {
        CombatFeed feed = _sim!.CombatFeed;
        EntityId last = EntityId.None;
        float shake = 0f;
        while (feed.LastSeq > _lastSeq)
        {
            int count = feed.ReadSince(_lastSeq, _hits);
            if (count == 0)
            {
                _lastSeq = feed.LastSeq;
                break;
            }

            for (int i = 0; i < count; i++)
            {
                CombatHit hit = _hits[i];
                if (hit.Building != EntityId.None && hit.Building != last && hit.Kind is HitKind.Ram or HitKind.Stone or HitKind.Bolt
                    && world.Buildings.TryGet(hit.Building, out Building building))
                {
                    last = hit.Building;
                    (int width, int height) = Construction.FootprintOf(Construction.DefOf(_sim.Content, building), building.Rotation);
                    Vector2 at = BuildingGeometry.TileTop(_art!, world, building.X + ((width - 1) / 2), building.Y + ((height - 1) / 2)) + new Vector2(0, -8);
                    Debris(at);
                    if (OnScreen(at))
                    {
                        shake = HitShake.Strongest(shake, hit.Kind, hit.Damage);
                    }
                }
            }

            _lastSeq = _hits[count - 1].Seq;
        }

        if (shake > 0f && Game.Sim.UserSettings.Cinema != Game.Cinema.CinemaLevel.Off && GetViewport()?.GetCamera2D() is WorldCamera camera)
        {
            camera.AddTrauma(shake);
            ShakesStarted++;
        }
    }

    // True when the layer's point `at` is on the screen or near its edge.
    private bool OnScreen(Vector2 at) => GetViewportRect().Grow(HitShake.ScreenMargin).HasPoint(GetGlobalTransformWithCanvas() * at);

    private void Debris(Vector2 at)
    {
        CpuParticles2D burst;
        if (_debris.Count < MaxDebris)
        {
            burst = new CpuParticles2D
            {
                Name = "Debris", ZIndex = 40, Emitting = false, OneShot = true, Amount = DebrisParticles, Lifetime = 0.6, Explosiveness = 0.9f,
                Direction = new Vector2(0, -1), Spread = 75f, InitialVelocityMin = 18f, InitialVelocityMax = 40f, Gravity = new Vector2(0, 80f),
                ScaleAmountMin = 1f, ScaleAmountMax = 3f, Color = new Color(0.6f, 0.52f, 0.42f, 0.85f),
            };
            AddChild(burst);
            _debris.Add(burst);
        }
        else
        {
            burst = _debris[_nextDebris];
            _nextDebris = (_nextDebris + 1) % MaxDebris;
        }

        burst.Position = at;
        burst.Restart();
        burst.Emitting = true;
        DebrisStarted++;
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
            if (e.Sequence <= _lastCombat)
            {
                continue;
            }

            if (BattleCallouts.Of(e, _sim!.Content) is { } callout && world.Fog.GetState(callout.X, callout.Y) != Core.Fog.FogState.Unknown)
            {
                ShowCallout(world, callout);
            }

            // Q16 (VIS-24): the broken gate or the breached wall or tower falls as a picture.
            if (CollapseFx.Falls(e.Kind))
            {
                StartCollapse(world, e);
            }

            if (_effects.Count >= MaxEffects)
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

    // VIS-05: a big word over the place (BattleCallouts), from a small pool of labels drawn above the fog; the oldest gives way.
    private void ShowCallout(GameWorld world, BattleCallout callout)
    {
        Callout slot;
        if (_callouts.Count < BattleCallouts.MaxShown)
        {
            var label = new Label
            {
                Name = "Callout",
                Visible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Theme = Ui.UiTheme.Hud,
                ThemeTypeVariation = Ui.UiTheme.WorldPopupText,
                ZIndex = Ui.FloatingText.ZLayer,
                ZAsRelative = false,
            };
            AddChild(label);
            slot = new Callout(label);
            _callouts.Add(slot);
        }
        else
        {
            slot = _callouts.OrderByDescending(c => c.Label.Visible ? c.Age : double.MaxValue).First();
        }

        slot.Label.Text = Tr(callout.Key);
        slot.Label.Size = Vector2.Zero;
        slot.Label.Modulate = callout.Bad ? CalloutBad : CalloutGood;
        slot.At = BuildingGeometry.TileTop(_art!, world, Math.Clamp(callout.X, 0, world.Size - 1), Math.Clamp(callout.Y, 0, world.Size - 1));
        slot.Age = 0;
        slot.Label.Visible = true;
        CalloutsShown++;
        LastCallout = slot.Label.Text;
    }

    // The words rise a little, swell in at the start and fade at the end.
    private void UpdateCallouts(double delta)
    {
        foreach (Callout c in _callouts)
        {
            if (!c.Label.Visible)
            {
                continue;
            }

            c.Age += delta;
            if (c.Age >= BattleCallouts.LifeSeconds)
            {
                c.Label.Visible = false;
                continue;
            }

            float t = (float)(c.Age / BattleCallouts.LifeSeconds);
            float scale = CalloutScale * (t < 0.1f ? 0.7f + (3f * t) : 1f);
            c.Label.Scale = new Vector2(scale, scale);
            Vector2 size = c.Label.Size * scale;
            c.Label.Position = c.At + new Vector2(-size.X / 2, -CalloutRise - size.Y - (CalloutDrift * t));
            Color tint = c.Label.Modulate;
            c.Label.Modulate = tint with { A = t < 0.7f ? 1f : 1f - ((t - 0.7f) / 0.3f) };
        }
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

    // One big word of the pool: its label, the place it stands over and its age in seconds.
    private sealed class Callout(Label label)
    {
        public Label Label { get; } = label;

        public Vector2 At { get; set; }

        public double Age { get; set; }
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
