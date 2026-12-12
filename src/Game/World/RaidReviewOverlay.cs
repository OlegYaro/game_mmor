using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;

namespace Game.World;

/// <summary>
/// The review of a raid laid over the town (step 3b, wave 3б.16, A2-29, «Разбор набега»; <see cref="RaidReview"/>): red arrows along the raiders' way in
/// the town, a sack where the loot went from, blue dots where the defenders stand, a numbered green ring at every tip. It shows by itself after each of
/// the first <see cref="AutoRaids"/> raids and for <see cref="ShowSeconds"/> seconds, and by the button «Разбор» in the letter of a raid's end; a click
/// anywhere or «Закрыть» on its card takes it away. Everything comes from Core; the overlay draws and times it. Add it to the
/// <see cref="WorldView"/> with <see cref="Attach"/>.
/// </summary>
public partial class RaidReviewOverlay : Node2D
{
    /// <summary>How long it stays when it shows by itself [на глаз, a show number, not balance].</summary>
    public const float ShowSeconds = 30f;

    /// <summary>It shows by itself after this many first raids [на глаз, the plan's «первые три нападения»].</summary>
    public const int AutoRaids = 3;

    private static readonly Color _arrow = new(0.92f, 0.22f, 0.18f, 0.95f);
    private static readonly Color _arrowEdge = new(0.25f, 0.04f, 0.03f, 0.9f);
    private static readonly Color _sack = new(0.86f, 0.66f, 0.28f, 1f);
    private static readonly Color _sackEdge = new(0.32f, 0.2f, 0.06f, 1f);
    private static readonly Color _defender = new(0.35f, 0.65f, 1f, 0.95f);
    private static readonly Color _tip = new(0.4f, 0.95f, 0.5f, 0.98f);

    private WorldView? _view;
    private RaidReviewCard? _card;
    private float _left;
    private long _seenEnd = -2;
    private int _raids;
    private bool _wasHidden;
    private bool _deferred;

    /// <summary>The review drawn, or null.</summary>
    public RaidReview? Review { get; private set; }

    /// <summary>True while the review is drawn.</summary>
    public bool IsShowing => Review is not null;

    /// <summary>Seconds left before it goes by itself.</summary>
    public float SecondsLeft => _left;

    /// <summary>True while the battle mode, the world map or a journey hides it (set by the game root); the time does not run then.</summary>
    public Func<bool>? HiddenWhen { get; set; }

    /// <summary>
    /// Step 4 wave 4.1 (P-324): true while the review must not show by itself — the trail's sign is on the screen (set by the game root).
    /// A raid's end seen then waits and shows once it turns false; «Разбор» in the letter is not held up.
    /// </summary>
    public Func<bool>? DeferWhen { get; set; }

    /// <summary>A review that showed by itself is waiting for <see cref="DeferWhen"/> to turn false.</summary>
    public bool IsDeferred => _deferred;

    /// <summary>A tip's «Построить здесь» was pressed: the game root opens the shelf and shows the place.</summary>
    public event Action<ReviewTip>? BuildRequested;

    /// <summary>Connects the overlay to the world view and the card; returns itself.</summary>
    public RaidReviewOverlay Attach(WorldView view, RaidReviewCard card)
    {
        _view = view;
        _card = card;
        Name = "RaidReviewOverlay";
        ZIndex = Atmosphere.OverFogZ;
        card.CloseRequested += Dismiss;
        card.BuildRequested += tip => BuildRequested?.Invoke(tip);
        return this;
    }

    /// <summary>
    /// Shows the review of the last raid now (the letter's «Разбор»); false when there is none to show.
    /// </summary>
    public bool ShowLast()
    {
        if (_view?.Simulation is not { World: { } world } sim || RaidReview.Of(sim, world.Factions.LastRaid) is not { } review)
        {
            return false;
        }

        Present(review);
        return true;
    }

    /// <summary>True while a raid has ended that the review can tell about.</summary>
    public bool HasLast => _view?.Simulation is { World: { } world } && world.Factions.LastRaid is not null;

    /// <summary>Draws <paramref name="review"/> and shows its card for <see cref="ShowSeconds"/>.</summary>
    public void Present(RaidReview review)
    {
        Review = review;
        _left = ShowSeconds;
        _card?.Present(review);
        QueueRedraw();
    }

