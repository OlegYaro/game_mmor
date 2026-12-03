using System.Globalization;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>
/// The plates of the residents on the map (UI v2 wave 4, CONTROLS §1 п. 5 and §4.3, mockup 05_info): at zoom 100 % and closer a small
/// pill under a resident's feet — its face cut round (the profession shows in the face), a health bar of 24 and, when hurt, the
/// percent; a soldier its fighting skill («бой 5»); a resident who stands with nothing to do a red dot, a click on which opens the card
/// of its workplace (or «Назначения» when it has none). The name joins the plate of the selected resident and of the one under the
/// pointer. To keep the town readable only those who need a look carry a plate: soldiers, the hurt, the idle, the selected and the
/// hovered — a busy healthy worker shows nothing (its plate would only repeat its body); «Плашки жителей у всех» in the settings (UI v2
/// wave 6) gives every resident its plate. It replaces the resident's own window: a click on a resident or its plate opens the
/// resident's mini-card (<see cref="ResidentCard"/>). Drawn on the unscaled screen root over the world, from Core and the layer's
/// drawn positions; it takes the pointer only over a plate.
/// </summary>
public partial class ResidentPlates : Control
{
    /// <summary>Node name of the plates.</summary>
    public const string NodeName = "ResidentPlates";

    // Plates show from this zoom on (the steps are 0.5, 1, 2, 3, 4).
    private const float MinZoom = 1f;

    private const int FramesPerScan = 6;

    private readonly List<Plate> _plates = [];
    private readonly Dictionary<EntityId, (int Name, int Profession, string? Portrait)> _faces = [];
    private SimulationHost? _host;
    private WorldView? _view;
    private ResidentLayer? _layer;
    private ResidentSelection? _selection;
    private EntityId _hover = EntityId.None;
    private int _frame;

    /// <summary>One plate as drawn this frame.</summary>
    /// <param name="Resident">The resident.</param>
    /// <param name="Box">Its box on the screen.</param>
    /// <param name="Dot">The red dot's centre, or a negative point when it stands idle not.</param>
    public readonly record struct Plate(EntityId Resident, Rect2 Box, Vector2 Dot);

    /// <summary>The red dot of an idle resident: show the card of its workplace.</summary>
    public event Action<EntityId>? BuildingRequested;

    /// <summary>The red dot of an idle resident without a workplace: open «Назначения».</summary>
    public event Action? AssignmentsRequested;

    /// <summary>True while the plates must not show (the battle mode, the world map).</summary>
    public Func<bool>? HiddenWhen { get; set; }

    /// <summary>The plates drawn now (smoke tests read them).</summary>
    public IReadOnlyList<Plate> Plates => _plates;

    /// <summary>How many residents carry a plate after the last <see cref="Scan"/> (drawn or not: the zoom and the screen decide that).</summary>
    public int Carriers => _who.Count;

    /// <summary>Who carries a plate and why, recomputed a few times a second.</summary>
    private readonly List<(EntityId Id, int Hp, int MaxHp, int Fight, bool Soldier, bool Idle)> _who = [];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>Connects the plates to the game.</summary>
    public void Bind(SimulationHost host, WorldView view, ResidentLayer layer, ResidentSelection selection)
    {
        _host = host;
        _view = view;
        _layer = layer;
        _selection = selection;
        _faces.Clear();
    }

    /// <summary>Recomputes who carries a plate now (smoke tests call it instead of waiting).</summary>
    public void Scan()
    {
        _who.Clear();
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        Simulation sim = host.Simulation;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        EntityId selected = _selection?.Selected ?? EntityId.None;
        bool forAll = Game.Sim.UserSettings.PlatesForAll;
        _seen.Clear();
        _ranks.Clear();
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId id = owners[i];
            Resident r = residents[i];
            if (r.State == ResidentState.Leaving || !sim.Positions.TryGet(id, out Core.Entities.Position at))
            {
                continue;
            }

            bool soldier = ResidentFaces.IsSoldier(sim, r);
            int hp = -1;
            int max = 0;
            if (world.Combatants.TryGet(id, out Core.Combat.Combatant fighter))
            {
                hp = fighter.Hp;
                max = Core.Combat.Combatants.MaxHp(sim, id);
            }

            bool hurt = max > 0 && hp < max;
            bool idle = !soldier && IsIdle(sim, id);
            int rank = PlateCrowd.RankOf(id == selected || id == _hover, hurt, idle, soldier, forAll);
            _seen.Add((id, hp, max, ResidentFaces.FightOf(r), soldier, idle));
            _ranks.Add((at.TileX, at.TileY, rank));
        }

