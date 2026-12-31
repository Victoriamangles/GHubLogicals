using System.Diagnostics;

namespace GHubLogicals;

/// <summary>G HUB nach dem Sperren/Entsperren neu starten, damit es offene Verbindungen verliert.
/// G HUB sieht das Gerät am USB weiterhin, kann es aber nicht öffnen und zeigt es als „blockiert“.</summary>
static class GHub
{
    static string Data(params string[] parts) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Path.Combine(parts));

    /// <summary>Solange die Maus uns gehört, wird G HUB beendet und nicht wieder gestartet.</summary>
    public static bool KeepStopped;

    public static void Refresh(Action<string> log)
    {
        Restore(log);
        Restart(log);
    }

    public static bool Running() => new[] { "lghub_system_tray", "lghub", "lghub_agent" }.Any(n => Process.GetProcessesByName(n).Length > 0);

    public static void Start()
    {
        var tray = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LGHUB", "system_tray", "lghub_system_tray.exe");
        if (File.Exists(tray)) Process.Start("explorer.exe", "\"" + tray + "\"");
    }

    /// <summary>Version 1.1 hat das Headset aus G HUBs Gerätelisten gestrichen (ohne Wirkung): Originale zurückspielen.</summary>
    static void Restore(Action<string> log)
    {
        var backup = Data("GHubLogicals", "ghub-original");
        if (!Directory.Exists(backup)) return;
        foreach (var f in Directory.GetFiles(backup, "devices*.json", SearchOption.AllDirectories))
        {
            var target = Data("LGHUB", "depots", Path.GetRelativePath(backup, f));
            if (!File.Exists(target) || File.ReadAllText(target).Contains("046d_0a87", StringComparison.OrdinalIgnoreCase)) continue;
            File.Copy(f, target, true);
            File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
            log("G HUB: Original wiederhergestellt " + Path.GetFileName(target));
        }
    }

    public static void Restart(Action<string> log)
    {
        string tray = null;
        foreach (var name in new[] { "lghub_system_tray", "lghub", "lghub_agent" })
            foreach (var p in Process.GetProcessesByName(name))
                try
                {
                    if (name == "lghub_system_tray") tray = p.MainModule.FileName;
                    p.Kill(); p.WaitForExit(5000);
                }
                catch (Exception e) { log("G HUB beenden: " + e.Message); }
        if (tray == null || KeepStopped) return;
        // Über den Explorer starten, damit G HUB ohne Administratorrechte läuft
        Process.Start("explorer.exe", "\"" + tray + "\"");
        log("G HUB neu gestartet");
    }
}
