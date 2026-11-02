using Core.Buildings;
using Core.Entities;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.World;
using Godot;

namespace Game.Sound;

/// <summary>
/// The ambience of the running game (ADR 0017, <c>data/audio/ambience.json</c>): every <see cref="AmbienceFile.UpdateSeconds"/>
/// it samples what the camera shows on a grid (biomes, water, residents), takes the season and the time of day, and gives
/// each looping bed a target level (<see cref="SoundMath.LayerWeight"/>, by zoom as in Anno 1800: far away the wind and the
/// murmur of the settlement, close by the meadow and the forest); the levels glide there. On top: single birds at random
/// places of the matching biome, and the crackle of the nearest fire on screen. The beds play on the Ambient bus, which the
/// pause muffles.
/// </summary>
public partial class AmbienceMixer : Node
{
    private readonly List<Bed> _beds = [];
    private readonly Dictionary<string, float> _shares = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Vector2I>> _samples = new(StringComparer.Ordinal);
    private readonly RandomNumberGenerator _rng = new();
    private double[] _spotLeft = [];
    private SimulationHost? _host;
    private AudioRoot? _audio;
    private AudioStreamPlayer2D? _fire;
    private float _fireBaseDb;
    private float _fireTargetDb = SoundMath.SilentDb;
    private double _sampleLeft;

    /// <summary>The bed of layer <paramref name="id"/>: its current and target level, dB (tests and the smoke test); null when unknown.</summary>
    public (float Current, float Target)? LevelOf(string id) =>
        _beds.FirstOrDefault(b => b.Layer.Id == id) is { } bed ? (bed.Player.VolumeDb, bed.TargetDb) : null;

    /// <summary>Times the view was sampled.</summary>
    public int Samples { get; private set; }

    /// <summary>Creates the beds (silent until the first sample).</summary>
    public void Setup(SimulationHost host, AudioRoot audio)
    {
        _host = host;
        _audio = audio;
        if (audio.Bank.Config is not { } config)
        {
            return;
        }

        foreach (AmbienceLayer layer in config.Ambience.Layers)
        {
            if (audio.Bank.TryGet(layer.Sound, out SoundDef sound, out AudioStream[] streams))
            {
                var player = new AudioStreamPlayer { Name = layer.Id, Bus = AudioRoot.AmbientBus, Stream = streams[0], VolumeDb = SoundMath.SilentDb };
                AddChild(player);
                _beds.Add(new Bed(layer, player, sound.VolumeDb));
            }
        }

        if (audio.Bank.TryGet(config.Ambience.Fire.Sound, out SoundDef fire, out AudioStream[] fireStreams))
        {
            _fire = new AudioStreamPlayer2D
            {
                Name = "Fire",
                Bus = AudioRoot.AmbientBus,
                Stream = fireStreams[0],
                Attenuation = 0f,
                MaxDistance = 1_000_000f,
                PanningStrength = config.Sounds.Pool.Panning,
                VolumeDb = SoundMath.SilentDb,
            };
            AddChild(_fire);
            _fireBaseDb = fire.VolumeDb;
        }

        _spotLeft = [.. config.Ambience.Spots.Select(s => (double)_rng.RandfRange(s.MinSeconds, s.MaxSeconds))];
    }

    public override void _Process(double delta)
    {
        if (_audio?.Bank.Config is not { } config)
        {
            return;
        }

        _sampleLeft -= delta;
        if (_sampleLeft <= 0)
        {
            _sampleLeft = config.Ambience.UpdateSeconds;
            Sample(config);
        }

        float step = config.Ambience.FadeDbPerSecond * (float)delta;
        foreach (Bed bed in _beds)
        {
            Glide(bed.Player, bed.TargetDb, step);
        }

        if (_fire is not null)
        {
            Glide(_fire, _fireTargetDb, step * 2);
        }

        Spots(config, delta);
    }

    /// <summary>Samples the view now and sets the targets (smoke tests call it; the frame loop does it on its own).</summary>
    public void Sample(AudioConfig config)
    {
        Samples++;
        WorldCamera? camera = GetViewport()?.GetCamera2D() as WorldCamera;
        Listener? ear = GetViewport() is { } viewport ? Listener.Of(viewport) : null;
        if (_host is not { IsRunning: true } || _host.Simulation is not { World: { } world } sim || camera is null || ear is null || _host.IsTravelling)
        {
            foreach (Bed bed in _beds)
            {
                bed.TargetDb = SoundMath.SilentDb;
            }

            _fireTargetDb = SoundMath.SilentDb;
            return;
        }

        Rect2I rect = camera.VisibleTileRect;
        float water = ReadView(world, rect, config.Ambience.SampleGrid);
        int residents = ResidentsIn(sim, world, rect);
        CalendarDate date = sim.Calendar.At(sim.Tick);
        foreach (Bed bed in _beds)
        {
            float weight = SoundMath.LayerWeight(bed.Layer, _shares, water, residents, date.Season, date.IsNight);
            float target = SoundMath.LayerTargetDb(bed.Layer, weight, ear.Value.ZoomIndex);
            bed.TargetDb = target <= SoundMath.SilentDb ? SoundMath.SilentDb : target + bed.BaseDb;
        }

        _fireTargetDb = NearestFire(sim, world, rect, ear.Value, config);
    }

