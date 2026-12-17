using Godot;

namespace Game.World;

/// <summary>
/// The flag of the player's family over a finished town hall, tower or gate (step 4 wave 4.8, VIS-15): a child of the building's sprite, on a
/// pole standing on the sprite's top edge in the middle, waving in <see cref="FamilyShield.FlagFrames"/> frames. Only the look.
/// </summary>
public partial class FamilyFlag : Node2D
{
    /// <summary>Seconds one frame of the wave stays.</summary>
    public const double FrameSeconds = 0.25;

    /// <summary>Pixels of the pole over the sprite's top edge.</summary>
    public const float Pole = 12f;

    /// <summary>Pixels under the roof's apex the pole's foot stands, so the flag covers the building's own small pennant.</summary>
    public const float Sink = 8f;

    private int _frame = -1;
    private FamilyArms _arms;

    /// <summary>The arms flown.</summary>
    public FamilyArms Arms
    {
        get => _arms;
        set
        {
            if (!_arms.Equals(value))
            {
                _arms = value;
                QueueRedraw();
            }
        }
    }

    /// <summary>
    /// Puts the pole on the roof of <paramref name="sprite"/>: the topmost opaque pixels of its frame (the cell's rectangle is padded with
    /// clear pixels, so its edge is no roof), the pole's foot <see cref="Sink"/> pixels under the apex so the flag stands where the
    /// building's own pennant is and covers it.
    /// </summary>
    public void PlaceOn(Sprite2D sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        Vector2 apex = ApexOf(sprite);
        if (sprite.FlipH)
        {
            apex.X = sprite.RegionRect.Size.X - apex.X; // a mirrored frame draws column px at width - 1 - px
        }

        Position = sprite.Offset + apex + new Vector2(0, Sink);
    }

    // The apex of a frame as pixels from its rectangle's top left: the mean column of the first opaque rows, the first opaque row.
    private static Vector2 ApexOf(Sprite2D sprite)
    {
        Rect2 region = sprite.RegionRect;
        var key = (sprite.Texture?.GetInstanceId() ?? 0UL, region);
        if (_apexes.TryGetValue(key, out Vector2 cached))
        {
            return cached;
        }

        Vector2 apex = new(region.Size.X / 2f, 0);
        ulong id = sprite.Texture?.GetInstanceId() ?? 0UL;
        if (!_images.TryGetValue(id, out Image? image))
        {
            image = sprite.Texture?.GetImage(); // one copy of the atlas, kept
            _images[id] = image;
        }

        if (image is not null)
        {
            int x0 = (int)region.Position.X;
            int y0 = (int)region.Position.Y;
            int width = (int)region.Size.X;
            int height = (int)region.Size.Y;
            for (int row = 0; row < height; row++)
            {
                int count = 0;
                int sum = 0;
                for (int col = 0; col < width; col++)
                {
                    if (image.GetPixel(x0 + col, y0 + row).A > 0.5f)
                    {
                        count++;
                        sum += col;
                    }
                }

                if (count > 0)
                {
                    apex = new Vector2((float)sum / count, row);
                    break;
                }
            }
        }

        _apexes[key] = apex;
        return apex;
    }

    private static readonly Dictionary<(ulong Texture, Rect2 Region), Vector2> _apexes = [];
    private static readonly Dictionary<ulong, Image?> _images = [];

    public override void _Process(double delta)
    {
        int frame = (int)(Time.GetTicksMsec() / (FrameSeconds * 1000.0)) % FamilyShield.FlagFrames;
        if (frame != _frame)
        {
            _frame = frame;
            QueueRedraw();
        }
    }

    public override void _Draw() => FamilyShield.DrawFlag(this, Vector2.Zero, Pole, _arms, Math.Max(0, _frame));
}
