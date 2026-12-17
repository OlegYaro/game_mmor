using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Geometry;
using Core.Siege;
using Core.Siege.Engines;
using Core.Sim;
using Game.Battle;
using Game.Gameplay;
using Godot;

namespace Game.World;

/// <summary>
/// Step 4, wave 4.16 (VIS-23, «Осада на виду»): what the player's siege engine under the cursor will do, drawn on the ground. A dashed arc to
/// the place its shot goes, the square the shot hits around that place (green above 60 % of shots landing, yellow above 30 %, red below or out
/// of reach; the numbers are in <c>data/ui/battle.json</c>), the rings of its least and greatest reach, the hit chance in words; the red zone
/// of every hostile ballista on the ground; and, at a close enough zoom out, the strength bar of the wall, tower or gate under the cursor.
/// Everything is read from Core (<see cref="EngineRules.Reach"/>, <see cref="EngineRules.Spread"/>, <see cref="EngineRules.HitChance"/>,
/// <see cref="EngineRules.AimOf"/>) and drawn; nothing here changes the game.
/// </summary>
public partial class EngineAimOverlay : Node2D
{
    /// <summary>World pixels the arc's end points are lifted off the ground (the engine's arm, the stone's landing).</summary>
    public const float ArmRise = 12f;

    /// <summary>Share of the screen length of the flight the arc of a stone rises by; a bolt flies flatter.</summary>
    public const float StoneArcShare = 0.35f;

    /// <summary>Share of the screen length of the flight the arc of a bolt rises by.</summary>
    public const float BoltArcShare = 0.1f;

    /// <summary>Highest an arc rises, in world pixels.</summary>
    public const float ArcCap = 90f;

    /// <summary>Segments the arc is cut into (every other one is drawn: the dashes).</summary>
    public const int ArcSegments = 28;

    /// <summary>The size of the words over the aim and the bar, against the world popup's own (they are drawn at the same size on every zoom).</summary>
    public const float LabelScale = 1.35f;

    /// <summary>Most hostile ballista zones drawn (the pool's bound).</summary>
    public const int MaxZones = 8;

    private static readonly string[] Shooters = ["ballista", "catapult", "trebuchet"];

    private Simulation? _sim;
    private WorldArt? _art;
    private Label _aimLabel = null!;
    private Label _barLabel = null!;
    private EntityId _hover = EntityId.None;
    private EntityId _wall = EntityId.None;
    private readonly List<EntityId> _zones = [];
    private float _zoom = 1f;

    /// <summary>An engine to show as if the cursor were on it (screenshots and smoke tests); <see cref="EntityId.None"/> for the cursor's own.</summary>
    public EntityId ForcedEngine { get; set; } = EntityId.None;

    /// <summary>A wall, tower or gate to show the strength bar of as if the cursor were on it; <see cref="EntityId.None"/> for the cursor's own.</summary>
    public EntityId ForcedWall { get; set; } = EntityId.None;

    /// <summary>The engine whose aim is drawn now, or <see cref="EntityId.None"/>.</summary>
    public EntityId Hovered => _hover;

    /// <summary>The wall, tower or gate whose strength bar is drawn now, or <see cref="EntityId.None"/>.</summary>
    public EntityId BarOf => _wall;

    /// <summary>Hostile ballistas whose red zone is drawn now.</summary>
    public int ZoneCount => _zones.Count;

    /// <summary>The quality of the aim drawn now (smoke tests and screenshots).</summary>
    public AimQuality? Quality { get; private set; }

    /// <summary>The hit chance shown now, in thousandths, or -1.</summary>
    public int HitPermille { get; private set; } = -1;

    /// <summary>Follows <paramref name="simulation"/>; replaces any earlier binding.</summary>
    public void Bind(Simulation simulation, WorldArt art)
    {
        _sim = simulation;
        _art = art;
    }

    /// <summary>Forgets the simulation and clears the drawing.</summary>
    public void Unbind()
    {
        _sim = null;
        _art = null;
        Clear();
    }

    public override void _Ready()
    {
        _aimLabel = NewLabel("AimLabel");
        _barLabel = NewLabel("BarLabel");
        ZIndex = 44;
    }

