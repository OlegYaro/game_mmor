using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Fog;
using Core.Siege;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Q16 (VIS-24): a gate that breaks and a wall or tower that is breached fall as a picture. A copy of the building's sprite (and of a
/// tower's front parapet) leans from its foot, sinks into the dust and fades (<see cref="CollapseFx"/>) while dust bursts fly; the
/// building's own sprite hides at once. A breached wall or tower is left to the wear's rubble (<c>SiegeLayer.Works</c>); a broken gate
/// gets the same heap of stones on its tiles and stays hidden until it is whole again. Decoration over Core's events: nothing here
/// changes the game.
/// </summary>
public partial class SiegeLayer
{
    private readonly List<Falling> _falling = [];
    private readonly Dictionary<EntityId, WearMark> _gatePiles = [];

    /// <summary>Falls started since binding (smoke tests).</summary>
    public int CollapsesStarted { get; private set; }

    /// <summary>Why the last break seen drew no fall (empty when it fell; smoke tests report it).</summary>
    public string LastCollapseMiss { get; private set; } = string.Empty;

    /// <summary>Copies of buildings falling now.</summary>
    public int FallingCount => _falling.Count;

    /// <summary>Broken gates drawn as a heap of stones now.</summary>
    public int GatePileCount => _gatePiles.Count;

    // The building layer the sprites are copied from: the one beside this layer's own game (another game's may still be in the tree
    // while it is freed), else the first in the tree. Found once.
    private BuildingLayer? BuildingLayerNow()
    {
        if (_buildingLayer is not null && IsInstanceValid(_buildingLayer) && _buildingLayer.IsInsideTree())
        {
            return _buildingLayer;
        }

        _buildingLayer = null;
        for (Node? node = GetParent(); node is not null && _buildingLayer is null; node = node.GetParent())
        {
            _buildingLayer = node.GetNodeOrNull<BuildingLayer>("BuildingLayer");
        }

        _buildingLayer ??= GetTree()?.Root.FindChild("BuildingLayer", true, false) as BuildingLayer;
        return _buildingLayer;
    }

    // A gate broken or a wall or tower breached in sight: its copy starts to fall, dust flies, a gate leaves its heap.
    private void StartCollapse(GameWorld world, CombatEvent e)
    {
        EntityId id = e.Subject;
        LastCollapseMiss = Root is null ? "no objects root"
            : BuildingLayerNow() is not { } found ? "no building layer"
            : found.SpriteOf(id) is not { Visible: true } ? "no visible sprite"
            : !world.Buildings.TryGet(id, out Building seen) ? "no building"
            : world.Fog.GetState(seen.X, seen.Y) == FogState.Unknown ? "in the fog"
            : string.Empty;
        if (LastCollapseMiss.Length > 0 || Root is not { } root || _buildingLayer is not { } layer || layer.SpriteOf(id) is not { } body
            || !world.Buildings.TryGet(id, out Building building))
        {
            return;
        }

        int side = CollapseFx.SideOf(building.X, building.Y);
        var falling = new Falling(side);
        falling.Add(CopyOf(root, body));
        if (layer.FrontOf(id) is { Visible: true } front)
        {
            falling.Add(CopyOf(root, front));
        }

        _falling.Add(falling);
        Show(id, visible: false);
        CollapsesStarted++;

        BuildingDef def = Construction.DefOf(_sim!.Content, building);
        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        Vector2 middle = BuildingGeometry.TileTop(_art!, world, building.X + ((width - 1) / 2), building.Y + ((height - 1) / 2));
        for (int i = 0; i < CollapseFx.DustBursts; i++)
        {
            Debris(middle + new Vector2((i - 1) * 8f, -4f * i));
        }

        if (e.Kind == CombatEventKind.GateBroken && !_gatePiles.ContainsKey(id) && _worksArt.TryGetValue(RubbleArtId, out (AtlasCell Cell, Texture2D Atlas) rubble))
        {
            var pile = new WearMark { Wear = WallWear.Breached, Owner = id };
            for (int y = building.Y; y < building.Y + height; y++)
            {
                for (int x = building.X; x < building.X + width; x++)
                {
                    pile.Add(NewWorksSprite(root, "GateRubble", rubble.Atlas), rubble.Cell, x, y);
                }
            }

            _gatePiles[id] = pile;
        }
    }

