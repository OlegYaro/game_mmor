using Core.Economy;

namespace Game.Advice;

/// <summary>A storage toast to show (<see cref="StorageAlerts.Observe"/>).</summary>
public enum StorageAlert
{
    /// <summary>Nothing to say.</summary>
    None = 0,

    /// <summary>The fill crossed <see cref="AdvisorAlerts.StorageWarnPermille"/>: almost full.</summary>
    AlmostFull = 1,

    /// <summary>The fill reached <see cref="AdvisorAlerts.StorageFullPermille"/>: full, the residents will stand with their loads.</summary>
    Full = 2,
}

/// <summary>
/// The storage fill's colour and toasts (wave 1a, UI-006, UI-007): amber from the warning share, red at the full share; a toast
/// when the fill crosses either line upwards — by the event, not once a day per item — and again only after it fell below the
/// rearm share (no flicker at the line), never two within <see cref="AdvisorAlerts.StorageToastGapSeconds"/> real seconds (a held
/// toast comes once the gap passed, if the fill is still up). The first look at a game is silent: a loaded full storage is red at
/// once, without a toast. Godot-free (tested).
/// </summary>
public sealed class StorageAlerts
{
    private readonly AdvisorAlerts _data;
    private bool _primed;
    private bool _warnArmed = true;
    private bool _fullArmed = true;
    private double _lastToast = double.NegativeInfinity;

    /// <summary>Creates the alerts with the thresholds of <paramref name="data"/>.</summary>
    public StorageAlerts(AdvisorAlerts data) => _data = data ?? throw new ArgumentNullException(nameof(data));

    /// <summary>The colour of the storage slot: <see cref="StockLevel.Low"/> (amber) from the warning share, <see cref="StockLevel.None"/> (red) at the full share.</summary>
    public StockLevel LevelOf(StorageFill fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        return fill.Capacity == 0 ? StockLevel.Normal
            : fill.Permille >= _data.StorageFullPermille ? StockLevel.None
            : fill.Permille >= _data.StorageWarnPermille ? StockLevel.Low
            : StockLevel.Normal;
    }

    /// <summary>
    /// The warning about one storage that holds <paramref name="used"/> of <paramref name="capacity"/> items (step 2 wave 2.3г, the
    /// storage's card): <see cref="StorageAlert.Full"/> at the full share, <see cref="StorageAlert.AlmostFull"/> from the warning
    /// share (90 %), else <see cref="StorageAlert.None"/>.
    /// </summary>
    public static StorageAlert WarningOf(AdvisorAlerts data, int used, int capacity)
    {
        ArgumentNullException.ThrowIfNull(data);
        int permille = capacity <= 0 ? 0 : (int)Math.Min(1000, (long)used * 1000 / capacity);
        return capacity <= 0 ? StorageAlert.None
            : permille >= data.StorageFullPermille ? StorageAlert.Full
            : permille >= data.StorageWarnPermille ? StorageAlert.AlmostFull
            : StorageAlert.None;
    }

    /// <summary>Forgets what was said (a new game or a load): the next look is silent again.</summary>
    public void Reset()
    {
        _primed = false;
        _warnArmed = true;
        _fullArmed = true;
        _lastToast = double.NegativeInfinity;
    }

    /// <summary>Looks at <paramref name="fill"/> at <paramref name="now"/> real seconds; returns the toast to show, if any.</summary>
    public StorageAlert Observe(StorageFill fill, double now)
    {
        ArgumentNullException.ThrowIfNull(fill);
        int permille = fill.Capacity == 0 ? 0 : fill.Permille;
        if (permille < _data.StorageRearmPermille)
        {
            _warnArmed = true;
            _fullArmed = true;
        }

        if (!_primed)
        {
            // What is true at the first look was not "news": it is not toasted (the slot's colour shows it).
            _primed = true;
            _fullArmed &= permille < _data.StorageFullPermille;
            _warnArmed &= permille < _data.StorageWarnPermille;
            return StorageAlert.None;
        }

        bool gapPassed = now - _lastToast >= _data.StorageToastGapSeconds;
        if (permille >= _data.StorageFullPermille && _fullArmed && gapPassed)
        {
            _fullArmed = false;
            _warnArmed = false;
            _lastToast = now;
            return StorageAlert.Full;
        }

        if (permille >= _data.StorageWarnPermille && permille < _data.StorageFullPermille && _warnArmed && gapPassed)
        {
            _warnArmed = false;
            _lastToast = now;
            return StorageAlert.AlmostFull;
        }

        return StorageAlert.None;
    }
}
