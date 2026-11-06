using System.Globalization;
using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// «− N +» of the Kit (iteration 2, В2): a number between <see cref="Min"/> and <see cref="Max"/> changed by <see cref="Step"/>
/// (the step comes from the data of the panel that uses it) or typed in; <see cref="ValueChanged"/> fires on every change the
/// player makes, never on <see cref="SetValueNoSignal"/>.
/// </summary>
public partial class Stepper : HBoxContainer
{
    private readonly KitButton _minus;
    private readonly KitButton _plus;
    private readonly LineEdit _field;

    /// <summary>A stepper with the id <paramref name="id"/>.</summary>
    public Stepper(string id, long min, long max, long step)
    {
        KitIds.Set(this, id);
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min);
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        Min = min;
        Max = max;
        Step = step;
        ThemeTypeVariation = UiTheme.TightRow;
        MouseFilter = MouseFilterEnum.Ignore;
        _minus = Small("Minus", "−");
        _plus = Small("Plus", "+");
        _field = new LineEdit
        {
            Name = "Field",
            Alignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(Tok.IconXl, Tok.ButtonCompactHeight),
            SelectAllOnFocus = true,
        };
        _minus.Pressed += () => Change(-Step);
        _plus.Pressed += () => Change(Step);
        _field.TextSubmitted += _ => Typed();
        _field.FocusExited += Typed;
        AddChild(_minus);
        AddChild(_field);
        AddChild(_plus);
        Put(min);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public Stepper()
        : this("Stepper", 0, 0, 1)
    {
    }

    /// <summary>Raised with the new value when the player changed it.</summary>
    public event Action<long>? ValueChanged;

    /// <summary>The smallest value.</summary>
    public long Min { get; }

    /// <summary>The largest value.</summary>
    public long Max { get; }

    /// <summary>The change of one press.</summary>
    public long Step { get; }

    /// <summary>The value.</summary>
    public long Value { get; private set; }

    /// <summary>True while the player types into the field (a panel's refresh leaves the number alone then).</summary>
    public bool IsEditing => _field.HasFocus();

    /// <summary>Types <paramref name="text"/> and confirms it with Enter, as the player would (smoke tests).</summary>
    public void Type(string text)
    {
        _field.Text = text;
        Typed();
    }

    /// <summary>Shows <paramref name="value"/> (clamped) without raising <see cref="ValueChanged"/>.</summary>
    public void SetValueNoSignal(long value) => Put(value);

    /// <summary>Presses «+» or «−» as the player would (smoke tests).</summary>
    public void Press(bool up) => Change(up ? Step : -Step);

    private void Change(long by)
    {
        long before = Value;
        Put(Value + by);
        if (Value != before)
        {
            ValueChanged?.Invoke(Value);
        }
    }

    private void Typed()
    {
        long before = Value;
        Put(long.TryParse(_field.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long typed) ? typed : Value);
        if (Value != before)
        {
            ValueChanged?.Invoke(Value);
        }
    }

    private void Put(long value)
    {
        Value = Math.Clamp(value, Min, Max);
        _field.Text = Value.ToString(CultureInfo.InvariantCulture);
        _minus.Disabled = Value <= Min;
        _plus.Disabled = Value >= Max;
    }

    private static KitButton Small(string id, string text)
    {
        var button = new KitButton(id, ButtonKind.Secondary, text)
        {
            ThemeTypeVariation = UiTheme.CompactButton,
            CustomMinimumSize = new Vector2(Tok.ButtonCompactHeight, Tok.ButtonCompactHeight),
        };
        return button;
    }
}
