using System.Globalization;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>
/// Step 3b wave 3б.3 (A2-12): the sign at the end of the raiders' trail in the town, «Следы уходят на северо-восток». One left click on it
/// sends the scout on the trail (<see cref="TrackRaidCommand"/>, the same command as «Пойти по следу» in the letter: one click of the click
/// gauge); a refusal is told in words (<see cref="TrackText.Refusal"/>) and sends nothing. It stands over the world on the unscaled screen
/// root, over the end of the trail the <see cref="RaidTrailLayer"/> draws, and is hidden while the town has no trail, the camp is found
/// already or nobody could be sent to look for it (no raid, no scouting in this game, the camp gone). Left button selects, right acts: the sign is
/// a plain button, so the right click on it does nothing.
/// </summary>
public sealed partial class TrailSign : KitButton
{
    /// <summary>Node name of the sign.</summary>
    public const string NodeName = "TrailSign";

    /// <summary>Pixels between the end of the trail and the bottom of the sign.</summary>
    private const float LiftPixels = 22f;

    /// <summary>Pixels the sign keeps from the edge of the screen when its place is near it.</summary>
    private const float EdgeMargin = 8f;

    // The reasons that take the sign away: there is nothing for a click to find out (the others are told in words when the sign is pressed).
    private static readonly string[] _hiddenFor = [Scouting.NoScouting, Scouting.NoRaid, Scouting.CampGone, Scouting.CampFound];

    private SimulationHost? _host;
    private WorldView? _view;

    /// <summary>A sign with its id.</summary>
    public TrailSign()
        : base(NodeName, ButtonKind.Secondary)
    {
        Name = NodeName;
        Visible = false;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        ClipText = false;
        Pressed += () => Press();
    }

    /// <summary>The game is paused, in a battle, on the world map or travelling: the sign is hidden (set by the game root).</summary>
    public Func<bool>? HiddenWhen { get; set; }

    /// <summary>The words of the sign as shown now (empty while it is hidden).</summary>
    public string SignText => Visible ? Text : string.Empty;

    /// <summary>Connects the sign to the game.</summary>
    public void Bind(SimulationHost host, WorldView view)
    {
        _host = host;
        _view = view;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Puts the sign where the trail ends, or hides it; public for tests and the review screenshots.</summary>
    public void Refresh()
    {
        if (!Wanted(out TownTrail town, out Vector2 world))
        {
            Visible = false;
            return;
        }

        string text = string.Format(CultureInfo.InvariantCulture, Tr("ui.trail.sign"), Tr(RaidTrailRules.SideKey(town.Side)));
        if (Text != text)
        {
            Text = text;
            ResetSize();
        }

        Rect2 screen = GetViewportRect();
        Vector2 at = _view!.Camera.WorldToScreen(world);
        // Its place is off the screen: nothing to show (the sign never floats at an edge pointing at nothing).
        if (!screen.Grow(40f).HasPoint(at))
        {
            Visible = false;
            return;
        }

        TooltipText = Tr("ui.trail.sign.tip") + "\n" + TrackText.Who(_host!.Simulation, key => Tr(key));
        Vector2 size = GetCombinedMinimumSize();
        Vector2 corner = at - new Vector2(size.X / 2f, size.Y + LiftPixels);
        corner.X = Math.Clamp(corner.X, EdgeMargin, Math.Max(EdgeMargin, screen.Size.X - size.X - EdgeMargin));
        corner.Y = Math.Clamp(corner.Y, EdgeMargin, Math.Max(EdgeMargin, screen.Size.Y - size.Y - EdgeMargin));
        Position = corner;
        Size = size;
        Visible = true;
    }

    /// <summary>
    /// What a left click on the sign does: sends the scout on the trail, or says why nobody can go (a toast); the same as pressing it. False
    /// while the sign is hidden.
    /// </summary>
    public bool Press()
    {
        if (_host is not { IsRunning: true } host || !Visible)
        {
            return false;
        }

        if (TrackText.Refusal(host.Simulation, key => Tr(key)) is { } why)
        {
            host.ShowToast(why);
            return true;
        }

        host.Send(new TrackRaidCommand());
        return true;
    }

    /// <summary>
    /// Step 4 wave 4.1 (P-324): the sign has a place on the screen now — a trail with an explored tile, something a click could find out,
    /// its place in view — whether or not the game root hides it this moment (a battle). The raid's review waits while this is true.
    /// </summary>
    public bool StandsOnScreen() =>
        Wanted(out _, out Vector2 world, ignoreHidden: true) && GetViewportRect().Grow(40f).HasPoint(_view!.Camera.WorldToScreen(world));

    // True with the trail and the world point of its end while a click on the sign could find something out.
    private bool Wanted(out TownTrail town, out Vector2 world, bool ignoreHidden = false)
    {
        town = default;
        world = default;
        if (_host is not { IsRunning: true } host || _view is not { IsBound: true, Visible: true } view || (!ignoreHidden && HiddenWhen?.Invoke() == true)
            || view.Trails.Town is not { } trail || !view.Trails.HasSign)
        {
            return false;
        }

        string? why = Scouting.WhyNotTrack(host.Simulation);
        if (why is not null && _hiddenFor.Contains(why))
        {
            return false;
        }

        town = trail;
        world = view.Trails.SignAt;
        return true;
    }
}
