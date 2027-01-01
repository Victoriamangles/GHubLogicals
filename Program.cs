using System.Diagnostics;
using System.Security.Principal;

namespace GHubLogicals;

static class Program
{
    public const string Name = "GHub Logicals";
    public const string TaskName = "GHub Logicals";
    public static readonly string InstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GHubLogicals");
    static readonly string LogFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GHubLogicals", "install.log");

    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length >= 2 && args[0] == "--render") { Render(args[1]); return; }
        if (args.Contains("--install")) { Install(); return; }
        if (args.Contains("--update")) { Update(); return; }

        if (args.Contains("--restart")) Thread.Sleep(2000); // die alte Instanz beendet sich noch

        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "GHubLogicals.Show");
        using var mutex = new Mutex(true, "GHubLogicals.Single", out bool first);
        if (!first) { show.Set(); return; }
        if (!args.Contains("--tray") && !File.Exists(Target) && Msg.Show(null,
                "GHub Logicals auf diesem PC installieren?\n\n(Desktop-Verknüpfung und Start mit Windows. Bei „Nein“ läuft es nur diesmal.)",
                Name, MessageBoxButtons.YesNo) == DialogResult.Yes)
        {
            mutex.ReleaseMutex(); mutex.Dispose(); show.Dispose();
            Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--install") { UseShellExecute = false });
            return;
        }
        var form = new MainForm(args.Contains("--tray"));
        var t = new Thread(() => { while (show.WaitOne()) form.BeginInvoke(form.ShowWindow); }) { IsBackground = true };
        form.HandleCreated += (_, _) => { if (!t.IsAlive) t.Start(); };
        _ = form.Handle;
        Application.Run();
    }

    static void Render(string prefix)
    {
        var form = new MainForm(false) { Offscreen = true };
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.Show();
        for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(100); }
        form.SelectHome();
        Application.DoEvents(); Thread.Sleep(200); Application.DoEvents();
        using (var home = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(home, new Rectangle(Point.Empty, form.Size));
            home.Save($"{prefix}home.png");
        }
        for (int p = 0; p < form.PageCount; p++)
        {
            form.SelectPage(p);
            Application.DoEvents(); Thread.Sleep(200); Application.DoEvents();
            using var bmp = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
            bmp.Save($"{prefix}{p}.png");
        }
        foreach (var (id, _) in Backdrop.Designs)
        {
            form.SetDesign(id);
            foreach (var page in new[] { -1, 10 })
            {
                if (page < 0) form.SelectHome(); else form.SelectPage(page);
                Application.DoEvents(); Thread.Sleep(150); Application.DoEvents();
                using var shot = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(shot, new Rectangle(0, 0, form.Width, form.Height));
                shot.Save($"{prefix}_{id}_{page}.png");
            }
        }
        Models(prefix);
        form.Exit();
    }

    static void Models(string prefix)
    {
        var all = new (string N, Model3D M, (float, float)[] V)[] {
            ("maus", Model3D.Mouse(), new[] { (MathF.PI + .55f, 1.05f), (MathF.PI, 1.5f), (-MathF.PI/2, .1f), (-2.3f, .45f) }),
            ("hs", Model3D.Headset(), new[] { (-2.304f, .1745f), (-1.57f, .05f), (-.6f, .2f), (0f, 0f) }),
            ("rad", Model3D.Wheel(), new[] { (.28f, .16f), (0f, 0f), (1.3f, .3f), (3.5f, .3f) }) };
        foreach (var (n, m, views) in all)
        {
            using var sheet = new Bitmap(1600, 1200);
            using var g = Graphics.FromImage(sheet);
            for (int i = 0; i < views.Length; i++)
            {
                (m.Yaw, m.Pitch) = views[i];
                using var v = new DeviceView(m) { Size = new Size(800, 600) };
                foreach (var b in m.Parts.Select(p => p.Button).Where(b => b >= 0).Distinct()) v.Spots.Add(new Spot { Key = "x", Part = b });
                using var bmp = new Bitmap(800, 600);
                v.DrawToBitmap(bmp, new Rectangle(0, 0, 800, 600));
                g.DrawImage(bmp, i % 2 * 800, i / 2 * 600, 800, 600);
            }
            sheet.Save($"{prefix}_{n}.png");
        }
    }

    static void Log(string s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
        File.AppendAllText(LogFile, $"{DateTime.Now:HH:mm:ss} {s}{Environment.NewLine}");
    }

    public static string Target => Path.Combine(InstallDir, "GHub Logicals.exe");

    static void Place(string self)
    {
        Directory.CreateDirectory(InstallDir);
        foreach (var p in Process.GetProcessesByName("GHub Logicals")) if (p.Id != Environment.ProcessId) { p.Kill(); p.WaitForExit(5000); }
        if (!string.Equals(self, Target, StringComparison.OrdinalIgnoreCase)) File.Copy(self, Target, true);
        Pictures.Export();
    }

    /// <summary>Neue Version über die alte legen und wieder starten; Einstellungen und Sperren bleiben.</summary>
    static void Update()
    {
        try
        {
            Thread.Sleep(1500);
            Place(Environment.ProcessPath);
            Log("Aktualisiert auf " + Updater.Current);
            if (AutostartEnabled()) Schtasks("/run", "/tn", TaskName);
            else Process.Start(new ProcessStartInfo(Target, "--tray") { UseShellExecute = false });
        }
        catch (Exception e)
        {
            Log("Update-FEHLER: " + e);
            Msg.Show(null, "Update fehlgeschlagen:\n" + e.Message, Name);
        }
    }

    static void Install()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
            File.WriteAllText(LogFile, "");
            var self = Environment.ProcessPath;
            var target = Target;
            Place(self);
            Log("Installiert: " + target);

            var link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            var lnk = shell.CreateShortcut(link);
            lnk.TargetPath = target; lnk.IconLocation = target + ",0"; lnk.WorkingDirectory = InstallDir; lnk.Description = "Headset, Maus und Lenkrad ohne G HUB"; lnk.Save();
            Log("Desktop-Verknüpfung: " + link);

            Autostart(true);
            Log("Autostart eingerichtet");

            // Sperre nur, wenn gewünscht (neue Nutzer schalten sie selbst ein)
            if (Settings.Load().LockWanted)
            {
                Lockout.SetHid(true, Log);
                try { if (Lockout.LogitechAudioActive()) Lockout.SetAudioDriver(false, Log); }
                catch (Exception e) { Log("Audiotreiber: " + e.Message); }
            }
            GHub.KeepStopped = Settings.Load().MouseControl;
            try { GHub.Refresh(Log); }
            catch (Exception e) { Log("G HUB: " + e.Message); }
            Thread.Sleep(3000);

            SelfTest();
            MouseTest();
            Log("FERTIG");
            Process.Start(new ProcessStartInfo("schtasks.exe", $"/run /tn \"{TaskName}\"") { CreateNoWindow = true, UseShellExecute = false }).WaitForExit();
            Thread.Sleep(1000);
            EventWaitHandle.OpenExisting("GHubLogicals.Show").Set();
        }
        catch (Exception e) { Log("FEHLER: " + e); }
    }

    static void SelfTest()
    {
        var s = Settings.Load();
        using var h = new Headset();
        if (!h.Open()) { Log("Test: " + h.LastError); return; }
        var b = h.ReadBattery();
        Log(b == null ? "Test: Headset ausgeschaltet?" : $"Test Akku: {b.Percent}% {b.Millivolts}mV laden={b.Charging}");
        Log($"Test Mithörton setzen: {h.SetSidetone(s.Sidetone)} gelesen={h.ReadSidetone()}");
        Log($"Test EQ setzen: {h.SetEq(s.Eq)} gelesen={string.Join(",", h.ReadEq() ?? Array.Empty<int>())}");
        Log($"Test Licht: {h.SetLight(0, s.Logo.Effect, ColorTranslator.FromHtml(s.Logo.Color), s.Logo.Brightness, s.Logo.PeriodMs, false)}/{h.SetLight(1, s.Strips.Effect, ColorTranslator.FromHtml(s.Strips.Color), s.Strips.Brightness, s.Strips.PeriodMs, false)}");
        Log($"Test G-Tasten: {h.CaptureGKeys(true)}");
        Log($"Sperre HID: {Lockout.HidLocked()}  Logitech-Audiotreiber aktiv: {Lockout.LogitechAudioActive()}");
        Log($"Audio: Wiedergabe={Audio.GetVolume(0)} Mikrofon={Audio.GetVolume(1)} Standard={Audio.DefaultId(0) == Audio.HeadsetId(0)}");
    }

    static void MouseTest()
    {
        var s = Settings.Load();
        if (!s.MouseControl) return;
        using var m = new Mouse();
        if (!m.Open()) { Log("Test Maus: nicht gefunden"); return; }
        Log($"Test Maus: {m.Name}, {m.Count} Tasten");
        var map = new MouseEngine(s, m).Map();
        Log($"Test Maus: {(m.Wireless ? "Empfänger" : "Kabel")} Akku={m.Battery()?.Percent}%");
        Log($"Test Maus übernehmen: {m.Take(map)} bestätigt={m.IsTaken(map)}");
        Log($"Test Maus DPI: {m.SetDpi(s.DpiLevels[0])} Rate: {m.SetRate(s.RateMs)} Licht: {m.SetColor(s.MouseLight ? ColorTranslator.FromHtml(s.MouseColor) : Color.Black)}");
    }

    public static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    static int Schtasks(params string[] a)
    {
        var psi = new ProcessStartInfo("schtasks.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var x in a) psi.ArgumentList.Add(x);
        using var p = Process.Start(psi);
        p.StandardOutput.ReadToEnd(); p.WaitForExit();
        return p.ExitCode;
    }

    public static bool AutostartEnabled() => Schtasks("/query", "/tn", TaskName) == 0;

    public static void Autostart(bool on)
    {
        if (!on) { Schtasks("/delete", "/tn", TaskName, "/f"); return; }
        var exe = System.Security.SecurityElement.Escape(Path.Combine(InstallDir, "GHub Logicals.exe"));
        var user = System.Security.SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        var xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
 <Triggers><LogonTrigger><UserId>{user}</UserId></LogonTrigger></Triggers>
 <Principals><Principal id=""a""><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
 <Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>6</Priority></Settings>
 <Actions Context=""a""><Exec><Command>{exe}</Command><Arguments>--tray</Arguments></Exec></Actions>
</Task>";
        var f = Path.Combine(InstallDir, "autostart.xml");
        File.WriteAllText(f, xml, System.Text.Encoding.Unicode);
        if (Schtasks("/create", "/tn", TaskName, "/xml", f, "/f") != 0) throw new Exception("Autostart-Aufgabe konnte nicht angelegt werden");
    }
}