    /// <summary>Takes the review away.</summary>
    public void Dismiss()
    {
        Review = null;
        _left = 0;
        _card?.Dismiss();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        Poll();
        if (Review is null)
        {
            return;
        }

        bool hidden = HiddenWhen?.Invoke() == true;
        if (_card is not null)
        {
            _card.Visible = !hidden;
        }

        // Step 3b wave 3б.17: a scene of the clues plays over the same moment: the arrows wait for it (and the clock), then lie over the town again.
        if (hidden != _wasHidden)
        {
            _wasHidden = hidden;
            QueueRedraw();
        }

        if (hidden)
        {
            return;
        }

        _left -= (float)delta;
        if (_left <= 0f)
        {
            Dismiss();
            return;
        }

        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Review is not null && HiddenWhen?.Invoke() != true && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Dismiss();
        }
    }

    // A raid that ended since the last look shows its review while it is among the first AutoRaids; the first look (a game just loaded) only counts.
    private void Poll()
    {
        if (_view?.Simulation is not { World: { } world })
        {
            return;
        }

        long end = world.Factions.LastRaid?.EndTick ?? -1;
        if (_seenEnd == -2)
        {
            _seenEnd = end;
            _raids = RaidsEnded(world);
            return;
        }

        if (end != _seenEnd)
        {
            _seenEnd = end;
            _raids++;
            _deferred |= _raids <= AutoRaids && end >= 0;
        }

        // Step 4 wave 4.1 (P-324): the review that shows by itself waits while the trail's sign is on the screen, and while the overlay is
        // hidden (a battle: the sign is hidden then too, and both would come back together).
        if (_deferred && HiddenWhen?.Invoke() != true && DeferWhen?.Invoke() != true)
        {
            _deferred = false;
            ShowLast();
        }
    }

    // The raids that ended on the player, by the faction events kept (a raid broken with some of it fled ends in two events of one tick).
    private static int RaidsEnded(GameWorld world) =>
        world.FactionEvents.Where(e => e.Kind is FactionEventKind.RaidRepelled or FactionEventKind.RaidRetreated or FactionEventKind.RaidDefeated)
            .Select(e => e.Tick).Distinct().Count();

    public override void _Draw()
    {
        if (_wasHidden || Review is not { } review || _view?.Simulation?.World is not { } world || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return;
        }

        Vector2 At(int tile) => BuildingGeometry.TileTop(art, world, tile % world.Size, tile / world.Size);
        for (int i = 1; i < review.Path.Count; i++)
        {
            Arrow(At(review.Path[i - 1]), At(review.Path[i]));
        }

        DrawCircle(At(review.Path[0]), 7f, _arrowEdge);
        DrawCircle(At(review.Path[0]), 5f, _arrow);
        foreach (int tile in review.Loot)
        {
            Vector2 c = At(tile) + new Vector2(0, -20);
            DrawCircle(c, 11f, _sackEdge);
            DrawCircle(c, 9f, _sack);
            DrawLine(c + new Vector2(-4, -9), c + new Vector2(4, -9), _sackEdge, 3f);
        }

        foreach (int tile in review.Defenders)
        {
            Vector2 c = At(tile) + new Vector2(0, -6);
            DrawCircle(c, 4.5f, _arrowEdge);
            DrawCircle(c, 3.5f, _defender);
        }

        Font font = ThemeDB.FallbackFont;
        for (int i = 0; i < review.Tips.Count; i++)
        {
            Vector2 c = At(review.Tips[i].Tile);
            DrawCircle(c, 15f, new Color(0.04f, 0.12f, 0.05f, 0.75f));
            DrawArc(c, 16f, 0f, Mathf.Tau, 32, _arrowEdge, 6f);
            DrawArc(c, 16f, 0f, Mathf.Tau, 32, _tip, 3.5f);
            string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            DrawString(font, c + new Vector2(-6, 8), number, HorizontalAlignment.Left, -1, 22, _tip);
        }
    }

    // A thick line with a head at its end.
    private void Arrow(Vector2 from, Vector2 to)
    {
        DrawLine(from, to, _arrowEdge, 6f);
        DrawLine(from, to, _arrow, 3.5f);
        Vector2 way = to - from;
        if (way.LengthSquared() < 1f)
        {
            return;
        }

        Vector2 back = -way.Normalized() * 10f;
        Vector2 side = new Vector2(-back.Y, back.X) * 0.5f;
        DrawColoredPolygon([to, to + back + side, to + back - side], _arrow);
    }
}
