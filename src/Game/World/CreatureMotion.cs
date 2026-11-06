namespace Game.World;

/// <summary>
/// The sampling and interpolation of one drawn creature (residents and fighters), without Godot so the tests can drive it.
/// Once per Core tick the layer calls <see cref="Sample"/>: the sprite starts from where it is drawn now and heads for the
/// position of the next tick; every frame <see cref="Evaluate"/> moves it along that path. The drawn ground point, height
/// and raise are stored here (<see cref="DrawnX"/>, <see cref="DrawnLift"/>), never read back from a sprite: the sprite
/// position also holds the creature's spot in the tile and a knock-back, which would be fed into the next tick as a height
/// (the shaking of standing residents, 2026-10).
/// </summary>
public struct CreatureMotion
{
    /// <summary>Ground point x of the creature in the Core tick just sampled.</summary>
    public float SampledX { get; private set; }

    /// <summary>Ground point y of the creature in the Core tick just sampled.</summary>
    public float SampledY { get; private set; }

    /// <summary>Tile height of the creature in the Core tick just sampled.</summary>
    public float SampledLift { get; private set; }

    /// <summary>Raise (wall top, deck) of the creature in the Core tick just sampled.</summary>
    public float SampledRaise { get; private set; }

    /// <summary>Where the path of this tick starts (the drawn point, or the sampled one after a jump): ground x.</summary>
    public float PrevX { get; private set; }

    /// <summary>Where the path of this tick starts: ground y.</summary>
    public float PrevY { get; private set; }

    /// <summary>Where the path of this tick starts: tile height.</summary>
    public float PrevLift { get; private set; }

    /// <summary>Where the path of this tick starts: raise.</summary>
    public float PrevRaise { get; private set; }

    /// <summary>Where the path of this tick ends: ground x.</summary>
    public float CurX { get; private set; }

    /// <summary>Where the path of this tick ends: ground y.</summary>
    public float CurY { get; private set; }

    /// <summary>Where the path of this tick ends: tile height.</summary>
    public float CurLift { get; private set; }

    /// <summary>Where the path of this tick ends: raise.</summary>
    public float CurRaise { get; private set; }

    /// <summary>Ground x where the creature is drawn now.</summary>
    public float DrawnX { get; private set; }

    /// <summary>Ground y where the creature is drawn now.</summary>
    public float DrawnY { get; private set; }

    /// <summary>The tile height the creature is drawn at now.</summary>
    public float DrawnLift { get; private set; }

    /// <summary>The raise (a wall top, a deck) the creature is drawn at now.</summary>
    public float DrawnRaise { get; private set; }

    /// <summary>
    /// Starts a tick at the sampled point. The path starts at the drawn point (at the sampled point when <paramref name="snap"/>
    /// is set or the drawn point is further than <paramref name="snapDistance"/> pixels away) and, until <see cref="Aim"/> says
    /// otherwise, ends at the sampled point.
    /// </summary>
    public void Sample(float x, float y, float lift, float raise, bool snap, float snapDistance)
    {
        SampledX = x;
        SampledY = y;
        SampledLift = lift;
        SampledRaise = raise;
        float dx = DrawnX - x;
        float dy = DrawnY - y;
        if (snap || (dx * dx) + (dy * dy) > snapDistance * snapDistance)
        {
            PrevX = x;
            PrevY = y;
            PrevLift = lift;
            PrevRaise = raise;
        }
        else
        {
            PrevX = DrawnX;
            PrevY = DrawnY;
            PrevLift = DrawnLift;
            PrevRaise = DrawnRaise;
        }

        CurX = x;
        CurY = y;
        CurLift = lift;
        CurRaise = raise;
    }

    /// <summary>Sets where the path of this tick ends (the position the creature will have on the next tick).</summary>
    public void Aim(float x, float y, float lift, float raise)
    {
        CurX = x;
        CurY = y;
        CurLift = lift;
        CurRaise = raise;
    }

    /// <summary>Puts both the sampled point and the end of the path at the given point (a tower deck).</summary>
    public void Place(float x, float y, float lift, float raise)
    {
        SampledX = CurX = x;
        SampledY = CurY = y;
        SampledLift = CurLift = lift;
        SampledRaise = CurRaise = raise;
    }

    /// <summary>Makes the path start at the given point (a jump to a deck).</summary>
    public void StartAt(float x, float y, float lift, float raise)
    {
        PrevX = x;
        PrevY = y;
        PrevLift = lift;
        PrevRaise = raise;
    }

    /// <summary>Replaces the ground part of the path (the wandering of a farmer over its field); the raise stays.</summary>
    public void Walk(float fromX, float fromY, float fromLift, float toX, float toY, float toLift)
    {
        PrevX = fromX;
        PrevY = fromY;
        PrevLift = fromLift;
        CurX = toX;
        CurY = toY;
        CurLift = toLift;
    }

    /// <summary>Makes the path a single point, the sampled one (after binding, tests: no interpolation).</summary>
    public void Jump()
    {
        PrevX = CurX = SampledX;
        PrevY = CurY = SampledY;
        PrevLift = CurLift = SampledLift;
        PrevRaise = CurRaise = SampledRaise;
    }

    /// <summary>Moves the drawn point to <paramref name="alpha"/> (0 to 1) of the path.</summary>
    public void Evaluate(float alpha)
    {
        DrawnX = PrevX + ((CurX - PrevX) * alpha);
        DrawnY = PrevY + ((CurY - PrevY) * alpha);
        DrawnLift = PrevLift + ((CurLift - PrevLift) * alpha);
        DrawnRaise = PrevRaise + ((CurRaise - PrevRaise) * alpha);
    }
}
