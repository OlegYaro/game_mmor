using System.Globalization;
using Core.Save;
using Core.Sim;
using Game.Menu;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using Calendar = Core.Sim.Calendar;

namespace Game.Ui;

/// <summary>
/// The window «Сохранения» (UI v2 wave 7, FINAL-SPEC §5.9 screen 12): on the left «Загрузить / Сохранить» (saving only while a game
/// runs) and the slots as cards — the autosaves and the manual slots that exist (Load), or every manual slot, empty ones too (Save) —
/// each with what the save's header really holds: the day and the hour, the difficulty, the map size and the seed, the time the file
/// was written. On the right the chosen slot in full. «Удалить» (asks) and «Загрузить Enter» / «Сохранить Enter» (asks before an
/// overwrite) in the foot. Unreadable files are shown as such and can only be deleted.
/// </summary>
public partial class SlotListPanel : MenuWindow
{
    private readonly VBoxContainer _rows;
    private readonly Segmented _modes;
    private readonly Label _count;
    private readonly Label _note;
    private readonly Label _detailTitle;
    private readonly Label _detailWhen;
    private readonly VBoxContainer _facts;
    private readonly Label _detailHint;
    private readonly MenuItemButton _action;
    private readonly MenuItemButton _delete;
    private readonly List<(SaveSlotId Id, SaveSlotEntry? Entry, ChoiceCard Card)> _cards = [];
    private SlotListMode _mode;
    private SaveSlots? _slots;
    private Calendar? _calendar;
    private bool _canSave;
    private SaveSlotId? _chosen;