    private static Sprite2D CopyOf(Node2D root, Sprite2D sprite)
    {
        var copy = new Sprite2D
        {
            Name = "Collapse",
            Texture = sprite.Texture,
            Centered = false,
            RegionEnabled = sprite.RegionEnabled,
            RegionRect = sprite.RegionRect,
            Offset = sprite.Offset,
            FlipH = sprite.FlipH,
            Position = sprite.Position,
            Modulate = sprite.Modulate,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        root.AddChild(copy);
        return copy;
    }

    // The falling copies lean, sink and fade; a broken gate keeps its heap and its own sprite hidden until it is whole again.
    private void UpdateCollapses(GameWorld world, double delta)
    {
        for (int i = _falling.Count - 1; i >= 0; i--)
        {
            Falling f = _falling[i];
            f.Age += delta;
            (double tilt, double sink, double alpha) = CollapseFx.At(f.Age, f.Side);
            for (int k = 0; k < f.Sprites.Count; k++)
            {
                Sprite2D sprite = f.Sprites[k];
                if (!IsInstanceValid(sprite))
                {
                    continue;
                }

                sprite.RotationDegrees = (float)tilt;
                sprite.Position = f.From[k] + new Vector2(0, (float)sink);
                sprite.Modulate = sprite.Modulate with { A = (float)alpha };
            }

            if (f.Age >= CollapseFx.Seconds)
            {
                f.Free();
                _falling.RemoveAt(i);
            }
        }

        UpdateGatePiles(world);
    }

    private readonly List<EntityId> _wholeAgain = [];

    private void UpdateGatePiles(GameWorld world)
    {
        _wholeAgain.Clear();
        foreach ((EntityId id, WearMark pile) in _gatePiles)
        {
            bool broken = !world.Buildings.Has(id) || (world.Durabilities.TryGet(id, out Durability d) && d.Hp == 0);
            if (!broken)
            {
                _wholeAgain.Add(id);
                continue;
            }

            Sprite2D? body = _buildingLayer?.SpriteOf(id);
            float sortY = body?.Position.Y ?? 0f;
            foreach (WearSprite part in pile.Parts)
            {
                Vector2 centre = BuildingGeometry.TileTop(_art!, world, part.X, part.Y);
                float y = body is null ? centre.Y : sortY + SortNudge;
                part.Sprite.RegionRect = CellAnimation.FrameRegion(part.Cell, 0);
                part.Sprite.Position = new Vector2(centre.X, y);
                part.Sprite.Offset = new Vector2(-part.Cell.Origin.X, centre.Y - y - part.Cell.Origin.Y);
                part.Sprite.Visible = true;
            }

            Show(id, visible: false);
        }

        foreach (EntityId id in _wholeAgain)
        {
            _gatePiles[id].Free();
            _gatePiles.Remove(id);
            Show(id, visible: true);
        }
    }

    private void UnbindCollapses()
    {
        foreach (Falling f in _falling)
        {
            f.Free();
        }

        _falling.Clear();
        foreach ((EntityId id, WearMark pile) in _gatePiles)
        {
            pile.Free();
            Show(id, visible: true);
        }

        _gatePiles.Clear();
        CollapsesStarted = 0;
    }

    // One falling building: its copies (the body, a tower's front parapet), where they stood and how long they have fallen.
    private sealed class Falling(int side)
    {
        public int Side { get; } = side;

        public double Age { get; set; }

        public List<Sprite2D> Sprites { get; } = [];

        public List<Vector2> From { get; } = [];

        public void Add(Sprite2D sprite)
        {
            Sprites.Add(sprite);
            From.Add(sprite.Position);
        }

        public void Free()
        {
            foreach (Sprite2D sprite in Sprites)
            {
                if (IsInstanceValid(sprite))
                {
                    sprite.QueueFree();
                }
            }

            Sprites.Clear();
            From.Clear();
        }
    }
}
