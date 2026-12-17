using Core.DevConsole;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Shows the world of a simulation (ADR 0010): chunked ground and object layers around <see cref="Camera"/>, the fog
/// of war. Reads Core state only; it never changes the simulation.
/// Scene: <c>res://World/WorldView.tscn</c>. Usage: instance it, then <see cref="Bind(Simulation)"/> (or
/// <see cref="Bind(SimulationHolder)"/> to follow console <c>load</c>), <see cref="Unbind"/> when leaving the game.
/// </summary>
/// <remarks>
/// Tree: <c>Ground</c> (flat chunk layers, drawn back to front by z-index), <c>Objects</c> (the one shared y-sorted
/// parent: chunk object layers now, creature sprites later go here via <see cref="ObjectsRoot"/>), <c>Fog</c> (the
/// multiplicative fog pass with the cloud shadows) and <c>Camera</c>. The atmosphere (ADR 0016) adds, by z:
/// <c>GroundFx</c> (<see cref="Atmosphere.GroundFxZ"/>: building <see cref="Shadows"/>, light <see cref="Pools"/>, dust and bird
/// shadows), <c>Lights</c> and <c>Ambient</c> (<see cref="Atmosphere.AirFxZ"/>: halos; sparks, leaves, birds), <c>Mist</c>
/// (<see cref="Atmosphere.MistZ"/>), the fog (100), <c>PostFx</c> (<see cref="Atmosphere.PostFxZ"/>) and the
/// <see cref="Atmosphere"/> node that drives them.
/// </remarks>
public partial class WorldView : Node2D
{
    /// <summary>Path of the scene.</summary>
    public const string ScenePath = "res://World/WorldView.tscn";

    private const int MaxChunkBuildsPerFrame = 6;
    private const ulong ChunkBuildBudgetUsec = 4000;

    private ChunkManager? _chunks;
    private SimulationHolder? _holder;
    private Simulation? _pending;

    /// <summary>The camera of the world.</summary>
    public WorldCamera Camera { get; private set; } = null!;

    /// <summary>Shared y-sorted parent of everything standing on the map (chunk object layers, creatures).</summary>
    public Node2D ObjectsRoot { get; private set; } = null!;

    /// <summary>The fog pass.</summary>
    public FogOverlay Fog { get; private set; } = null!;

    /// <summary>Parent of the effects on the ground, under the objects (<see cref="Atmosphere.GroundFxZ"/>).</summary>
    public Node2D GroundFx { get; private set; } = null!;

    /// <summary>The building shadows (under <see cref="GroundFx"/>; the building layer fills it).</summary>
    public Node2D Shadows { get; private set; } = null!;

    /// <summary>The light pools on the ground round fires (under <see cref="GroundFx"/>; the building layer fills it).</summary>
    public Node2D Pools { get; private set; } = null!;

    /// <summary>The halos round fires, over the objects (<see cref="Atmosphere.AirFxZ"/>; the building layer fills it).</summary>
    public Node2D Lights { get; private set; } = null!;

    /// <summary>Sparks, dust, leaves and birds.</summary>
    public AmbientFx Ambient { get; private set; } = null!;

    /// <summary>Step 3b (A2-12, WLD-11): the traces of the raids on the ground — the trail in the town, the worn war paths (lowest of the ground effects).</summary>
    public RaidTrailLayer Trails { get; private set; } = null!;

    /// <summary>Step 3b (VIS-25): the column of a raid walking in and away over the unexplored land, and its torches at dusk (over the fog).</summary>
    public RaidColumnLayer Column { get; private set; } = null!;

    /// <summary>The morning mist pass.</summary>
    public MistOverlay Mist { get; private set; } = null!;

    /// <summary>The colour grade pass.</summary>
    public PostFx PostFx { get; private set; } = null!;

    /// <summary>Drives the look of the world: grade, state tint, clouds, mist, glow, wind, water, particles (ADR 0016).</summary>
    public Atmosphere Atmosphere { get; private set; } = null!;

    /// <summary>Chunk layers (null until the node is ready).</summary>
    public ChunkManager Chunks => _chunks!;

    /// <summary>The bound simulation, or null.</summary>
    public Simulation? Simulation { get; private set; }

    /// <summary>True while a simulation with a world is shown.</summary>
    public bool IsBound => Simulation?.World is not null;

    public override void _Ready()
    {
        Camera = GetNode<WorldCamera>("Camera");
        ObjectsRoot = GetNode<Node2D>("Objects");
        Fog = GetNode<FogOverlay>("Fog");
        _chunks = new ChunkManager(GetNode<Node2D>("Ground"), ObjectsRoot);
        AddAtmosphere();
        // The unknown as parchment with a burnt rim, over the fog (ADR 0019).
        var paper = new FogPaper { Name = "FogPaper" };
        paper.Attach(Fog);
        AddChild(paper);
        if (_pending is not null)
        {
            Simulation pending = _pending;
            _pending = null;
            BindSimulation(pending);
        }
    }

