using System.Globalization;
using Core.Combat;
using Core.Economy;
using Core.Residents;
using Core.Sim;
using Game.Cinema;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// Turns resident and economy events (<see cref="GameWorld.ResidentEvents"/>, <see cref="GameWorld.EconomyEvents"/>) into toasts:
/// a newcomer, a resident who left hungry, food running low or out, the daily tax, the loot of an opened chest or ruins (K1). Events are not saved, so the node reads them
/// by <c>Sequence</c> and shows each one once; after the simulation was replaced it starts from the current sequence, so a loaded
/// game does not replay old events. The toast has one line, so messages wait in a short queue and are shown one after another
/// <see cref="GapSeconds"/> apart (the oldest is dropped when more than <see cref="QueueLimit"/> wait, a message already waiting
/// is not queued twice), and the tax is shown at most once a game day.
/// </summary>
public partial class ResidentMessages : Node
{
    /// <summary>Key of "a resident arrived".</summary>
    public const string ArrivedKey = "ui.residents.toast.arrived";

    /// <summary>Key of "a resident left hungry".</summary>
    public const string LeftHungryKey = "ui.residents.toast.left_hungry";

    /// <summary>Key of "food lasts N more days" (<c>{0}</c> is N).</summary>
    public const string FoodLowKey = "ui.residents.toast.food_low";

    /// <summary>Key of "food lasts less than a day".</summary>
    public const string FoodLastDayKey = "ui.residents.toast.food_last_day";

    /// <summary>Key of "food ran out: work slows down".</summary>
    public const string FoodShortageKey = "ui.residents.toast.food_shortage";

    /// <summary>Key of "tax: +N gold" (<c>{0}</c> is N).</summary>
    public const string TaxKey = "ui.residents.toast.tax";

    /// <summary>Key of "no storage filter takes {0}".</summary>
    public const string ItemRefusedKey = "ui.residents.toast.item_refused";

    /// <summary>Key of "every storage that takes {0} is full".</summary>
    public const string StoragesFullKey = "ui.residents.toast.storages_full";

    /// <summary>Key of "found: N gold" (<c>{0}</c> is N), the gold of an opened chest or ruins.</summary>
    public const string FoundGoldKey = "ui.poi.toast.gold";

    /// <summary>Key of "found: {0} ×{1}" (item name and count), an item of an opened chest or ruins.</summary>
    public const string FoundItemKey = "ui.poi.toast.item";

    /// <summary>Key of "no room, lost: {0} ×{1}" (item name and count): loot that fit neither the backpack nor the storages.</summary>
    public const string FoundLostKey = "ui.poi.toast.lost";

    /// <summary>Key of "{0} was killed" (a resident killed in a fight, M4).</summary>
    public const string ResidentKilledKey = "event.combat.resident_killed";

    /// <summary>Key of "the hero is down".</summary>
    public const string HeroDownedKey = "event.combat.hero_downed";

    /// <summary>Key of "the hero is back on his feet".</summary>
    public const string HeroRevivedKey = "event.combat.hero_revived";

    /// <summary>Real seconds between two toasts.</summary>
    public const double GapSeconds = 2.0;

    /// <summary>Most messages that wait for their turn.</summary>
    public const int QueueLimit = 6;

    // Far in the past, but far enough from the type's minimum for "tick - value" not to overflow.
    private const long NoTaxToast = -1_000_000_000_000L;

    private readonly List<string> _queue = [];
    private SimulationHost? _host;
    private double _cooldown;
    private Simulation? _seen;
    private long _lastResident;
    private long _lastEconomy;
    private long _lastCombat;
    private long _lastLair;
    private long _lastTaxTick = NoTaxToast;

    /// <summary>Connects the node to the host; messages are shown with <see cref="SimulationHost.ShowToast"/>.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    public override void _Process(double delta) => Poll(delta);

