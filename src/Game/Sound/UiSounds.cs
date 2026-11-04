namespace Game.Sound;

/// <summary>
/// Plays a sound of the interface by its event key (<c>data/audio/sounds.json</c>, <c>events</c>): the goals panel's tick and bell,
/// the storage warning, the answer to a hero order (wave 1a). Silent without the audio autoload (tests, headless runs without it).
/// </summary>
public static class UiSounds
{
    /// <summary>Plays the sound of <paramref name="eventKey"/>; true when a voice started.</summary>
    public static bool Play(string eventKey, Godot.Vector2? world = null)
    {
        if (AudioRoot.Instance is not { } audio || audio.Bank.SoundFor(eventKey) is not { } sound)
        {
            return false;
        }

        return audio.Pool.Play(sound, world);
    }
}