    /// <summary>Creates the window for a mode.</summary>
    public SlotListPanel(SlotListMode mode)
        : base("SavesWindow", Tok.Menu.SavesWidth, Tok.Menu.SavesHeight, "win_chronicle", "ui.saves.title", "L", scroll: false)
    {
        _mode = mode;
        CloseRequested += () => BackPressed?.Invoke();
        var columns = new HBoxContainer { Name = "Columns", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        Body.AddChild(columns);

        // The list.
        var left = new VBoxContainer { Name = "List", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.Menu.SavesList, 0) };
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _modes = new Segmented("SaveModes", ["ui.slot.load", "ui.slot.save"]);
        _modes.Chosen += index => SetMode(index == 0 ? SlotListMode.Load : SlotListMode.Save);
        top.AddChild(_modes);
        top.AddChild(MenuKit.Fill());
        _count = UiTheme.Label(string.Empty, UiTheme.Muted);
        _count.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _count.VerticalAlignment = VerticalAlignment.Center;
        top.AddChild(_count);
        left.AddChild(top);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        _rows = new VBoxContainer { Name = "Rows", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_rows);
        left.AddChild(scroll);
        _note = UiTheme.Label(string.Empty, UiTheme.Muted);
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        left.AddChild(_note);
        columns.AddChild(left);
        columns.AddChild(MenuKit.Gap(Tok.SpaceL, 0));

        // The chosen slot.
        var right = new VBoxContainer { Name = "Detail", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _detailTitle = UiTheme.Label(string.Empty, UiTheme.WindowTitle);
        _detailTitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_detailTitle);
        _detailWhen = UiTheme.Label(string.Empty, UiTheme.Muted);
        _detailWhen.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _detailWhen.VerticalAlignment = VerticalAlignment.Center;
        head.AddChild(_detailWhen);
        right.AddChild(head);
        right.AddChild(new HSeparator());
        _facts = new VBoxContainer { Name = "Facts", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        right.AddChild(_facts);
        right.AddChild(MenuKit.Gap(0, Tok.SpaceS));
        _detailHint = UiTheme.Label(string.Empty, UiTheme.Muted);
        _detailHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_detailHint);
        var rightScroll = new ScrollContainer { Name = "DetailScroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightScroll.AddChild(right);
        columns.AddChild(rightScroll);

        var back = new MenuItemButton("SavesBack", ButtonKind.Secondary, "ui.menu.back", key: "Esc");
        back.Pressed += () => BackPressed?.Invoke();
        Foot.AddChild(back);
        Foot.AddChild(MenuKit.Fill());
        _delete = new MenuItemButton("SavesDelete", ButtonKind.Danger, "ui.slot.delete");
        _delete.Pressed += () =>
        {
            if (_chosen is { } id)
            {
                OnDelete(id);
            }
        };
        Foot.AddChild(_delete);
        _action = new MenuItemButton("SavesAction", ButtonKind.Primary, "ui.slot.load", key: "Enter");
        _action.Pressed += Confirm;
        Foot.AddChild(_action);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing; the panel is always created in code.</summary>
    public SlotListPanel()
        : this(SlotListMode.Load)
    {
    }

    /// <summary>The player chose a slot to load (Load mode) or to save into (Save mode, after the overwrite question).</summary>
    public event Action<SaveSlotId>? SlotChosen;

    /// <summary>The player pressed Back (or the cross, or Esc).</summary>
    public event Action? BackPressed;

    /// <summary>What the window does now.</summary>
    public SlotListMode Mode => _mode;

    /// <summary>The slot chosen in the list, or null.</summary>
    public SaveSlotId? Chosen => _chosen;

    /// <summary>The slots shown, in the list's order (smoke tests).</summary>
    public IReadOnlyList<SaveSlotId> Shown => [.. _cards.Select(c => c.Id)];

    /// <summary>The main button of the foot (load or save).</summary>
    public KitButton ActionButton => _action;

    /// <summary>Connects the window to the host whose slots it lists; saving is offered while the host runs a game.</summary>
    public void Bind(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host.IsInitialized)
        {
            Bind(host.Slots, new Calendar(host.Content.Time), host.IsRunning);
        }
    }

    /// <summary>Connects the window to a slot directory (review shots use a directory of their own).</summary>
    public void Bind(SaveSlots slots, Calendar calendar, bool canSave)
    {
        _slots = slots;
        _calendar = calendar;
        _canSave = canSave;
        Refresh();
    }

    /// <summary>Shows the window in <paramref name="mode"/> (Save only while a game runs).</summary>
    public void SetMode(SlotListMode mode)
    {
        _mode = mode == SlotListMode.Save && !_canSave ? SlotListMode.Load : mode;
        _chosen = null;
        Refresh();
    }

    /// <summary>Re-reads the slot directory and rebuilds the cards.</summary>
    public void Refresh()
    {
        _modes.Visible = _canSave;
        _modes.Select(_mode == SlotListMode.Load ? 0 : 1);
        _action.Title = _mode == SlotListMode.Load ? "ui.slot.load" : "ui.slot.save";
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        _cards.Clear();
        if (_slots is null || _calendar is null)
        {
            ShowChosen();
            return;
        }

        IReadOnlyList<SaveSlotEntry> entries = _slots.List();
        if (_mode == SlotListMode.Save)
        {
            for (int i = 1; i <= _slots.Balance.ManualSlots; i++)
            {
                var id = new SaveSlotId(SaveSlotKind.Manual, i);
                AddCard(id, entries.FirstOrDefault(e => e.Id == id));
            }
        }
        else
        {
            foreach (SaveSlotEntry entry in entries)
            {
                AddCard(entry.Id, entry);
            }
        }

        if (_cards.Count == 0)
        {
            Label none = UiTheme.Label("ui.menu.no_saves", UiTheme.Muted);
            _rows.AddChild(none);
        }

        int saves = _cards.Count(c => c.Entry is not null);
        _count.Text = BuildingText.Format(this, "ui.saves.count", saves);
        _note.Text = BuildingText.Format(this, _mode == SlotListMode.Load ? "ui.saves.note_load" : "ui.saves.note_save", _slots.Balance.AutosavesKept, _slots.Balance.ManualSlots);
        if (_chosen is not { } chosen || _cards.All(c => c.Id != chosen))
        {
            _chosen = _cards.Count > 0 ? _cards[0].Id : null;
        }

        ShowChosen();
    }

    /// <summary>Picks the slot <paramref name="id"/> in the list (smoke tests and review shots).</summary>
    public void Choose(SaveSlotId id)
    {
        _chosen = id;
        ShowChosen();
    }

    /// <summary>Loads or saves the chosen slot (Enter, the main button).</summary>
    public void Confirm()
    {
        if (_chosen is not { } id || _action.Disabled)
        {
            return;
        }

        SaveSlotEntry? entry = _cards.FirstOrDefault(c => c.Id == id).Entry;
        if (_mode == SlotListMode.Save && entry is not null)
        {
            UiKit.Ask(this, "ui.confirm.overwrite", () => SlotChosen?.Invoke(id));
        }
        else
        {
            SlotChosen?.Invoke(id);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _rows is not null && IsVisibleInTree())
        {
            Refresh();
        }
    }

    private void AddCard(SaveSlotId id, SaveSlotEntry? entry)
    {
        string name = SaveText.Name(this, id);
        string when = entry is null ? Tr("ui.slot.empty") : entry.Info is null ? Tr(SaveText.UnreadableKey(entry)) : SaveText.When(this, entry.Info, _calendar!);
        var card = new ChoiceCard("Slot" + id.Kind + id.Index.ToString(CultureInfo.InvariantCulture), SaveText.Icon(id, entry), name, when);
        card.TitleLabel.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        card.DescLabel!.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        if (entry?.Info is { } info)
        {
            Label line = UiTheme.Label(SaveText.Rules(this, info) + " · " + SaveText.Written(entry), UiTheme.Muted);
            line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            card.Content.AddChild(line);
        }

        card.Pressed += () =>
        {
            if (_chosen == id)
            {
                Confirm();
                return;
            }

            Choose(id);
        };
        _cards.Add((id, entry, card));
        _rows.AddChild(card);
    }

    // The right column and the foot for the chosen slot.
    private void ShowChosen()
    {
        foreach ((SaveSlotId id, _, ChoiceCard card) in _cards)
        {
            card.Chosen = _chosen == id;
        }

        foreach (Node child in _facts.GetChildren())
        {
            _facts.RemoveChild(child);
            child.QueueFree();
        }

        (SaveSlotId Id, SaveSlotEntry? Entry, ChoiceCard Card)? slot = _cards.FirstOrDefault(c => c.Id == _chosen) is { Card: not null } found ? found : null;
        if (slot is not { } s)
        {
            _detailTitle.Text = string.Empty;
            _detailWhen.Text = string.Empty;
            _detailHint.Text = string.Empty;
            _action.Disable("ui.saves.none_chosen");
            _delete.Visible = false;
            return;
        }

        _detailTitle.Text = SaveText.Name(this, s.Id);
        _delete.Visible = _mode == SlotListMode.Load && s.Entry is not null;
        if (s.Entry?.Info is { } info)
        {
            _detailWhen.Text = SaveText.When(this, info, _calendar!);
            AddFact("ui.saves.fact.difficulty", Tr("ui.difficulty." + DifficultyNames.ToName(info.Difficulty)));
            AddFact("ui.saves.fact.world", SaveText.Size(info));
            AddFact("ui.saves.fact.seed", info.Seed.ToString(CultureInfo.InvariantCulture));
            AddFact("ui.saves.fact.time", SaveText.When(this, info, _calendar!));
            AddFact("ui.saves.fact.written", SaveText.Written(s.Entry));
            AddFact("ui.saves.fact.file", System.IO.Path.GetFileName(s.Entry.Path));
        }
        else
        {
            _detailWhen.Text = s.Entry is null ? Tr("ui.slot.empty") : Tr(SaveText.UnreadableKey(s.Entry));
            if (s.Entry is not null)
            {
                AddFact("ui.saves.fact.written", SaveText.Written(s.Entry));
                AddFact("ui.saves.fact.file", System.IO.Path.GetFileName(s.Entry.Path));
            }
        }

        _detailHint.Text = _mode == SlotListMode.Save ? (s.Entry is null ? "ui.saves.hint_save" : "ui.saves.hint_overwrite")
            : _canSave ? "ui.saves.hint_load_running" : "ui.saves.hint_load";
        if (_mode == SlotListMode.Load && s.Entry is not { IsReadable: true })
        {
            _action.Disable(s.Entry is { OldFormat: true } ? "ui.saves.old_format_reason" : "ui.saves.unreadable_reason");
        }
        else
        {
            _action.Enable();
        }
    }

    private void AddFact(string nameKey, string value)
    {
        Label label = UiTheme.Label(value);
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _facts.AddChild(MenuKit.Fact(nameKey, label));
    }

    private void OnDelete(SaveSlotId id) =>
        UiKit.Ask(this, "ui.confirm.delete", () =>
        {
            SaveSlotResult result = _slots!.Delete(id);
            if (!result.Succeeded)
            {
                GD.PushWarning($"Cannot delete {id}: {result.Error}");
            }

            _chosen = null;
            Refresh();
        });
}

/// <summary>What a <see cref="SlotListPanel"/> is for.</summary>
public enum SlotListMode
{
    /// <summary>Pick a save to load or delete.</summary>
    Load,

