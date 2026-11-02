using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// The building site and celebration effects of the living world (ADR 0018): puffs of dust over every building under
/// construction or upgrade in sight (nobody builds in Core, so the site shows its work this way), a "pop" when a building is
/// finished (its sprite jumps <see cref="PopPixels"/> and a ring of dust flies out), and confetti over the settlement centre at
/// a victory or a new era. Small rectangles drawn by this one node above the objects (<see cref="Atmosphere.AirFxZ"/>), from
/// a fixed pool; the moments come from <see cref="LifeEvents"/>. Only the view.
/// </summary>
public sealed partial class LifeFx : Node2D
{
    /// <summary>Most particles alive at a time.</summary>
    public const int Capacity = 400;

    /// <summary>Pixels a finished building jumps.</summary>
    public const float PopPixels = 2f;

    /// <summary>Seconds the jump of a finished building lasts.</summary>
    public const double PopSeconds = 0.18;

    /// <summary>Confetti pieces thrown at a victory or a new era.</summary>
    public const int ConfettiPieces = 36;

    // Seconds between two dust puffs over one site (random in the range).
    private const float DustMinSeconds = 0.2f;
    private const float DustMaxSeconds = 0.55f;

    private static readonly Color _dust = new(0.92f, 0.87f, 0.76f);
    private static readonly Color[] _confetti = [new(0.84f, 0.15f, 0.24f), new(0.95f, 0.78f, 0.25f), new(0.23f, 0.43f, 0.92f), new(0.95f, 0.95f, 0.92f)];

    private readonly Particle[] _particles = new Particle[Capacity];
    private readonly List<LifeEvent> _events = [];
    private readonly LifeEvents _lifeEvents = new();
    private readonly Dictionary<EntityId, float> _siteTimers = [];
    private readonly List<(Sprite2D Sprite, Vector2 Base, double Start)> _pops = [];
    private WorldView? _view;
    private BuildingLayer? _buildings;
    private LifeMath.Dice _dice = new(0xA11CEu);
    private double _clock;
    private int _count;

    /// <summary>Particles alive now.</summary>
    public int Count => _count;

    /// <summary>Building pops started since attaching (smoke test).</summary>
    public int Pops { get; private set; }

    /// <summary>Confetti throws since attaching.</summary>
    public int Celebrations { get; private set; }

    /// <summary>Building sites that puff dust now.</summary>
    public int Sites => _siteTimers.Count;

