using Core.Entities;
using Core.Geometry;
using Core.Heroes;
using Core.Jobs;
using Core.Sim;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>
/// Reactions of trees to felling (ADR 0010, "Анимация и декор"): while the hero or a resident works on a tree, the shake
/// sprite of its species (<see cref="WorldArt.TreeShakeCell"/>) plays over its cell; when a tree that was being felled
/// disappears from the map, the one-shot fall of its species (<see cref="WorldArt.TreeFallCell"/>) plays there and fades
/// out (the stump is drawn by the chunk layer). Species and jitter come from <see cref="TreeVariant.Of"/>, as for the tile,
/// so the effect covers the tile sprite exactly. Reads Core state only: the trees
/// worked on are found from the hero's gathering target and the targets of chop jobs in the working phase, so the map is never
/// scanned. Sprites are direct children of <see cref="WorldView.ObjectsRoot"/> (y-sorted with the tree cells) and pooled.
/// </summary>
/// <remarks>A plain <see cref="Node"/> on purpose, like <see cref="BuildingLayer"/>: a <see cref="Node2D"/> parent would hide its sprites from the shared y-sort.</remarks>
public partial class TreeEffects : Node
{
    /// <summary>Art id of the shaking loop of the base species (broadleaf).</summary>
    public const string ShakeArtId = "tree_shake";

    /// <summary>Art id of the fall of the base species (played once).</summary>
    public const string FallArtId = "tree_fall";

    /// <summary>Seconds the fallen tree fades out after its last frame.</summary>
    public const double FadeSeconds = 0.3;

    // Puts an effect sprite in front of the tree cell that stands on the same ground point.
    private const float SortNudge = 0.01f;

    private readonly Dictionary<int, Effect> _shakes = [];
    private readonly List<Effect> _falls = [];
    private readonly Stack<Effect> _free = new();
    private readonly List<int> _gone = [];
    private readonly Dictionary<int, double> _pokes = [];
    private HashSet<int> _chopped = [];
    private HashSet<int> _previous = [];
    private WorldView? _view;
    private Simulation? _sim;
    private WorldArt? _art;
    private Texture2D? _atlas;
    private bool _artFailed;
    private long _sampledTick = -1;

    /// <summary>Number of trees shaking now.</summary>
    public int ShakeCount => _shakes.Count;

    /// <summary>Number of falling trees shown now.</summary>
    public int FallCount => _falls.Count;

    /// <summary>Falls started since the simulation was attached (smoke test, statistics).</summary>
    public int FallsStarted { get; private set; }

    /// <summary>Raised when a tree starts to fall, with its tile (the sound of the fall, ADR 0017).</summary>
    public event Action<int, int>? FallStarted;

    /// <summary>
    /// Shakes tree (<paramref name="x"/>, <paramref name="y"/>) at once for <paramref name="seconds"/> (wave 1a: the instant answer
    /// to a click on it, before the hero has walked up and the chopping shakes it), also on the pause. Nothing on a tile without a tree.
    /// </summary>
    public void Poke(int x, int y, double seconds)
    {
        if (_view?.Simulation?.World is not { } world || x < 0 || y < 0 || x >= world.Size || y >= world.Size
            || world.Tiles.GetEffectiveResource(x, y) != ResourceKind.Tree)
        {
            return;
        }

        _pokes[(y * world.Size) + x] = seconds;
        _sampledTick = -1; // sampled again in the next frame, even when the clock stands still
        Pokes++;
    }

    /// <summary>Trees poked by a click so far (smoke test).</summary>
    public int Pokes { get; private set; }