    /// <summary>
    /// Shows the world of <paramref name="simulation"/> and centres the camera on its start tile. A simulation without
    /// a world (the M0 core) shows nothing. Replaces any earlier binding. May be called before the node enters the tree.
    /// </summary>
    public void Bind(Simulation simulation)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        _holder = null;
        BindSimulation(simulation);
    }

    /// <summary>Like <see cref="Bind(Simulation)"/>, and rebinds by itself when the holder's simulation is replaced (console <c>load</c>).</summary>
    public void Bind(SimulationHolder holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        _holder = holder;
        BindSimulation(holder.Current);
    }

    /// <summary>Stops showing the world and returns all chunks to the pool.</summary>
    public void Unbind()
    {
        _holder = null;
        UnbindSimulation();
    }

    /// <summary>Builds all chunks needed for the current camera view at once, refreshes the fog (tests, benchmark).</summary>
    public void BuildNow()
    {
        if (!IsBound)
        {
            return;
        }

        _chunks!.SetFar(Camera.IsLodZoom);
        _chunks.BuildAll(Camera.VisibleWorldRect);
        Fog.Refresh();
    }

    public override void _Process(double delta)
    {
        if (_holder is not null && !ReferenceEquals(_holder.Current, Simulation))
        {
            BindSimulation(_holder.Current);
        }

        if (!IsBound)
        {
            return;
        }

        _chunks!.SetFar(Camera.IsLodZoom);
        _chunks.Update(Camera.VisibleWorldRect, MaxChunkBuildsPerFrame, ChunkBuildBudgetUsec);
        Fog.Refresh();
    }

    // The atmosphere layers (ADR 0016), ordered by z against the chunk layers (ground -1000 + chunk, objects 0) and the fog (100).
    private void AddAtmosphere()
    {
        GroundFx = new Node2D { Name = "GroundFx", ZIndex = Atmosphere.GroundFxZ };
        // A canvas group: overlapping shadows of neighbouring buildings darken the ground once.
        Shadows = new CanvasGroup { Name = "Shadows" };
        Pools = new Node2D { Name = "Pools" };
        Lights = new Node2D { Name = "Lights", ZIndex = Atmosphere.AirFxZ };
        Ambient = new AmbientFx { Name = "Ambient", ZIndex = Atmosphere.AirFxZ };
        Mist = new MistOverlay { Name = "Mist", ZIndex = Atmosphere.MistZ, Visible = false };
        PostFx = new PostFx { Name = "PostFx", ZIndex = Atmosphere.PostFxZ, Camera = Camera };
        Atmosphere = new Atmosphere { Name = "Atmosphere" };
        Trails = new RaidTrailLayer { Name = "RaidTrails" };
        Column = new RaidColumnLayer { Name = "RaidColumn" };
        // The traces of the raids lie lowest of the ground effects, under the shadows and the light pools.
        GroundFx.AddChild(Trails);
        GroundFx.AddChild(Shadows);
        GroundFx.AddChild(Pools);
        GroundFx.AddChild(Ambient.Ground);
        AddChild(GroundFx);
        MoveChild(GroundFx, ObjectsRoot.GetIndex());
        AddChild(Lights);
        AddChild(Ambient);
        // Step 3b (VIS-25): the dust and the column of a raid coming show over the fog's parchment (z 101), under the grade.
        AddChild(Ambient.Haze);
        AddChild(Column);
        AddChild(Mist);
        MoveChild(Mist, Fog.GetIndex());
        AddChild(PostFx);
        AddChild(Atmosphere);
        Ambient.Attach(this);
        Trails.Attach(this);
        Column.Attach(this);
        Atmosphere.Attach(this);
    }

    private void BindSimulation(Simulation simulation)
    {
        if (_chunks is null)
        {
            // Bound before entering the tree: finish in _Ready.
            _pending = simulation;
            return;
        }

        UnbindSimulation();
        Simulation = simulation;
        GameWorld? world = simulation.World;
        if (world is null)
        {
            GD.Print("WorldView: the simulation has no world; nothing to show.");
            return;
        }

        if (!WorldArt.TryGetShared(out WorldArt art, out string error))
        {
            GD.PushError($"WorldView: {error}");
            Simulation = null;
            return;
        }

        _chunks!.Bind(world, art, simulation);
        Fog.Bind(world, art);
        Mist.Bind(Fog, world.Size);
        Ambient.Clear();
        Trails.Clear();
        Camera.SetMap(world.Size, new Vector2I(world.Map.Start.X, world.Map.Start.Y));
        Camera.MakeCurrent();
        Camera.CenterOnTile(world.Map.Start.X, world.Map.Start.Y);
    }

    private void UnbindSimulation()
    {
        _pending = null;
        _chunks?.Unbind();
        Fog?.Unbind();
        Mist?.Unbind();
        Ambient?.Clear();
        Trails?.Clear();
        Simulation = null;
    }
}