    /// <summary>Pick a manual slot to save into.</summary>
    Save,
}

/// <summary>
/// The words of a save as the menus show them (UI v2 wave 7): only what the save's header holds (<see cref="SaveInfo"/>: the seed, the
/// tick, the day, the map size, the difficulty) and the time its file was written.
/// </summary>
public static class SaveText
{
    /// <summary>«Автосохранение 1», «Слот 2», «Аварийное сохранение».</summary>
    public static string Name(Node owner, SaveSlotId id)
    {
        ArgumentNullException.ThrowIfNull(owner);
        string key = id.Kind switch
        {
            SaveSlotKind.Manual => "ui.slot.manual",
            SaveSlotKind.Crash => "ui.slot.crash",
            _ => "ui.slot.autosave",
        };
        return string.Format(CultureInfo.InvariantCulture, owner.Tr(key), id.Index);
    }

    /// <summary>«день 23, 14:05» (the day counted from 1, the hour of the save's tick).</summary>
    public static string When(Node owner, SaveInfo info, Calendar calendar)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(calendar);
        CalendarDate at = calendar.At(Math.Max(0, info.Tick));
        return BuildingText.Format(owner, "ui.saves.when", info.Day + 1, string.Create(CultureInfo.InvariantCulture, $"{at.Hour:D2}:{at.Minute:D2}"));
    }

