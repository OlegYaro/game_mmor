using Core.Buildings;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.World;
using Godot;

namespace Game.Sound;

/// <summary>
/// The sounds of work (ADR 0017, <c>data/audio/anim_cues.json</c>): a resident at work strikes when its animation reaches
/// the strike frame (axe, pick, hoe; in a workshop its tool: anvil, saw), so the sound lands exactly on the swing; building
/// sites knock while their construction moves on; a felled tree cracks and crashes; the hero's feet step on grass, stone or
/// planks close up. At ×2 and faster the strikes thin out (<see cref="SpeedLimit"/>) instead of rattling. Read only.
/// </summary>
public partial class WorkSounds : Node
{
    private readonly Dictionary<EntityId, int> _frames = [];
    private readonly Dictionary<EntityId, Site> _sites = [];
    private readonly Dictionary<string, string> _jobSounds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _workshopSounds = new(StringComparer.Ordinal);
    private readonly StrikeBudget _budget = new();
    private readonly RandomNumberGenerator _rng = new();
    private SimulationHost? _host;
    private AudioRoot? _audio;
    private ResidentLayer? _residents;
    private TreeEffects? _trees;
    private Simulation? _seen;
    private double _stepLeft;

    /// <summary>Strikes, knocks, falls and steps started (smoke test).</summary>
    public int Played { get; private set; }

    /// <summary>Connects to the host, the audio and the layers whose animations it follows (either may be null).</summary>
    public void Setup(SimulationHost host, AudioRoot audio, ResidentLayer? residents, TreeEffects? trees)
    {
        _host = host;
        _audio = audio;
        _residents = residents;
        _trees = trees;
        if (audio.Bank.Config is { } config)
        {
            foreach (JobCue cue in config.Cues.Jobs)
            {
                _jobSounds[cue.Job] = cue.Sound;
            }

            foreach (WorkshopCue cue in config.Cues.Workshops)
            {
                _workshopSounds[cue.Building] = cue.Sound;
            }
        }

        if (_trees is not null)
        {
            _trees.FallStarted += OnFall;
        }
    }

    public override void _ExitTree()
    {
        if (_trees is not null)
        {
            _trees.FallStarted -= OnFall;
        }
    }

    public override void _Process(double delta)
    {
        if (_host is not { IsRunning: true } host || host.Simulation is not { World: { } world } sim || _audio?.Bank.Config is not { } config
            || _audio.IsPaused || host.IsTravelling)
        {
            return;
        }

        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _frames.Clear();
            _sites.Clear();
        }

        Listener? ear = Listener.Of(GetViewport());
        int zoom = ear?.ZoomIndex ?? 0;
        SpeedLimit limit = config.Cues.LimitFor((int)host.Scheduler.Speed);
        double now = Time.GetTicksMsec() / 1000.0;
        if (zoom >= config.Cues.MinZoomIndex)
        {
            Strikes(sim, world, config.Cues, limit, now);
        }