    // Biome shares and the sample tiles of each biome in the view; returns the water share.
    private float ReadView(GameWorld world, Rect2I rect, int grid)
    {
        _shares.Clear();
        foreach (List<Vector2I> list in _samples.Values)
        {
            list.Clear();
        }

        int water = 0;
        TerrainMap terrain = world.Map.Terrain;
        for (int i = 0; i < grid; i++)
        {
            for (int j = 0; j < grid; j++)
            {
                int x = rect.Position.X + (int)((i + 0.5f) * rect.Size.X / grid);
                int y = rect.Position.Y + (int)((j + 0.5f) * rect.Size.Y / grid);
                Biome biome = terrain.GetBiome(x, y);
                if (biome == Biome.Water || (terrain.GetFeatures(x, y) & TileFeatures.Water) != 0)
                {
                    water++;
                    continue;
                }

                string name = BiomeNames.ToName(biome);
                _shares[name] = (_shares.TryGetValue(name, out float count) ? count : 0f) + 1f;
                if (!_samples.TryGetValue(name, out List<Vector2I>? tiles))
                {
                    tiles = [];
                    _samples[name] = tiles;
                }

                tiles.Add(new Vector2I(x, y));
            }
        }

        float total = grid * grid;
        foreach (string name in _shares.Keys.ToList())
        {
            _shares[name] /= total;
        }

        return water / total;
    }

    private static int ResidentsIn(Simulation sim, GameWorld world, Rect2I rect)
    {
        int count = 0;
        foreach (EntityId resident in world.Residents.Entities)
        {
            if (sim.Positions.TryGet(resident, out Position p) && rect.HasPoint(new Vector2I(p.TileX, p.TileY)))
            {
                count++;
            }
        }

        return count;
    }

    // The level of the crackle of the nearest burning fire in view (its player moves there), or silence.
    private float NearestFire(Simulation sim, GameWorld world, Rect2I rect, Listener ear, AudioConfig config)
    {
        if (_fire is null)
        {
            return SoundMath.SilentDb;
        }

        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        Vector2? best = null;
        float bestDistance = float.MaxValue;
        foreach (Building building in buildings)
        {
            if (building.State != BuildingState.Active || !rect.HasPoint(new Vector2I(building.X, building.Y))
                || !config.Ambience.Fire.Buildings.Contains(Construction.DefOf(sim.Content, building).Id))
            {
                continue;
            }

            Vector2 at = AudioEvents.TileWorld(building.X, building.Y);
            Vector2 offset = at - ear.Center;
            float distance = SoundMath.TileDistance(offset.X, offset.Y);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = at;
            }
        }

        if (best is not { } place || SoundMath.PointGainDb(bestDistance, ear.HalfTiles, config.Sounds.Pool, ear.ZoomIndex) is not { } gain)
        {
            return SoundMath.SilentDb;
        }

        _fire.Position = place;
        return _fireBaseDb + gain;
    }

    // A bird now and then over its biomes, at a random sampled tile of them.
    private void Spots(AudioConfig config, double delta)
    {
        if (_host is not { IsRunning: true } || _audio is null || _audio.IsPaused)
        {
            return;
        }

        for (int i = 0; i < _spotLeft.Length; i++)
        {
            _spotLeft[i] -= delta;
            if (_spotLeft[i] > 0)
            {
                continue;
            }

            SpotDef spot = config.Ambience.Spots[i];
            _spotLeft[i] = _rng.RandfRange(spot.MinSeconds, spot.MaxSeconds);
            float share = spot.Biomes.Sum(b => _shares.TryGetValue(b, out float s) ? s : 0f);
            int season = _host.Simulation.World is not null ? _host.Simulation.Calendar.At(_host.Simulation.Tick).Season : 0;
            if (share < spot.MinShare || _rng.Randf() >= spot.Seasons[((season % spot.Seasons.Count) + spot.Seasons.Count) % spot.Seasons.Count])
            {
                continue;
            }

            List<Vector2I> tiles = [.. spot.Biomes.SelectMany(b => _samples.TryGetValue(b, out List<Vector2I>? list) ? list : [])];
            if (tiles.Count > 0)
            {
                Vector2I tile = tiles[_rng.RandiRange(0, tiles.Count - 1)];
                _audio.Pool.Play(spot.Sound, AudioEvents.TileWorld(tile.X, tile.Y));
            }
        }
    }

    // Moves a looping player's level towards the target, starting it when it becomes audible and stopping it when silent.
    private static void Glide(AudioStreamPlayer player, float target, float step)
    {
        player.VolumeDb = SoundMath.MoveToward(player.VolumeDb, target, step);
        bool audible = player.VolumeDb > SoundMath.SilentDb + 1 || target > SoundMath.SilentDb;
        if (audible && !player.Playing)
        {
            player.Play();
        }
        else if (!audible && player.Playing)
        {
            player.Stop();
        }
    }

    private static void Glide(AudioStreamPlayer2D player, float target, float step)
    {
        player.VolumeDb = SoundMath.MoveToward(player.VolumeDb, target, step);
        bool audible = player.VolumeDb > SoundMath.SilentDb + 1 || target > SoundMath.SilentDb;
        if (audible && !player.Playing)
        {
            player.Play();
        }
        else if (!audible && player.Playing)
        {
            player.Stop();
        }
    }

    private sealed class Bed(AmbienceLayer layer, AudioStreamPlayer player, float baseDb)
    {
        public AmbienceLayer Layer { get; } = layer;

        public AudioStreamPlayer Player { get; } = player;

        public float BaseDb { get; } = baseDb;

        public float TargetDb { get; set; } = SoundMath.SilentDb;
    }
}