    /// <summary>«1024 × 1024».</summary>
    public static string Size(SaveInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return string.Create(CultureInfo.InvariantCulture, $"{info.MapSize} × {info.MapSize}");
    }

    /// <summary>«Обычная · 1024 × 1024».</summary>
    public static string Rules(Node owner, SaveInfo info)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(info);
        return owner.Tr("ui.difficulty." + DifficultyNames.ToName(info.Difficulty)) + " · " + Size(info);
    }

    /// <summary>The local time the file was written, «28.11.2026 14:05».</summary>
    public static string Written(SaveSlotEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.FileTime.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The word for a file that cannot be read: «(старая сборка)» for a file of a build before the format reset of 03.12.2026
    /// (ADR 0040), «(повреждено)» for any other.
    /// </summary>
    public static string UnreadableKey(SaveSlotEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.OldFormat ? "ui.slot.old_format" : "ui.slot.unreadable";
    }

    /// <summary>The icon of a slot's card: the clock for an autosave, the book for a manual one, the alert for a crash or a broken file.</summary>
    public static string Icon(SaveSlotId id, SaveSlotEntry? entry) =>
        entry is { IsReadable: false } || id.Kind == SaveSlotKind.Crash ? "state_alert"
            : id.Kind == SaveSlotKind.Auto ? "state_clock"
            : "win_chronicle";
}