        Sites(sim, world, config.Cues, limit, now, delta);
        Steps(sim, world, config.Cues, zoom, (int)host.Scheduler.Speed, delta);
    }

    /// <summary>The sound of a resident's job, or null (no cue, or a workshop without a sound).</summary>
    public string? SoundOf(Simulation sim, ResidentJob job)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (job.Kind == JobKind.Craft)
        {
            return sim.World!.Buildings.TryGet(job.Building, out Building workshop)
                && _workshopSounds.TryGetValue(Construction.DefOf(sim.Content, workshop).Id, out string? tool) ? tool : null;
        }

        return job.Kind != JobKind.None && _jobSounds.TryGetValue(JobKinds.NameOf(job.Kind), out string? sound) ? sound : null;
    }

    // A strike when a working resident's animation steps onto the strike frame.
    private void Strikes(Simulation sim, GameWorld world, WorkCuesFile cues, SpeedLimit limit, double now)
    {
        if (_residents is null)
        {
            return;
        }

        foreach (EntityId resident in world.Residents.Entities)
        {
            if (!world.Jobs.TryGet(resident, out ResidentJob job) || job.Phase != JobPhase.Working || _residents.NodeOf(resident) is not { } node)
            {
                _frames.Remove(resident);
                continue;
            }

            int frame = _residents.FrameOf(resident);
            bool struck = _frames.TryGetValue(resident, out int before) && before != frame && frame == cues.StrikeFrame;
            _frames[resident] = frame;
            if (struck && SoundOf(sim, job) is { } sound && _budget.TryTake(now, limit) && _audio!.Pool.Play(sound, node.GlobalPosition, limit.CooldownScale))
            {
                Played++;
            }
        }
    }

    // Building sites of the player whose construction moved on lately knock now and then; only the nearest few are heard.
    private void Sites(Simulation sim, GameWorld world, WorkCuesFile cues, SpeedLimit limit, double now, double delta)
    {
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        Listener? ear = Listener.Of(GetViewport());
        var due = new List<(float Distance, Vector2 At)>();
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (building.State is not (BuildingState.Constructing or BuildingState.Upgrading) || building.Settlement != Building.PlayerSettlement)
            {
                _sites.Remove(owners[i]);
                continue;
            }

            if (!_sites.TryGetValue(owners[i], out Site? site))
            {
                site = new Site { TicksLeft = building.TicksLeft, Wait = _rng.RandfRange(0, cues.Construction.IntervalSeconds) };
                _sites[owners[i]] = site;
            }

            // Progress means hands at work; a stalled site (no materials) is quiet.
            site.Quiet = building.TicksLeft == site.TicksLeft ? site.Quiet + delta : 0;
            site.TicksLeft = building.TicksLeft;
            site.Wait -= delta;
            if (site.Wait > 0 || site.Quiet > 2)
            {
                continue;
            }

            site.Wait = cues.Construction.IntervalSeconds * _rng.RandfRange(0.6f, 1.4f);
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
            Vector2 at = AudioEvents.TileWorld(building.X + (width / 2), building.Y + (height / 2));
            Vector2 offset = ear is { } listener ? at - listener.Center : Vector2.Zero;
            due.Add((SoundMath.TileDistance(offset.X, offset.Y), at));
        }

        foreach ((float _, Vector2 at) in due.OrderBy(d => d.Distance).Take(cues.Construction.MaxSites))
        {
            if (_budget.TryTake(now, limit) && _audio!.Pool.Play(cues.Construction.Sound, at, limit.CooldownScale))
            {
                Played++;
            }
        }
    }

    // The hero's steps while it walks, close up; the surface under its feet picks the sound.
    private void Steps(Simulation sim, GameWorld world, WorkCuesFile cues, int zoom, int speed, double delta)
    {
        EntityId hero = world.HeroEntity;
        bool walking = hero != EntityId.None && world.Movers.TryGet(hero, out Core.Heroes.Mover mover) && mover.NextTile >= 0;
        if (!walking || zoom < cues.Steps.MinZoomIndex || !sim.Positions.TryGet(hero, out Position position))
        {
            _stepLeft = 0;
            return;
        }

        _stepLeft -= delta * Math.Max(1, speed);
        if (_stepLeft > 0)
        {
            return;
        }

        _stepLeft = cues.Steps.IntervalSeconds;
        string sound = Surface(world, position.TileX, position.TileY, cues.Steps);
        if (_audio!.Pool.Play(sound, EntityMotion.GroundPoint(position)))
        {
            Played++;
        }
    }

    /// <summary>The step sound of a tile: planks on a building's footprint, stone on roads, rock and waste, grass elsewhere.</summary>
    public static string Surface(GameWorld world, int x, int y, StepSettings steps)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(steps);
        if (x < 0 || y < 0 || x >= world.Size || y >= world.Size)
        {
            return steps.Grass;
        }

        if (world.Tiles.IsOccupied(x, y))
        {
            return steps.Wood;
        }

        Biome biome = world.Map.Terrain.GetBiome(x, y);
        return world.Tiles.GetRoadClass(x, y) != Core.Tiles.RoadClass.None || biome is Biome.Mountain or Biome.Wasteland ? steps.Stone : steps.Grass;
    }

    private void OnFall(int x, int y)
    {
        if (_audio?.Bank.Config is { } config && !_audio.IsPaused && _audio.Pool.Play(config.Cues.TreeFall, AudioEvents.TileWorld(x, y)))
        {
            Played++;
        }
    }

    private sealed class Site
    {
        public int TicksLeft { get; set; }

        public double Wait { get; set; }

        public double Quiet { get; set; }
    }
}
