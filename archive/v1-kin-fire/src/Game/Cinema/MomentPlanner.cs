namespace Game.Cinema;

/// <summary>How the director shows a moment.</summary>
public enum Presentation
{
    /// <summary>Only a line in the chronicle.</summary>
    Chronicle = 0,

    /// <summary>The herald's strip (and the chronicle).</summary>
    Herald = 1,

    /// <summary>A letter with a seal (and the chronicle).</summary>
    Letter = 2,

    /// <summary>A scene: the camera, the bars and the title, then the letter if there is one.</summary>
    Scene = 3,
}

/// <summary>
/// The editing rules of the director (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.1): the level of each moment comes from the
/// data; the player's «Кино» setting turns scenes into letters («только письма») or both into the herald («выкл»); a scene comes
/// at most once per <see cref="CinemaTiming.SceneCooldownSeconds"/> real seconds except the first dawn, a raid at the walls and a
/// new era; newcomers are heralded while few, then only every n-th; a part a moment has no words for falls to the next lower one.
/// Godot-free (tested).
/// </summary>
public sealed class MomentPlanner
{
    private readonly CinemaFile _data;
    private double _lastScene = double.NegativeInfinity;

    /// <summary>Creates the planner with the data's defaults.</summary>
    public MomentPlanner(CinemaFile data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        Level = data.Defaults.Level;
        RaidAutoPause = data.Defaults.RaidAutoPause;
    }

    /// <summary>The player's cinema level.</summary>
    public CinemaLevel Level { get; set; }

    /// <summary>The game pauses when the messenger's letter about a raid comes.</summary>
    public bool RaidAutoPause { get; set; }

    /// <summary>Forgets the last scene, so the next one does not wait for the cooldown (review shots).</summary>
    public void ResetCooldown() => _lastScene = double.NegativeInfinity;

    /// <summary>
    /// True for the scenes the cooldown does not hold back. Step 4 wave 4.14 (A3-33): the chief's duel is one the player called himself with
    /// «Поединок», once a stronghold, and it comes in the middle of a storm whose scenes are a minute old: held back, it fell to a toast.
    /// </summary>
    public static bool IsUrgent(MomentKind kind) => kind is MomentKind.FirstDawn or MomentKind.RaidArrived or MomentKind.EraReached or MomentKind.ChiefDuel;

    /// <summary>How to show <paramref name="card"/> at <paramref name="now"/> (real seconds); a planned scene starts the cooldown.</summary>
    public Presentation Plan(MomentCard card, double now)
    {
        ArgumentNullException.ThrowIfNull(card);
        Moment m = card.Moment;
        // Step 3b wave 3б.17 (VIS-31): the word that a camp was found shares the track's kind; its level is the data's (scenes.campFoundLevel).
        var p = (Presentation)Math.Clamp(MomentText.IsCampFound(m) ? _data.Scenes.CampFoundLevel : _data.LevelOf(m.Kind), 0, CinemaFile.SceneLevel);
        if (m.Kind == MomentKind.ResidentArrived && p >= Presentation.Herald
            && m.Amount > _data.Herald.FirstResidents && m.Amount % _data.Herald.EveryResident != 0)
        {
            p = Presentation.Chronicle;
        }

        if (p == Presentation.Scene && (!card.HasTitle || Level != CinemaLevel.Full
            || (!IsUrgent(m.Kind) && now - _lastScene < _data.Timing.SceneCooldownSeconds)))
        {
            p = Presentation.Letter;
        }

        if (p == Presentation.Letter && (!card.HasLetter || Level == CinemaLevel.Off))
        {
            p = Presentation.Herald;
        }

        if (p == Presentation.Herald && card.Herald is null)
        {
            p = Presentation.Chronicle;
        }

        if (p == Presentation.Scene)
        {
            _lastScene = now;
        }

        return p;
    }

    /// <summary>True when showing <paramref name="card"/> as <paramref name="p"/> pauses the game: every scene, and the raid letter when <see cref="RaidAutoPause"/>.</summary>
    public bool Pauses(MomentCard card, Presentation p)
    {
        ArgumentNullException.ThrowIfNull(card);
        return p == Presentation.Scene || (RaidAutoPause && card.Moment.Kind == MomentKind.RaidWarning && p >= Presentation.Herald);
    }

    /// <summary>The shake trauma of <paramref name="kind"/> (none with the cinema off).</summary>
    public float TraumaOf(MomentKind kind) => Level == CinemaLevel.Off ? 0f : _data.Shake.Of(kind);
}