    /// <summary>Starts following <paramref name="view"/>, popping the sprites of <paramref name="buildings"/>.</summary>
    public void Attach(WorldView view, BuildingLayer buildings)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(buildings);
        _view = view;
        _buildings = buildings;
        ZIndex = Atmosphere.AirFxZ;
    }

    /// <summary>Throws confetti over the settlement centre now (a victory, a new era; the review shots call it too).</summary>
    public void Celebrate()
    {
        if (_view?.Simulation is not { } sim || sim.World is not { } world || CentreOf(sim, world) is not { } centre)
        {
            return;
        }

        Celebrations++;
        for (int i = 0; i < ConfettiPieces; i++)
        {
            float angle = _dice.Range(-2.4f, -0.7f);
            float speed = _dice.Range(50f, 95f);
            Spawn(centre + new Vector2(_dice.Range(-4f, 4f), -10f), new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed, _dice.Range(1.8f, 2.8f), 1, _confetti[i % _confetti.Length]);
        }
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        if (_view?.Simulation is { } sim && sim.World is { } world && WorldArt.TryGetShared(out WorldArt art, out _))
        {
            ReadEvents(sim, world, art);
            PuffSites(sim, world, art, (float)delta);
        }

        AdvancePops();
        AdvanceParticles((float)delta);
        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _count; i++)
        {
            ref Particle p = ref _particles[i];
            float t = p.Age / p.Life;
            if (p.Kind == 0)
            {
                // A dust puff grows and fades.
                float size = 4f + (5f * t);
                DrawRect(new Rect2((p.Position - new Vector2(size / 2, size / 2)).Round(), new Vector2(Mathf.Round(size), Mathf.Round(size * 0.7f))), p.Color with { A = 0.8f * (1f - t) });
            }
            else
            {
                // Confetti flutters (its width flips) and fades at the end.
                float w = (p.Age * 9f % 2f) < 1f ? 2f : 1f;
                DrawRect(new Rect2(p.Position.Round(), new Vector2(w, 2f)), p.Color with { A = t > 0.8f ? (1f - t) * 5f : 1f });
            }
        }
    }

    private void ReadEvents(Simulation sim, GameWorld world, WorldArt art)
    {
        _events.Clear();
        _lifeEvents.Collect(sim, _events);
        foreach (LifeEvent e in _events)
        {
            switch (e.Kind)
            {
                case LifeEventKind.BuildingDone:
                    Pop(sim, world, art, e.Subject);
                    break;
                case LifeEventKind.Victory or LifeEventKind.EraReached:
                    Celebrate();
                    break;
            }
        }
    }

    // A finished building jumps and throws a ring of dust round its footprint.
    private void Pop(Simulation sim, GameWorld world, WorldArt art, EntityId id)
    {
        if (!world.Buildings.TryGet(id, out Building building) || _buildings?.SpriteOf(id) is not { } sprite)
        {
            return;
        }

        Pops++;
        _pops.Add((sprite, sprite.Offset, _clock));
        (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        Vector2 bottom = BuildingGeometry.BottomPixel(art, world, building.X, building.Y, w, h);
        float rx = 8f * (w + h);
        float ry = 4f * (w + h);
        Vector2 centre = bottom - new Vector2(0, ry);
        for (int i = 0; i < 16; i++)
        {
            float angle = Mathf.Tau * i / 16;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.5f);
            Spawn(centre + new Vector2(dir.X * rx, dir.Y * ry * 2f), dir * _dice.Range(14f, 24f), _dice.Range(0.6f, 1f), 0, _dust);
        }
    }

    // Every construction or upgrade in sight puffs dust at a random point of its footprint now and then.
    private void PuffSites(Simulation sim, GameWorld world, WorldArt art, float delta)
    {
        Rect2 view = _view!.Camera.VisibleWorldRect.Grow(64);
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.State is not (BuildingState.Constructing or BuildingState.Upgrading))
            {
                _siteTimers.Remove(owners[i]);
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, b);
            (int w, int h) = Construction.FootprintOf(def, b.Rotation);
            Vector2 bottom = BuildingGeometry.BottomPixel(art, world, b.X, b.Y, w, h);
            if (!view.HasPoint(bottom))
            {
                continue;
            }

            float left = _siteTimers.GetValueOrDefault(owners[i], _dice.Range(0f, DustMaxSeconds)) - delta;
            if (left <= 0)
            {
                left = _dice.Range(DustMinSeconds, DustMaxSeconds);

                // A point of the footprint diamond, back from its bottom corner by u of its width (x) and v of its depth (y).
                float u = _dice.Unit() * w;
                float v = _dice.Unit() * h;
                Vector2 at = bottom + new Vector2((v - u) * 16f, -((u + v) * 8f) - _dice.Range(2f, 16f));
                Spawn(at, new Vector2(_dice.Range(-4f, 4f), _dice.Range(-14f, -8f)), _dice.Range(0.8f, 1.3f), 0, _dust.Lerp(Colors.White, _dice.Range(0f, 0.25f)));
            }

            _siteTimers[owners[i]] = left;
        }
    }

    private void AdvancePops()
    {
        for (int i = _pops.Count - 1; i >= 0; i--)
        {
            (Sprite2D sprite, Vector2 offset, double start) = _pops[i];
            double t = (_clock - start) / PopSeconds;
            if (!IsInstanceValid(sprite) || t >= 1)
            {
                if (IsInstanceValid(sprite))
                {
                    sprite.Offset = offset;
                }

                _pops.RemoveAt(i);
                continue;
            }

            // Up in the first half, back down in the second, in whole pixels.
            float up = Mathf.Round(PopPixels * (float)(t < 0.5 ? t * 2 : (1 - t) * 2));
            sprite.Offset = offset - new Vector2(0, up);
        }
    }

    private void AdvanceParticles(float delta)
    {
        for (int i = 0; i < _count; i++)
        {
            ref Particle p = ref _particles[i];
            p.Age += delta;
            if (p.Age >= p.Life)
            {
                _particles[i] = _particles[--_count];
                i--;
                continue;
            }

            p.Position += p.Velocity * delta;
            p.Velocity = p.Kind == 0 ? p.Velocity * (1f - (1.5f * delta)) : new Vector2(p.Velocity.X * (1f - delta), p.Velocity.Y + (90f * delta));
        }
    }

    private void Spawn(Vector2 position, Vector2 velocity, float life, byte kind, Color color)
    {
        if (_count >= Capacity)
        {
            return;
        }

        _particles[_count++] = new Particle { Position = position, Velocity = velocity, Life = life, Kind = kind, Color = color };
    }

    // The top of the player's settlement centre (campfire or town hall), or null without one.
    private static Vector2? CentreOf(Simulation sim, GameWorld world)
    {
        if (!WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return null;
        }

        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = buildings[i];
            BuildingDef def = Construction.DefOf(sim.Content, b);
            if (b.Settlement == Building.PlayerSettlement && b.State == BuildingState.Active && def.Category == BuildingLayer.FireCategory)
            {
                (int w, int h) = Construction.FootprintOf(def, b.Rotation);
                return BuildingGeometry.TileTop(art, world, b.X + (w / 2), b.Y + (h / 2)) - new Vector2(0, 16f);
            }
        }

        return null;
    }

    private struct Particle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Age;
        public float Life;
        public byte Kind;
        public Color Color;
    }
}