    /// <summary>Starts following <paramref name="view"/>: sprites go under its <see cref="WorldView.ObjectsRoot"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Clear();
        _view = view;
    }

    /// <summary>The shake sprite over tree (<paramref name="x"/>, <paramref name="y"/>), or null when it does not shake.</summary>
    public Sprite2D? ShakeAt(int x, int y) =>
        _sim?.World is { } world && _shakes.TryGetValue((y * world.Size) + x, out Effect? effect) ? effect.Sprite : null;

    /// <summary>The fall sprite at tile (<paramref name="x"/>, <paramref name="y"/>), or null when no tree falls there.</summary>
    public Sprite2D? FallAt(int x, int y)
    {
        foreach (Effect effect in _falls)
        {
            if (effect.X == x && effect.Y == y)
            {
                return effect.Sprite;
            }
        }

        return null;
    }

    /// <summary>The animation player of a sprite returned by <see cref="ShakeAt"/> or <see cref="FallAt"/>, or null.</summary>
    public CellPlayer? PlayerOf(Sprite2D sprite)
    {
        foreach (Effect effect in _shakes.Values)
        {
            if (effect.Sprite == sprite)
            {
                return effect.Player;
            }
        }

        foreach (Effect effect in _falls)
        {
            if (effect.Sprite == sprite)
            {
                return effect.Player;
            }
        }

        return null;
    }

    public override void _Process(double delta) => Refresh(delta);

    public override void _ExitTree() => Clear();

    /// <summary>Brings the effects in line with the simulation and moves their animations on by <paramref name="delta"/> seconds; public for tests.</summary>
    public void Refresh(double delta)
    {
        Simulation? sim = _view?.Simulation;
        if (!ReferenceEquals(sim, _sim))
        {
            Clear();
            _sim = sim;
        }

        if (_view is null || sim?.World is not { } world || !EnsureArt())
        {
            return;
        }

        if (_pokes.Count > 0)
        {
            _gone.Clear();
            foreach ((int tile, double left) in _pokes)
            {
                if (left - delta <= 0)
                {
                    _gone.Add(tile);
                }
            }

            foreach (int tile in _pokes.Keys.ToArray())
            {
                _pokes[tile] -= delta;
            }

            foreach (int tile in _gone)
            {
                _pokes.Remove(tile);
                _sampledTick = -1;
            }
        }

        if (sim.Tick != _sampledTick)
        {
            Sample(sim, world);
        }

        foreach (Effect effect in _shakes.Values)
        {
            effect.Player.Advance(delta);
        }

        for (int i = _falls.Count - 1; i >= 0; i--)
        {
            Effect effect = _falls[i];
            effect.Player.Advance(delta);
            double fading = effect.Player.Elapsed - CellAnimation.LoopSeconds(effect.Player.Cell!);
            if (fading >= FadeSeconds)
            {
                _falls.RemoveAt(i);
                Release(effect);
            }
            else if (fading > 0)
            {
                effect.Sprite.Modulate = new Color(1f, 1f, 1f, (float)(1.0 - (fading / FadeSeconds)));
            }
        }
    }

    // The trees worked on at this tick; a tree worked on at the previous sample that is gone now has been felled.
    private void Sample(Simulation sim, GameWorld world)
    {
        _sampledTick = sim.Tick;
        (_previous, _chopped) = (_chopped, _previous);
        _chopped.Clear();
        CollectChopped(world);

        foreach (int tile in _previous)
        {
            int x = tile % world.Size;
            int y = tile / world.Size;
            if (!_chopped.Contains(tile) && world.Tiles.GetEffectiveResource(x, y) != ResourceKind.Tree)
            {
                StartFall(world, x, y);
            }
        }

        _gone.Clear();
        foreach (int tile in _shakes.Keys)
        {
            if (!_chopped.Contains(tile))
            {
                _gone.Add(tile);
            }
        }

        foreach (int tile in _gone)
        {
            Release(_shakes[tile]);
            _shakes.Remove(tile);
        }

        foreach (int tile in _chopped)
        {
            if (!_shakes.ContainsKey(tile))
            {
                Effect effect = Rent(world, tile % world.Size, tile / world.Size, out TreeSpecies species);
                effect.Player.Play(_art!.TreeShakeCell(species), animate: true);
                _shakes.Add(tile, effect);
            }
        }
    }

    // Trees the hero gathers next to (not while walking up) and the targets of chop jobs in the working phase.
    private void CollectChopped(GameWorld world)
    {
        EntityId hero = world.HeroEntity;
        if (hero != EntityId.None && world.Heroes.TryGet(hero, out Hero state) && state.Activity == HeroActivity.Gathering
            && state.TargetX >= 0 && (!world.Movers.TryGet(hero, out Mover mover) || mover.NextTile < 0)
            && world.Tiles.GetEffectiveResource(state.TargetX, state.TargetY) == ResourceKind.Tree)
        {
            _chopped.Add((state.TargetY * world.Size) + state.TargetX);
        }

        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < jobs.Length; i++)
        {
            ResidentJob job = jobs[i];
            if (job.Kind == JobKind.Chop && job.Phase == JobPhase.Working && job.TargetTile >= 0
                && world.Tiles.GetEffectiveResource(job.TargetTile % world.Size, job.TargetTile / world.Size) == ResourceKind.Tree)
            {
                _chopped.Add(job.TargetTile);
            }
        }

        // A tree just clicked shakes at once (wave 1a), while it still stands.
        foreach (int tile in _pokes.Keys)
        {
            if (world.Tiles.GetEffectiveResource(tile % world.Size, tile / world.Size) == ResourceKind.Tree)
            {
                _chopped.Add(tile);
            }
        }
    }

    private void StartFall(GameWorld world, int x, int y)
    {
        Effect effect = Rent(world, x, y, out TreeSpecies species);
        effect.Player.Play(_art!.TreeFallCell(species), animate: true, loop: false);
        _falls.Add(effect);
        FallsStarted++;
        FallStarted?.Invoke(x, y);
    }

    // A pooled sprite placed on the ground point of the tile, lifted and shifted like the tree cell there; gives its species.
    private Effect Rent(GameWorld world, int x, int y, out TreeSpecies species)
    {
        if (!_free.TryPop(out Effect? effect))
        {
            var player = new CellPlayer(_atlas!);
            var sprite = new Sprite2D { Name = "TreeEffect", Texture = player.Texture, Centered = false };
            effect = new Effect(sprite, player);
            _view!.ObjectsRoot.AddChild(sprite);
        }

        (int px, int py) = IsoProjection.TileCenter(x, y);
        int lift = IsoProjection.HeightStep * world.Map.Terrain.GetHeight(x, y);
        TreeVariant tree = TreeVariant.Of(world.Map.Terrain.GetBiome(x, y), x, y);
        Vector2I jitter = TreeVariant.JitterOffsets[tree.Jitter];
        Vector2I origin = _art!.TreeShakeCell(tree.Species).Origin;
        species = tree.Species;
        effect.X = x;
        effect.Y = y;
        effect.Sprite.Position = new Vector2(px, py + SortNudge);
        effect.Sprite.Offset = new Vector2(jitter.X - origin.X, jitter.Y - origin.Y - lift - SortNudge);
        effect.Sprite.Modulate = Colors.White;
        effect.Sprite.Visible = true;
        return effect;
    }

    private void Release(Effect effect)
    {
        effect.Sprite.Visible = false;
        _free.Push(effect);
    }

    private bool EnsureArt()
    {
        if (_atlas is not null)
        {
            return true;
        }

        if (_artFailed || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return false;
        }

        bool sameOrigin = true;
        for (int s = 0; s < TreeVariant.SpeciesCount; s++)
        {
            AtlasCell shake = art.TreeShakeCell((TreeSpecies)s);
            AtlasCell fall = art.TreeFallCell((TreeSpecies)s);
            sameOrigin &= shake.Origin == fall.Origin && shake.Atlas == fall.Atlas && shake.Atlas == art.TreeShakeCell(TreeSpecies.Broadleaf).Atlas;
        }

        if (!sameOrigin || CellAnimation.LoadAtlas(art.Table, art.TreeShakeCell(TreeSpecies.Broadleaf).Atlas) is not { } atlas)
        {
            _artFailed = true;
            GD.PushError("TreeEffects: the tree shake and fall cells differ in origin or atlas; tree effects are off.");
            return false;
        }

        _art = art;
        _atlas = atlas;
        return true;
    }

    private void Clear()
    {
        _pokes.Clear();
        foreach (Effect effect in _shakes.Values)
        {
            effect.Free();
        }

        foreach (Effect effect in _falls)
        {
            effect.Free();
        }

        while (_free.Count > 0)
        {
            _free.Pop().Free();
        }

        _shakes.Clear();
        _falls.Clear();
        _chopped.Clear();
        _previous.Clear();
        _sampledTick = -1;
        FallsStarted = 0;
    }

    private sealed class Effect(Sprite2D sprite, CellPlayer player)
    {
        public Sprite2D Sprite { get; } = sprite;

        public CellPlayer Player { get; } = player;

        public int X { get; set; }

        public int Y { get; set; }

        public void Free()
        {
            if (GodotObject.IsInstanceValid(Sprite))
            {
                Sprite.QueueFree();
            }
        }
    }
}
