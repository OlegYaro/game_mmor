using Game.Sim;
using Game.Sound;
using Game.Ui;
using Godot;

namespace Game.Smoke;

/// <summary>
/// The sound part of the smoke test (ADR 0017): the audio autoload runs; the data loads and the bank has a stream for every
/// sound of <c>data/audio/sounds.json</c> (no broken path), each with a length and the loop flag of the data; the buses of the
/// layout exist with the limiter and the pause filters; the four volume sliders drive their buses; the «Титры» page lists the
/// credits file. Whether the raid makes sounds is checked by <see cref="RaidSmoke"/>. Headless Godot uses a dummy audio
/// driver: nothing is heard, the players still run. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class AudioSmoke
{
    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (AudioRoot.Instance is not { } audio)
        {
            return "audio: the Audio autoload is not running";
        }

        SoundBank bank = audio.Bank;
        if (bank.Config is not { } config)
        {
            return "audio: the data did not load: " + bank.Error;
        }

        if (bank.Missing.Count > 0 || bank.LoadedIds != config.Sounds.Sounds.Count)
        {
            return $"audio: {bank.LoadedIds} of {config.Sounds.Sounds.Count} sounds loaded, missing files: {string.Join(", ", bank.Missing)}";
        }

        foreach (SoundDef sound in config.Sounds.Sounds)
        {
            bank.TryGet(sound.Id, out _, out AudioStream[] streams);
            if (streams.Length != sound.Files.Count || streams.Any(s => s.GetLength() <= 0))
            {
                return $"audio: '{sound.Id}' has {streams.Length} of {sound.Files.Count} streams or an empty one";
            }

            if (streams.Any(s => s is AudioStreamOggVorbis ogg && ogg.Loop != sound.Loop))
            {
                return $"audio: '{sound.Id}' loops {!sound.Loop}, the data says {sound.Loop}";
            }
        }

        return CheckBuses() ?? CheckSettings(owner) ?? CheckCredits(owner, config);
    }

    private static string? CheckBuses()
    {
        foreach (string bus in new[] { AudioRoot.MusicBus, AudioRoot.AmbientBus, AudioRoot.SfxBus, AudioRoot.UiBus })
        {
            if (AudioServer.GetBusIndex(bus) < 0)
            {
                return $"audio: the bus {bus} is missing";
            }
        }

        if (!Has<AudioEffectHardLimiter>("Master") || !Has<AudioEffectLowPassFilter>(AudioRoot.MusicBus) || !Has<AudioEffectAmplify>(AudioRoot.SfxBus))
        {
            return "audio: the limiter on Master, the pause filter on Music or the fade on SFX is missing";
        }

        GD.Print("Smoke audio: buses Master (limiter), Music, Ambient, SFX, UI OK");
        return null;
    }

    private static bool Has<T>(string bus)
        where T : AudioEffect
    {
        int index = AudioServer.GetBusIndex(bus);
        for (int i = 0; i < AudioServer.GetBusEffectCount(index); i++)
        {
            if (AudioServer.GetBusEffect(index, i) is T)
            {
                return true;
            }
        }

        return false;
    }

    // Each slider of the settings page sets its bus (then the stored value is put back).
    private static string? CheckSettings(Node owner)
    {
        var panel = new SettingsPanel();
        owner.AddChild(panel);
        try
        {
            foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
            {
                float before = UserSettings.BusVolume(bus);
                panel.BusSlider(bus).Value = 0.5;
                float db = AudioServer.GetBusVolumeDb(AudioServer.GetBusIndex(AudioRoot.BusName(bus)));
                bool set = Mathf.IsEqualApprox(UserSettings.BusVolume(bus), 0.5f) && Mathf.IsEqualApprox(db, Mathf.LinearToDb(0.5f));
                UserSettings.SetBusVolume(bus, before);
                if (!set)
                {
                    return $"audio: the {bus} slider did not set its bus ({db} dB)";
                }
            }
        }
        finally
        {
            owner.RemoveChild(panel);
            panel.Free();
        }

        GD.Print("Smoke audio: four volume sliders drive Music, Ambient, SFX, UI OK");
        return null;
    }

    private static string? CheckCredits(Node owner, AudioConfig config)
    {
        var credits = new CreditsPanel();
        owner.AddChild(credits);
        try
        {
            if (credits.EntryCount != config.Credits.Entries.Count || credits.EntryCount == 0)
            {
                return $"audio: the credits page shows {credits.EntryCount} of {config.Credits.Entries.Count} entries";
            }
        }
        finally
        {
            owner.RemoveChild(credits);
            credits.Free();
        }

        GD.Print($"Smoke audio: {config.Sounds.Sounds.Count} sounds loaded, no broken path; credits page with {config.Credits.Entries.Count} entries OK");
        return null;
    }
}