    /// <summary>
    /// Queues the messages of new events and shows the next waiting one when <see cref="GapSeconds"/> have passed since the
    /// last toast (called every frame with the frame time).
    /// </summary>
    public void Poll(double delta = 0)
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world)
        {
            return;
        }

        _cooldown -= delta;
        Collect(_host.Simulation, world);
        if (_queue.Count > 0 && _cooldown <= 0)
        {
            _host.ShowToast(_queue[0]);
            _queue.RemoveAt(0);
            _cooldown = GapSeconds;
        }
    }

    // Reads the events newer than the last seen sequence into the queue.
    private void Collect(Simulation sim, GameWorld world)
    {
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastResident = world.LastResidentEventSequence;
            _lastEconomy = world.LastEconomyEventSequence;
            _lastCombat = world.LastCombatEventSequence;
            _lastLair = world.LastLairEventSequence;
            _lastTaxTick = NoTaxToast;
            _queue.Clear();
            _cooldown = 0;
            return;
        }

        if (world.LastResidentEventSequence == _lastResident && world.LastEconomyEventSequence == _lastEconomy && world.LastCombatEventSequence == _lastCombat
            && world.LastLairEventSequence == _lastLair)
        {
            return;
        }

        CollectLairs(sim, world);

        foreach (ResidentEvent entry in world.ResidentEvents)
        {
            if (entry.Sequence <= _lastResident)
            {
                continue;
            }

            // Wave 1a: what the director heralds (newcomers, a hungry departure, the hero down, hunger) is not toasted twice.
            if (entry.Kind == ResidentEventKind.LeftHungry)
            {
                if (!MomentDirector.Covers(MomentKind.ResidentLeftHungry))
                {
                    Enqueue(LeftHungryKey);
                }
            }
            else if (entry.Kind == ResidentEventKind.Arrived && MomentDirector.Covers(MomentKind.ResidentArrived))
            {
                // The director heralds it, or toasts it itself once the herald keeps quiet about newcomers.
            }
            else if (entry.Kind is ResidentEventKind.Arrived or ResidentEventKind.Spawned)
            {
                Enqueue(ArrivedKey);
            }
            else if (entry.Kind == ResidentEventKind.Killed)
            {
                Enqueue(string.Format(CultureInfo.InvariantCulture, Tr(ResidentKilledKey), string.IsNullOrEmpty(entry.Name) ? "?" : entry.Name));
            }
            else if (entry.Kind == ResidentEventKind.ProfessionChanged && entry.Change is ProfessionChange.Want or ProfessionChange.Assigned or ProfessionChange.Released or ProfessionChange.Staffed)
            {
                // Wave 1b: "Farmer Eilin is a stonemason now (as you wanted)". A change the player made by hand in the residents
                // window or the picker is not toasted again.
                // A trade on its automatic want (farmers: one per six residents) says so instead of "as you wanted".
                int trade = sim.Content.Labor.WantIndexOf(entry.Profession);
                string key = entry.Change == ProfessionChange.Want && trade >= 0 && Core.Residents.Wants.IsAuto(sim, trade)
                    ? "ui.event.trade.auto"
                    : "ui.event.trade." + entry.Change.ToString().ToLowerInvariant();
                Enqueue(string.Format(CultureInfo.InvariantCulture, Tr(key),
                    Tr("profession." + entry.FormerProfession + ".name"), string.IsNullOrEmpty(entry.Name) ? "?" : entry.Name,
                    Tr("profession." + entry.Profession + ".name").ToLowerInvariant()));
            }
        }

        foreach (CombatEvent entry in world.CombatEvents)
        {
            if (entry.Sequence <= _lastCombat)
            {
                continue;
            }

            if (entry.Kind == CombatEventKind.HeroDowned)
            {
                if (!MomentDirector.Covers(MomentKind.HeroDowned))
                {
                    Enqueue(HeroDownedKey);
                }
            }
            else if (entry.Kind == CombatEventKind.HeroRevived)
            {
                Enqueue(HeroRevivedKey);
            }
            else if (entry.Kind == CombatEventKind.OutOfAmmo && entry.Tick - _lastNoArrowsTick >= TicksPerDay(sim) / 4)
            {
                // Wave 3 (К10): the archers stand without boards for arrows; at most every six game hours.
                _lastNoArrowsTick = entry.Tick;
                Enqueue("ui.residents.toast.no_arrows");
            }
        }

        foreach (EconomyEvent entry in world.EconomyEvents)
        {
            if (entry.Sequence <= _lastEconomy)
            {
                continue;
            }

            switch (entry.Kind)
            {
                case EconomyEventKind.FoodShortage when !MomentDirector.Covers(MomentKind.FoodShortage):
                    Enqueue(FoodShortageKey);
                    break;
                case EconomyEventKind.FoodLow:
                    Enqueue(entry.DaysLeft > 0 ? Format(FoodLowKey, entry.DaysLeft) : FoodLastDayKey);
                    break;
                case EconomyEventKind.ItemRefused:
                    Enqueue(FormatItem(sim, ItemRefusedKey, entry.Item));
                    break;
                case EconomyEventKind.StoragesFull when !AllStoragesFull(sim):
                    // Wave 1a (UI-007): when every stack is in use the storage slot is red and its own toast said so; the
                    // per-item toast stays for the rest (a full storage of one kind while others have room).
                    Enqueue(FormatItem(sim, StoragesFullKey, entry.Item));
                    break;
                case EconomyEventKind.Found:
                    if (!MomentDirector.Covers(MomentKind.Found))
                    {
                        Enqueue(entry.Item == FoodSupply.TaxItem ? Format(FoundGoldKey, entry.Amount) : FormatItem(sim, FoundItemKey, entry.Item, entry.Amount));
                    }

                    if (entry.Lost > 0)
                    {
                        Enqueue(FormatItem(sim, FoundLostKey, entry.Item, entry.Lost));
                    }

                    break;
                case EconomyEventKind.Firewood when entry.Lost > 0 && !MomentDirector.Covers(MomentKind.ColdHouses):
                    Enqueue(Format("ui.residents.toast.cold", entry.Lost));
                    break;
                case EconomyEventKind.Feast when entry.Amount == 0 && entry.Lost > 0:
                    // Wave 3 (К13): a feast the treasury could not pay is not held: say why.
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.toast.no_feast"), Tr("building." + entry.Item + ".name"), entry.Lost));
                    break;
                case EconomyEventKind.Feast when entry.Amount > 0 && !MomentDirector.Covers(MomentKind.Feast):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.toast.feast"), Tr("building." + entry.Item + ".name"), entry.Amount));
                    break;
                case EconomyEventKind.SeasonBegan when entry.Item == "winter" && !MomentDirector.Covers(MomentKind.WinterCame):
                    Enqueue(Format("ui.residents.toast.winter", entry.DaysLeft));
                    break;
                case EconomyEventKind.SeasonBegan when entry.Item == "autumn":
                    // A season ahead: the winter is coming (no herald for the autumn itself).
                    Enqueue(Format("ui.residents.toast.autumn", entry.DaysLeft));
                    break;
                case EconomyEventKind.Wages when entry.Lost > 0:
                    Enqueue(Format("ui.residents.toast.unpaid", entry.Lost));
                    break;
                case EconomyEventKind.Tax when entry.Amount > 0 && entry.Tick - _lastTaxTick >= TicksPerDay(sim):
                    _lastTaxTick = entry.Tick;
                    Enqueue(Format(TaxKey, entry.Amount));
                    WarnOfWages(sim);
                    break;
            }
        }

        _lastResident = world.LastResidentEventSequence;
        _lastEconomy = world.LastEconomyEventSequence;
        _lastCombat = world.LastCombatEventSequence;
    }

    // Wave 4 (Q9): the places of power. The guard coming out is always toasted (the player walked into it); the rest only when
    // the director does not speak of it (herald, letter).
    private void CollectLairs(Simulation sim, GameWorld world)
    {
        foreach (Core.Loot.LairEvent e in world.LairEvents)
        {
            if (e.Sequence <= _lastLair)
            {
                continue;
            }

            string name = e.Point >= 0 && Core.Loot.LairSites.IsLair(sim, e.Point) ? LairText.KindName(this, Core.Loot.LairSites.KindOf(sim, e.Point).Id) : string.Empty;
            switch (e.Kind)
            {
                case Core.Loot.LairEventKind.GuardSeen when e.Point >= 0 && Core.Loot.LairSites.IsLair(sim, e.Point):
                    Core.Loot.LairInfo info = Core.Loot.LairSites.Describe(sim, e.Point);
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.seen"), name, LairText.Guard(this, info), LairText.Estimate(this, info.Estimate)));
                    break;
                case Core.Loot.LairEventKind.Taken when !MomentDirector.Covers(MomentKind.LairTaken):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.taken"), name, e.Amount));
                    break;
                case Core.Loot.LairEventKind.CaptiveFreed when !MomentDirector.Covers(MomentKind.LairCaptive):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.captive_freed"), Tr("profession." + e.Name + ".name")));
                    break;
                case Core.Loot.LairEventKind.CaptiveLeft when !MomentDirector.Covers(MomentKind.LairCaptive):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.captive_left"), Tr("profession." + e.Name + ".name")));
                    break;
                case Core.Loot.LairEventKind.AttackWarned when !MomentDirector.Covers(MomentKind.LairThreat):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.warned"), name, e.Amount));
                    break;
                case Core.Loot.LairEventKind.Attacked when !MomentDirector.Covers(MomentKind.LairThreat):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.attacked"), name, e.Amount));
                    break;
                case Core.Loot.LairEventKind.Defended when !MomentDirector.Covers(MomentKind.LairDefended):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.defended"), name));
                    break;
                case Core.Loot.LairEventKind.Plundered when !MomentDirector.Covers(MomentKind.LairPlundered):
                    Enqueue(string.Format(CultureInfo.InvariantCulture, Tr("ui.lair.toast.plundered"), name, e.Amount));
                    break;
            }
        }

        _lastLair = world.LastLairEventSequence;
    }

    // True when every stack of the main storages holds something (the top bar's storage slot is red then).
    private static bool AllStoragesFull(Simulation sim)
    {
        StorageFill fill = StorageFill.Capture(sim);
        return fill.Capacity > 0 && fill.Used >= fill.Capacity;
    }

    // Ticks in one game day, from the time balance.
    private static long TicksPerDay(Simulation sim) => (long)sim.Content.Time.TicksPerSecond * sim.Content.Time.RealMinutesPerGameDay * 60;

    // The toast host translates what it is given; a text with a number is translated and filled in here (it is a few seconds old at most).
    private string Format(string key, int value) => string.Format(CultureInfo.InvariantCulture, Tr(key), value);

    // Wave 3: the tick of the last "no arrows" toast (archers shoot every few ticks; one word is enough).
    private long _lastNoArrowsTick = long.MinValue / 2;

    // Wave 3 (К8, P-78): a morning's warning that the treasury will not pay the soldiers in a few days (they would grumble).
    private void WarnOfWages(Core.Sim.Simulation sim)
    {
        int days = ArmyMorale.DaysUntilUnpaid(sim);
        if (days > 0 && sim.Content.Economy.Army is { } army && days <= army.WarnDays)
        {
            Enqueue(Format("ui.residents.toast.wages_short", days));
        }
    }

    // Fills the item name (and a count) into the text; Core already limits the refusal events to one per item per game day.
    private string FormatItem(Simulation sim, string key, string itemId, int count = 0)
    {
        string name = sim.Content.TryGetId(itemId, out Core.Content.DefId id) ? Tr(sim.Content.Get<Core.Content.ItemDef>(id).EffectiveNameKey) : itemId;
        return string.Format(CultureInfo.InvariantCulture, Tr(key), name, count);
    }

    private void Enqueue(string message)
    {
        if (_queue.Contains(message))
        {
            return;
        }

        if (_queue.Count == QueueLimit)
        {
            _queue.RemoveAt(0);
        }

        _queue.Add(message);
    }
}