    public override void _Process(double delta)
    {
        if (_sim?.World is not { } world || _art is null)
        {
            return;
        }

        _zoom = Math.Max(0.05f, GetViewport().GetCamera2D()?.Zoom.X ?? 1f);
        bool overGui = ForcedEngine == EntityId.None && ForcedWall == EntityId.None && GetViewport().GuiGetHoveredControl() is not null;
        int cx = -1;
        int cy = -1;
        bool picked = !overGui && WorldPicker.TryPickStandTileAt(world, _art, GetGlobalMousePosition(), out cx, out cy);
        _hover = ForcedEngine != EntityId.None ? ForcedEngine : picked ? EngineNear(world, cx, cy) : EntityId.None;
        _wall = ForcedWall != EntityId.None ? ForcedWall : picked && _hover == EntityId.None ? DurableAt(world, cx, cy) : EntityId.None;
        FindZones(world);
        QueueRedraw();
        UpdateLabels(world);
    }

    public override void _Draw()
    {
        if (_sim?.World is not { } world || _art is null)
        {
            return;
        }

        foreach (EntityId zone in _zones)
        {
            DrawZone(world, zone);
        }

        Quality = null;
        HitPermille = -1;
        if (_hover != EntityId.None)
        {
            DrawAim(world, _hover);
        }

        if (_wall != EntityId.None)
        {
            DrawWallBar(world, _wall);
        }
    }

    private void Clear()
    {
        _hover = EntityId.None;
        _wall = EntityId.None;
        _zones.Clear();
        Quality = null;
        HitPermille = -1;
        if (IsInsideTree())
        {
            _aimLabel.Visible = false;
            _barLabel.Visible = false;
            QueueRedraw();
        }
    }

    private Label NewLabel(string name)
    {
        var label = new Label
        {
            Name = name,
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = Ui.UiTheme.Hud,
            ThemeTypeVariation = Ui.UiTheme.WorldPopupText,
            ZIndex = Ui.FloatingText.ZLayer,
            ZAsRelative = false,
        };
        AddChild(label);
        return label;
    }

    // The player's shooting engine within a tile of (x, y), the nearest first (ties: entity order).
    private EntityId EngineNear(GameWorld world, int x, int y)
    {
        EntityId best = EntityId.None;
        int bestDistance = int.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Faction != FactionIds.Player || values[i].Hp <= 0 || !IsShooter(values[i].Unit) || !_sim!.Positions.TryGet(owners[i], out Position at))
            {
                continue;
            }

