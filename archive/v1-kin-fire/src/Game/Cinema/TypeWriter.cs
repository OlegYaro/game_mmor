using Godot;

namespace Game.Cinema;

/// <summary>
/// Writes the text of a label or a rich label letter by letter (the scribe's hand, ADR 0019): <see cref="Advance"/> uncovers
/// <see cref="CharsPerSecond"/> characters a second, <see cref="Finish"/> shows the rest at once (a click). With the instant
/// text setting the text is whole from the start (accessibility, like the easy reading mode of Pentiment).
/// </summary>
public sealed class TypeWriter
{
    private readonly Control _target;
    private double _shown;
    private int _total;

    /// <summary>Writes into a <see cref="Label"/> or a <see cref="RichTextLabel"/>.</summary>
    public TypeWriter(Control target)
    {
        if (target is not (Label or RichTextLabel))
        {
            throw new ArgumentException("A type writer writes into a Label or a RichTextLabel.", nameof(target));
        }

        _target = target;
    }

    /// <summary>Characters uncovered per second.</summary>
    public float CharsPerSecond { get; set; } = 25f;

    /// <summary>True when every character shows.</summary>
    public bool IsDone => _shown >= _total;

    /// <summary>Starts writing the text already set on the target (<paramref name="instant"/>: all at once).</summary>
    public void Start(bool instant)
    {
        _total = _target switch
        {
            RichTextLabel rich => rich.GetTotalCharacterCount(),
            Label label => label.GetTotalCharacterCount(),
            _ => 0,
        };
        _shown = instant ? _total : 0;
        Apply();
    }

    /// <summary>Uncovers the characters of <paramref name="delta"/> seconds.</summary>
    public void Advance(double delta)
    {
        if (IsDone)
        {
            return;
        }

        _shown = Math.Min(_total, _shown + (delta * CharsPerSecond));
        Apply();
    }

    /// <summary>Shows the whole text.</summary>
    public void Finish()
    {
        _shown = _total;
        Apply();
    }

    private void Apply()
    {
        int count = IsDone ? -1 : (int)_shown;
        switch (_target)
        {
            case RichTextLabel rich:
                rich.VisibleCharacters = count;
                break;
            case Label label:
                label.VisibleCharacters = count;
                break;
        }
    }
}