        // UX-37: in a crowd only those the player must know of keep a plate (PlateCrowd).
        foreach (int i in PlateCrowd.Keep(_ranks, thin: !forAll))
        {
            (EntityId id, _, _, _, _, _) = _seen[i];
            _who.Add(_seen[i]);
            Resident r = world.Residents.Get(id);
            if (!_faces.TryGetValue(id, out var face) || face.Name != r.Name || face.Profession != r.Profession.Value)
            {
                _faces[id] = (r.Name, r.Profession.Value, ResidentFaces.PortraitOf(sim, id));
            }
        }
    }

    // Scan's scratch: every resident on the map with its plate's numbers, and its tile and rank for PlateCrowd.
    private readonly List<(EntityId Id, int Hp, int MaxHp, int Fight, bool Soldier, bool Idle)> _seen = [];
    private readonly List<(int TileX, int TileY, int Rank)> _ranks = [];

    public override void _Process(double delta)
    {
        if (++_frame % FramesPerScan == 0)
        {
            Scan();
        }

        QueueRedraw();
    }

    public override bool _HasPoint(Vector2 point)
    {
        foreach (Plate plate in _plates)
        {
            if (plate.Box.Grow(Tok.SpaceXs).HasPoint(point))
            {
                return true;
            }
        }

        return false;
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseMotion motion:
                EntityId over = PlateAt(motion.Position)?.Resident ?? EntityId.None;
                if (over != _hover)
                {
                    _hover = over;
                    Scan();
                }

                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click when PlateAt(click.Position) is { } plate:
                AcceptEvent();
                if (plate.Dot.X >= 0 && _host?.Simulation.World is { } world)
                {
                    EntityId workplace = WorkCrews.WorkplaceOf(world, plate.Resident);
                    if (workplace != EntityId.None)
                    {
                        BuildingRequested?.Invoke(workplace);
                    }
                    else
                    {
                        AssignmentsRequested?.Invoke();
                    }
                }
                else
                {
                    _selection?.Select(plate.Resident);
                }

                break;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit && _hover != EntityId.None)
        {
            _hover = EntityId.None;
            Scan();
        }
    }

    public override void _Draw()
    {
        _plates.Clear();
        if (_view is null || _layer is null || HiddenWhen?.Invoke() == true || _view.Camera.CurrentZoom < MinZoom - 0.01f || !_view.Visible)
        {
            return;
        }

        Font? font = UiTheme.FontOf(Tok.Caption);
        Font? strong = UiTheme.FontOf(Tok.Strong);
        int size = Tok.Caption.Size;
        EntityId selected = _selection?.Selected ?? EntityId.None;
        float h = Tok.ButtonCompactHeight - Tok.SpaceXs;
        float r = h / 2;
        foreach ((EntityId id, int hp, int max, int fight, bool soldier, bool idle) in _who)
        {
            if (_layer.NodeOf(id) is not { Visible: true } node)
            {
                continue;
            }

            Vector2 feet = node.Position + (_layer.SpriteOf(id)?.Position ?? Vector2.Zero);
            Vector2 at = _view.Camera.WorldToScreen(feet) + new Vector2(0, Tok.SpaceS);
            bool named = id == selected || id == _hover;
            string name = named && _host is { IsRunning: true } host ? ResidentFaces.NameOf(host.Simulation, id) : string.Empty;
            bool hurt = max > 0 && hp < max;
            string number = hurt ? (Math.Max(0, hp) * 100 / max).ToString(CultureInfo.InvariantCulture) + " %"
                : soldier ? BuildingText.Format(this, "ui.plate.fight", fight) : string.Empty;

            // The width: face, name, bar, number, dot.
            float w = h + Tok.SpaceXs;
            float nameWidth = HudDraw.Width(strong, size, name);
            w += name.Length > 0 ? nameWidth + Tok.SpaceS : 0;
            float bar = max > 0 ? Tok.SpaceXl : 0;
            w += bar > 0 ? bar + Tok.SpaceS : 0;
            float numberWidth = HudDraw.Width(font, size, number);
            w += number.Length > 0 ? numberWidth + Tok.SpaceS : 0;
            w += idle ? Tok.SpaceM + Tok.SpaceXs : Tok.SpaceXs;
            var box = new Rect2(MathF.Round(at.X - (w / 2)), MathF.Round(at.Y), MathF.Round(w), h);
            if (!PlateMath.OnCanvas(box.Position.X, box.Position.Y, box.Size.X, box.Size.Y, Size.X, Size.Y, Tok.SpaceL))
            {
                continue;
            }

            Color ring = idle ? Tok.HudBad : named ? Tok.HudAccent : Tok.Of(ThemeConfig.Active.Colors.Hud.LineStrong);
            HudDraw.Pill(this, box, Tok.SurfaceHud with { A = 0.9f }, ring, named || idle ? 1.5f : 1f);
            float x = box.Position.X;
            float middle = box.Position.Y + r;
            if (_faces.TryGetValue(id, out var face))
            {
                ResidentFaces.DrawRound(this, face.Portrait, new Vector2(x + r, middle), r - 1, 2, Colors.White);
            }

            x += h + Tok.SpaceXs;
            if (name.Length > 0)
            {
                HudDraw.Text(this, strong, size, name, x, middle, Tok.HudText);
                x += nameWidth + Tok.SpaceS;
            }

            if (bar > 0)
            {
                var track = new Rect2(x, middle - 2, bar, Tok.SpaceXs);
                HudDraw.Round(this, track, Tok.Of(ThemeConfig.Active.Colors.Hud.Well), 2);
                float part = Math.Clamp((float)Math.Max(0, hp) / max, 0, 1);
                Color fill = part < 0.35f ? Tok.HudBad : part < 0.7f ? Tok.HudWarn : Tok.HudGood;
                HudDraw.Round(this, new Rect2(x, middle - 2, bar * part, Tok.SpaceXs), fill, 2);
                x += bar + Tok.SpaceS;
            }

            if (number.Length > 0)
            {
                HudDraw.Text(this, font, size, number, x, middle, hurt ? Tok.HudBad : Tok.HudText);
                x += numberWidth + Tok.SpaceS;
            }

            Vector2 dot = new(-1, -1);
            if (idle)
            {
                dot = new Vector2(x + (Tok.SpaceS / 2f), middle);
                DrawCircle(dot, Tok.SpaceXs + 1, Tok.HudBad);
            }

            _plates.Add(new Plate(id, box, dot));
        }
    }

    // True when the resident stands with nothing to do for a reason the player can act on.
    private static bool IsIdle(Simulation sim, EntityId resident)
    {
        if (sim.World!.Jobs.Get(resident).Kind != JobKind.None)
        {
            return false;
        }

        if (JobBoard.LoadRefusal(sim, resident) != Core.Economy.StorageRefusal.None || JobBoard.IdleRefusal(sim, resident) != Core.Economy.StorageRefusal.None)
        {
            return true;
        }

        return JobBoard.IdleReasonOf(sim, resident).Cause is IdleCause.NoWorkplace or IdleCause.WorkplacesFull or IdleCause.NoOrder;
    }

    private Plate? PlateAt(Vector2 point)
    {
        for (int i = _plates.Count - 1; i >= 0; i--)
        {
            if (_plates[i].Box.Grow(Tok.SpaceXs).HasPoint(point))
            {
                return _plates[i];
            }
        }

        return null;
    }
}
