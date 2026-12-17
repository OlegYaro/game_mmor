using System.Globalization;
using System.Text;
using Core;
using Core.Content;
using Core.Logging;
using Core.Save;
using Core.Sim;
using Game.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game;

/// <summary>
/// What the game does when it stops on an unexpected error (30.10.2026, robustness audit 1 and 5, P0): a crash save of a
/// whole state (<see cref="SaveSlots.SaveCrash"/>; skipped when the error came from inside a tick, whose state is torn), a
/// report in <c>user://crash/</c> (versions, content hash, seed, map, difficulty, tick, the error, the tail of the simulation
/// log, the OS), and a dialog with a short text and the report's folder (<see cref="OS.Alert"/>; not in a headless run).
/// <see cref="CrashGuard"/> calls it on the main thread right before it quits; it never throws.
/// </summary>
public static class CrashReport
{
    /// <summary>Folder of the reports (inside <c>user://</c>, which the game keeps in the project in development).</summary>
    public const string Folder = "user://crash";

    /// <summary>Events of the simulation log written into a report (the newest ones).</summary>
    public const int LogTail = 200;

    private static WeakReference<SimulationHost>? s_host;

    /// <summary>Lets the report reach the running game (its simulation, log and slots); the latest host wins.</summary>
    public static void Register(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        s_host = new WeakReference<SimulationHost>(host);
    }

    /// <summary>Saves (when the state is whole), writes the report and shows the dialog for the error <paramref name="details"/>.</summary>
    public static void Handle(string details)
    {
        SimulationHost? host = null;
        s_host?.TryGetTarget(out host);
        string saved = TrySave(host);
        string? report = TryWrite(details, host, saved);
        ShowDialog(saved, report);
    }

    // The crash save: "saved", "torn" (the error came from a tick), "none" (no game) or "failed".
    private static string TrySave(SimulationHost? host)
    {
        if (host is not { IsInitialized: true, IsRunning: true })
        {
            return "none";
        }

        if (host.IsStateTorn)
        {
            return "torn";
        }

        try
        {
            SaveSlotResult result = host.Slots.SaveCrash(host.Simulation);
            return result.Succeeded ? "saved" : "failed";
        }
#pragma warning disable CA1031 // The crash path must go on to the report and the dialog whatever fails here.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            GD.PrintErr($"Crash save failed: {ex.GetType().Name}: {ex.Message}");
            return "failed";
        }
    }

    // The report file; its path, or null when it could not be written.
    private static string? TryWrite(string details, SimulationHost? host, string saved)
    {
        try
        {
            string folder = ProjectSettings.GlobalizePath(Folder);
            System.IO.Directory.CreateDirectory(folder);
            string stamp = Time.GetDatetimeStringFromSystem(utc: true).Replace(':', '-').Replace('T', '_');
            string path = System.IO.Path.Combine(folder, $"crash_{stamp}.txt");
            System.IO.File.WriteAllText(path, Compose(details, host, saved), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            GD.PrintErr($"Crash report: {Folder}/{System.IO.Path.GetFileName(path)}");
            return path;
        }
#pragma warning disable CA1031 // As above: a report that cannot be written must not stop the dialog and the quit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            GD.PrintErr($"Crash report failed: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    // No user name and no absolute path of the player's machine in the text (G2): only versions, the game and the error.
    private static string Compose(string details, SimulationHost? host, string saved)
    {
        var text = new StringBuilder();
        CultureInfo c = CultureInfo.InvariantCulture;
        string version = ProjectSettings.GetSetting("application/config/version", string.Empty).AsString();
        text.AppendLine(c, $"game: {(version.Length == 0 ? "dev" : version)}, core {CoreInfo.Name} {CoreInfo.Version}");
        text.AppendLine(c, $"save format: v{SaveFormat.CurrentVersion}, world generator v{SaveFormat.WorldGenVersion}");
        text.AppendLine(c, $"godot: {Engine.GetVersionInfo()["string"]}, os: {OS.GetName()} {OS.GetVersion()}, .net {System.Environment.Version}");
        text.AppendLine(c, $"crash save: {saved}");
        if (host is { IsInitialized: true })
        {
            text.AppendLine(c, $"content hash: {ContentHash.Format(host.Content.ContentHash)}");
        }

        if (host is { IsInitialized: true, IsRunning: true })
        {
            CoreSimulation sim = host.Simulation;
            text.AppendLine(c, $"seed: {sim.Seed}, tick: {sim.Tick}, day: {sim.Now.Day}, map: {sim.World?.Size ?? 0}, difficulty: {DifficultyNames.ToName(sim.Difficulty)}");
            text.AppendLine(c, $"state torn (error inside a tick): {host.IsStateTorn}");
        }

        text.AppendLine().AppendLine("error:").AppendLine(details).AppendLine();
        if (host is { IsInitialized: true })
        {
            IReadOnlyList<LogEvent> events = host.Log.GetEvents();
            text.AppendLine(c, $"simulation log (last {Math.Min(LogTail, events.Count)} of {events.Count}):");
            for (int i = Math.Max(0, events.Count - LogTail); i < events.Count; i++)
            {
                LogEvent e = events[i];
                text.AppendLine(c, $"{e.Tick} {e.Level} {e.Category}: {e.Render()}");
            }
        }

        return text.ToString();
    }

    private static void ShowDialog(string saved, string? report)
    {
        string body = TranslationServer.Translate("ui.crash.body")
            + "\n\n" + TranslationServer.Translate("ui.crash.save." + saved)
            + "\n\n" + string.Format(CultureInfo.InvariantCulture, TranslationServer.Translate("ui.crash.report"),
                report is null ? "—" : ProjectSettings.GlobalizePath(Folder));
        GD.PrintErr(body.Replace('\n', ' '));
        if (DisplayServer.GetName() == "headless")
        {
            return; // nobody to answer a modal dialog: the log line above is the message
        }

        OS.Alert(body, TranslationServer.Translate("ui.crash.title"));
    }
}