            int distance = Math.Max(Math.Abs(x - at.TileX), Math.Abs(y - at.TileY));
            if (distance <= 1 && distance < bestDistance)
            {
                (best, bestDistance) = (owners[i], distance);
            }
        }

        return best;
    }

    private bool IsShooter(Core.Content.DefId unit) => _sim!.Content.Get(unit) is Core.Content.UnitDef { Engine: { } kind } && Shooters.Contains(kind);

    // A wall, tower or gate with health on the tile.
    private static EntityId DurableAt(GameWorld world, int x, int y)
    {
        if (x < 0 || y < 0 || x >= world.Size || y >= world.Size)
        {
            return EntityId.None;
        }

        EntityId id = world.Tiles.GetOccupant(x, y);
        return id != EntityId.None && world.Durabilities.Has(id) ? id : EntityId.None;
    }

    private void FindZones(GameWorld world)
    {
        _zones.Clear();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length && _zones.Count < MaxZones; i++)
        {
            if (values[i].Faction != FactionIds.Player && values[i].Hp > 0 && FactionRules.IsHostile(_sim!, FactionIds.Player, values[i].Faction)
                && _sim!.Content.Get(values[i].Unit) is Core.Content.UnitDef { Engine: "ballista" } && _sim.Positions.TryGet(owners[i], out _))
            {
                _zones.Add(owners[i]);
            }
        }
    }

    // The ground point of tile coordinates (u, v), lifted by the engine's tile height (the reach squares are drawn flat at that height).
    private static Vector2 Iso(float u, float v, float lift) =>
        new((IsoProjection.HalfWidth * (u - v)) + IsoProjection.HalfWidth, (IsoProjection.HalfHeight * (u + v)) + IsoProjection.HalfHeight - lift);

    private Vector2[] Square(int x, int y, int radius, float lift)
    {
        (float U, float V)[] corners = AimView.SquareCorners(x, y, radius);
        var points = new Vector2[corners.Length + 1];
        for (int i = 0; i < corners.Length; i++)
        {
            points[i] = Iso(corners[i].U, corners[i].V, lift);
        }

        points[^1] = points[0];
        return points;
    }

    private float Lift(GameWorld world, int x, int y) => IsoProjection.HeightStep * BuildingGeometry.VisualHeightAt(_art!, world, x, y);

    private Color ColorOf(AimQuality quality) => quality switch
    {
        AimQuality.Green => Ui.Kit.Tok.HudGood,
        AimQuality.Yellow => Ui.Kit.Tok.HudWarn,
        _ => Ui.Kit.Tok.HudBad,
    };

    // The red ground a hostile ballista reaches: the square of its reach, a faint fill and a firm edge.
    private void DrawZone(GameWorld world, EntityId zone)
    {
        if (!_sim!.Positions.TryGet(zone, out Position at) || _sim.Content.Get(world.Combatants.Get(zone).Unit) is not Core.Content.UnitDef unit)
        {
            return;
        }

        Vector2[] square = Square(at.TileX, at.TileY, EngineRules.Reach(unit).Max, Lift(world, at.TileX, at.TileY));
        Color red = Ui.Kit.Tok.HudBad;
        DrawColoredPolygon(square[..4], red with { A = 0.2f });
        DrawPolyline(square, Colors.Black with { A = 0.6f }, 6f / _zoom);
        DrawPolyline(square, red with { A = 0.95f }, 3.5f / _zoom);
    }

    private void DrawAim(GameWorld world, EntityId engine)
    {
        BattleViewFile view = GameRoot.BattleView;
        if (!_sim!.Positions.TryGet(engine, out Position at) || !world.Combatants.TryGet(engine, out Combatant c)
            || _sim.Content.Get(c.Unit) is not Core.Content.UnitDef unit)
        {
            return;
        }

        float lift = Lift(world, at.TileX, at.TileY);
        EngineReach reach = EngineRules.Reach(unit);
        float line = 3f / _zoom;
        Vector2[] outer = Square(at.TileX, at.TileY, reach.Max, lift);
        DrawPolyline(outer, Colors.Black with { A = 0.55f }, line * 2f);
        DrawPolyline(outer, Colors.White with { A = 0.95f }, line);
        if (reach.Min > 0)
        {
            Vector2[] inner = Square(at.TileX, at.TileY, reach.Min, lift);
            DrawPolyline(inner, Colors.Black with { A = 0.55f }, line * 2f);
            DrawPolyline(inner, Ui.Kit.Tok.HudWarn, line);
        }

        if (EngineRules.AimOf(_sim, engine) is not { } aim)
        {
            return;
        }

        int hit = EngineRules.HitChance(_sim, engine, aim.Target);
        AimQuality quality = AimView.QualityOf(hit, view.AimGreenAbovePermille, view.AimYellowAbovePermille);
        Color color = ColorOf(quality);
        Quality = quality;
        HitPermille = hit;
        int ax = aim.Tile % world.Size;
        int ay = aim.Tile / world.Size;
        float aimLift = Lift(world, ax, ay);
        Vector2[] spread = Square(ax, ay, EngineRules.Spread(unit), aimLift);
        DrawColoredPolygon(spread[..4], color with { A = 0.35f });
        DrawPolyline(spread, Colors.Black with { A = 0.6f }, line * 2.5f);
        DrawPolyline(spread, color, line * 1.5f);

        Vector2 from = BuildingGeometry.TileTop(_art!, world, at.TileX, at.TileY) + new Vector2(0, -ArmRise);
        Vector2 to = BuildingGeometry.TileTop(_art!, world, ax, ay) + new Vector2(0, -ArmRise * 0.5f);
        float share = unit.Engine == "ballista" ? BoltArcShare : StoneArcShare;
        (float X, float Y)[] arc = AimView.Arc(from.X, from.Y, to.X, to.Y, AimView.RiseOf(from.DistanceTo(to), share, ArcCap), ArcSegments);
        for (int i = 0; i + 1 < arc.Length; i += 2)
        {
            DrawLine(new Vector2(arc[i].X, arc[i].Y), new Vector2(arc[i + 1].X, arc[i + 1].Y), Colors.Black with { A = 0.6f }, line * 2.8f);
        }

        for (int i = 0; i + 1 < arc.Length; i += 2)
        {
            DrawLine(new Vector2(arc[i].X, arc[i].Y), new Vector2(arc[i + 1].X, arc[i + 1].Y), color, line * 1.6f);
        }
    }

    private void DrawWallBar(GameWorld world, EntityId wall)
    {
        BattleViewFile view = GameRoot.BattleView;
        if (!AimView.WallBarShown(_zoom, view.WallBarMaxZoom) || !world.Durabilities.TryGet(wall, out Durability d) || !world.Buildings.TryGet(wall, out Building b))
        {
            return;
        }

        int max = Math.Max(1, Fortifications.MaxHp(_sim!, wall));
        float share = Math.Clamp((float)d.Hp / max, 0f, 1f);
        Vector2 top = BuildingGeometry.TileTop(_art!, world, b.X, b.Y) + new Vector2(0, -(WorldPicker.StandLift(world, _art!, b.X, b.Y) + 26f));
        float width = 72f / _zoom;
        float height = 9f / _zoom;
        var back = new Rect2(top + new Vector2(-width / 2f, 0), new Vector2(width, height));
        DrawRect(back.Grow(1f / _zoom), Colors.Black with { A = 0.85f });
        DrawRect(back, Ui.Kit.Tok.SurfaceRaised);
        Color fill = share > 0.6f ? Ui.Kit.Tok.HudGood : share > 0.3f ? Ui.Kit.Tok.HudWarn : Ui.Kit.Tok.HudBad;
        DrawRect(new Rect2(back.Position, new Vector2(width * share, height)), fill);
    }

    private void UpdateLabels(GameWorld world)
    {
        BattleViewFile view = GameRoot.BattleView;
        _aimLabel.Visible = false;
        _barLabel.Visible = false;
        if (_hover != EntityId.None && Quality is { } && _sim!.Positions.TryGet(_hover, out Position at) && world.Combatants.TryGet(_hover, out Combatant c)
            && _sim.Content.Get(c.Unit) is Core.Content.UnitDef unit && EngineRules.AimOf(_sim, _hover) is { } aim)
        {
            int hit = HitPermille;
            EngineReach reach = EngineRules.Reach(unit);
            string text = reach.StateAt(aim.Distance) switch
            {
                EngineReachState.TooClose => string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.aim.too_close"), reach.Min),
                EngineReachState.TooFar => string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.aim.too_far"), reach.Max),
                _ => string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.aim.hit"), hit / 10),
            };
            PlaceLabel(_aimLabel, text, ColorOf(AimView.QualityOf(hit, view.AimGreenAbovePermille, view.AimYellowAbovePermille)),
                BuildingGeometry.TileTop(_art!, world, aim.Tile % world.Size, aim.Tile / world.Size) + new Vector2(0, -52f / _zoom));
        }

        if (_wall != EntityId.None && AimView.WallBarShown(_zoom, view.WallBarMaxZoom) && world.Durabilities.TryGet(_wall, out Durability d) && world.Buildings.TryGet(_wall, out Building b))
        {
            int max = Math.Max(1, Fortifications.MaxHp(_sim!, _wall));
            Vector2 top = BuildingGeometry.TileTop(_art!, world, b.X, b.Y) + new Vector2(0, -(WorldPicker.StandLift(world, _art!, b.X, b.Y) + 26f + (14f / _zoom)));
            PlaceLabel(_barLabel, string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.aim.strength"), d.Hp, max), Ui.Kit.Tok.HudText, top);
        }
    }

    private void PlaceLabel(Label label, string text, Color color, Vector2 at)
    {
        label.Text = text;
        label.Size = Vector2.Zero;
        label.Modulate = color;
        float scale = LabelScale / _zoom;
        label.Scale = new Vector2(scale, scale);
        label.Position = at - new Vector2(label.Size.X * scale / 2f, label.Size.Y * scale);
        label.Visible = true;
    }
}
