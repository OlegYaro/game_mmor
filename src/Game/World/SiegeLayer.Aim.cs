using Core.Entities;
using Godot;

namespace Game.World;

// Step 4, wave 4.16 (VIS-23): the aim of the engine under the cursor, the red zones of hostile ballistas and the strength bar of a wall
// (EngineAimOverlay), a child of this layer so it follows the same binding.
public partial class SiegeLayer
{
    private EngineAimOverlay? _aim;

    /// <summary>The aim overlay, or null while the layer is not bound.</summary>
    public EngineAimOverlay? Aim => _aim;

    private void BindAim(WorldArt art)
    {
        _aim ??= new EngineAimOverlay { Name = "EngineAim" };
        if (_aim.GetParent() is null)
        {
            AddChild(_aim);
        }

        _aim.Bind(_sim!, art);
    }

    private void UnbindAim() => _aim?.Unbind();
}
