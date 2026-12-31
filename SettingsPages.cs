using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHubLogicals;

/// <summary>Profile, Einstellungen und die automatische Aktualisierung.</summary>
sealed partial class MainForm
{
    readonly List<Action> _refresh = new();
    readonly System.Windows.Forms.Timer _watch = new() { Interval = 1000 };
    readonly System.Windows.Forms.Timer _updateTimer = new();
    string _lastProgram = "", _toldVersion = "";
    Release _pending;
    bool _checking, _installing;
    Txt _updateState, _profileState;
    Drop _profileList;

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int pid);

    void InitBackground()
    {
        if (Offscreen) return;
        _watch.Tick += (_, _) => WatchProgram();
        _watch.Start();
        _updateTimer.Interval = 20000; // erste Prüfung kurz nach dem Start
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = Math.Clamp(_s.UpdateHours, 1, 24) * 3600000;
            if (_s.UpdateMode != "off") await CheckUpdate(false);
        };
        _updateTimer.Start();
        _tray.BalloonTipClicked += (_, _) => { if (_pending != null) { ShowWindow(); SelectPage(10); } };
    }

    // ---------- Aktualisierung ----------

    async Task CheckUpdate(bool manual)
    {
        if (_checking || _installing) return;
        _checking = true;
        if (manual) _updateState.Text = "Suche …";
        try
        {
            var r = await Updater.Latest();
            if (!Updater.IsNewer(r))
            {
                _pending = null;
                _updateState.Text = r == null ? "Noch keine Version veröffentlicht." : $"Version {Updater.Current} ist aktuell (geprüft {DateTime.Now:HH:mm}).";
                return;
            }
            _pending = r;
            _updateState.Text = $"Neue Version {r.Version} ist verfügbar.";
            if (manual)
            {
                var notes = r.Notes.Length > 600 ? r.Notes[..600] + " …" : r.Notes;
                if (Msg.Show(this, $"Version {r.Version} jetzt installieren?\n\n{notes}", Program.Name, MessageBoxButtons.YesNo) == DialogResult.Yes) await InstallUpdate();
            }
            else if (_s.UpdateMode == "auto" && !Visible) await InstallUpdate();
            else if (_toldVersion != r.Version.ToString())
            {
                _toldVersion = r.Version.ToString();
                _tray.ShowBalloonTip(8000, $"Version {r.Version} verfügbar", _s.UpdateMode == "auto" ? "Wird installiert, sobald das Fenster geschlossen ist." : "Zum Installieren anklicken.", ToolTipIcon.Info);
            }
        }
        catch (Exception e) { _updateState.Text = "Prüfung nicht möglich: " + e.Message; }
        finally { _checking = false; }
    }

    async Task InstallUpdate()
    {
        if (_pending == null || _installing) return;
        // Ohne Installation bzw. Adminrechte nur die Download-Seite öffnen
        if (!Program.IsAdmin || !File.Exists(Program.Target))
        {
            Process.Start(new ProcessStartInfo($"https://github.com/{Updater.Repo}/releases/latest") { UseShellExecute = true });
            return;
        }
        _installing = true;
        _updateState.Text = "Lade Update …";
        try { await Updater.Install(_pending); Exit(); }
        catch (Exception e)
        {
            _installing = false; _pending = null;
            _updateState.Text = "Update fehlgeschlagen: " + e.Message;
            _tray.ShowBalloonTip(6000, "Update fehlgeschlagen", e.Message, ToolTipIcon.Warning);
        }
    }

    // ---------- Profile ----------

    void WatchProgram()
    {
        if (_busy || !_s.ProfileAuto || _s.Profiles.Count == 0) return;
        string name;
        try
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out int pid);
            if (pid == 0 || pid == Environment.ProcessId) return;
            using var p = Process.GetProcessById(pid);
            name = p.ProcessName;
        }
        catch { return; }
        if (name == _lastProgram) return;
        _lastProgram = name;
        SwitchProfile(_s.Profiles.FirstOrDefault(x => x.Program.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name ?? "");
    }

    /// <summary>Wechselt das Profil ("" = Grundprofil). Änderungen bleiben beim Profil, das gerade aktiv war.</summary>
    void SwitchProfile(string target)
    {
        if (target == _s.ActiveProfile) return;
        Flush();
        var current = _s.Profiles.FirstOrDefault(x => x.Name == _s.ActiveProfile);
        if (current == null) _s.BaseProfile = Profile.Capture(_s, "");
        else
        {
            int at = _s.Profiles.IndexOf(current);
            _s.Profiles[at] = Profile.Capture(_s, current.Name);
            _s.Profiles[at].Program = current.Program;
        }
        var next = target == "" ? _s.BaseProfile : _s.Profiles.FirstOrDefault(x => x.Name == target);
        if (next == null) return;
        next.Apply(_s);
        _s.ActiveProfile = target;
        _s.Save();
        _loading = true;
        foreach (var r in _refresh) r();
        _loading = false;
        Dirty("eq");
        if (_s.MouseControl && !Offscreen) ApplyMouse();
    }

    void BuildProfiles(Surface p)
    {
        var auto = Check("Profil automatisch zum Programm im Vordergrund wechseln", 30, 84, _s.ProfileAuto);
        auto.CheckedChanged += (_, _) => { if (_loading) return; _s.ProfileAuto = auto.Checked; _lastProgram = ""; _s.Save(); };
        p.Controls.Add(auto);
        p.Controls.Add(Caption("Profil", 28, 128));
        _profileList = Combo(new Rectangle(30, 158, 300, 28), Array.Empty<string>(), null);
        var add = Flat("Neues Profil", new Rectangle(345, 156, 145, 32));
        var delete = Flat("Löschen", new Rectangle(500, 156, 145, 32));
        p.Controls.Add(Caption("Name", 28, 206));
        var name = new Field { Bounds = new Rectangle(30, 234, 300, 30), BackColor = Card, ForeColor = Fg, MaxLength = 40 };
        p.Controls.Add(Caption("Gehört zum Programm", 28, 280));
        var program = Combo(new Rectangle(30, 310, 300, 28), Array.Empty<string>(), null);
        var activate = Flat("Jetzt aktivieren", new Rectangle(30, 362, 215, 36));
        activate.Primary = true;
        var basic = Flat("Grundprofil aktivieren", new Rectangle(255, 362, 215, 36));
        _profileState = new Txt { ForeColor = Accent, Bounds = new Rectangle(30, 414, 620, 24) };
        p.Controls.AddRange(new Control[] { _profileList, add, delete, name, program, activate, basic, _profileState });
        p.Controls.Add(Note("Ein Profil merkt sich Equalizer, Maustasten, DPI-Stufen und Mausfarbe. Was du änderst, während ein Profil aktiv ist, gehört zu diesem Profil. Programm starten und hier auswählen, dann wechselt alles von selbst.", 30, 452, 620, 70));

        Profile Selected() => _profileList.SelectedIndex >= 0 ? _s.Profiles[_profileList.SelectedIndex] : null;

        void Fill()
        {
            var s = Selected();
            bool was = _loading; _loading = true;
            name.Enabled = program.Enabled = delete.Enabled = activate.Enabled = s != null;
            name.Text = s?.Name ?? "";
            program.Items.Clear();
            var running = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in Process.GetProcesses())
            {
                try { if (x.MainWindowHandle != IntPtr.Zero && x.Id != Environment.ProcessId) running.Add(x.ProcessName); } catch { }
                x.Dispose();
            }
            if (!string.IsNullOrEmpty(s?.Program)) running.Add(s.Program);
            program.Items.Add("(keines)");
            program.Items.AddRange(running.ToArray<object>());
            program.SelectedItem = string.IsNullOrEmpty(s?.Program) ? "(keines)" : s.Program;
            _loading = was;
            _profileState.Text = "Aktiv: " + (_s.ActiveProfile == "" ? "Grundprofil" : _s.ActiveProfile);
        }
        void List(int select)
        {
            _profileList.Items.Clear();
            _profileList.Items.AddRange(_s.Profiles.Select(x => (object)x.Name).ToArray());
            if (_s.Profiles.Count > 0) _profileList.SelectedIndex = Math.Clamp(select, 0, _s.Profiles.Count - 1);
            Fill();
        }
        _profileList.SelectedIndexChanged += (_, _) => Fill();
        _profileList.DropDown += (_, _) => _profileState.Text = "Aktiv: " + (_s.ActiveProfile == "" ? "Grundprofil" : _s.ActiveProfile);
        program.DropDown += (_, _) => { var keep = program.SelectedItem; Fill(); program.SelectedItem = keep; };
        program.SelectionChangeCommitted += (_, _) =>
        {
            if (Selected() is not Profile s) return;
            s.Program = program.SelectedIndex <= 0 ? "" : program.Text; _lastProgram = ""; _s.Save();
        };
        void Rename()
        {
            if (Selected() is not Profile s) return;
            var n = name.Text.Trim();
            if (n == s.Name) return;
            if (n == "" || _s.Profiles.Any(x => x != s && x.Name == n)) { name.Text = s.Name; return; }
            if (_s.ActiveProfile == s.Name) _s.ActiveProfile = n;
            s.Name = n; _s.Save(); List(_profileList.SelectedIndex);
        }
        name.Leave += (_, _) => Rename();
        name.KeyDown += (_, e) => { if (e.KeyCode == Keys.Return) { e.SuppressKeyPress = true; Rename(); } };
        add.Click += (_, _) =>
        {
            int n = 1;
            while (_s.Profiles.Any(x => x.Name == "Profil " + n)) n++;
            _s.Profiles.Add(Profile.Capture(_s, "Profil " + n)); _s.Save(); List(_s.Profiles.Count - 1);
        };
        delete.Click += (_, _) =>
        {
            if (Selected() is not Profile s) return;
            if (Msg.Show(this, $"Profil „{s.Name}“ wirklich löschen?", Program.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (_s.ActiveProfile == s.Name) SwitchProfile("");
            _s.Profiles.RemoveAll(x => x.Name == s.Name); _s.Save(); List(0);
        };
        activate.Click += (_, _) => { if (Selected() is Profile s) { SwitchProfile(s.Name); Fill(); } };
        basic.Click += (_, _) => { SwitchProfile(""); Fill(); };
        _refresh.Add(() => _profileState.Text = "Aktiv: " + (_s.ActiveProfile == "" ? "Grundprofil" : _s.ActiveProfile));
        List(0);
    }

    // ---------- Akzentfarbe ----------

    readonly List<(string Hex, NeonButton Button)> _dots = new();

    /// <summary>Neue Farbe sofort überall anwenden, ohne Neustart.</summary>
    void ApplyAccent()
    {
        var old = new[] { Card, Line, Fg, Dim, Accent };
        Theme(_s.AccentColor);
        var now = new[] { Card, Line, Fg, Dim, Accent };
        Color Map(Color c) { int i = Array.FindIndex(old, o => o.ToArgb() == c.ToArgb()); return i < 0 ? c : now[i]; }
        void Walk(Control c)
        {
            if (c is not NeonButton { Solid: true })
            {
                var back = c.BackColor; var fore = c.ForeColor;
                if (Map(back) != back) c.BackColor = Map(back);
                if (Map(fore) != fore) c.ForeColor = Map(fore);
            }
            if (c is DeviceView view) view.Recolor();
            foreach (Control child in c.Controls) Walk(child);
        }
        SuspendLayout();
        Walk(this);
        foreach (var (hex, button) in _dots) button.Text = hex == _s.AccentColor ? "✓" : "";
        ResumeLayout();
        ShowRain();
        Invalidate(true);
    }

    // ---------- Einstellungen ----------

    void BuildSettings(Surface p)
    {
        p.Controls.Add(Caption($"Aktualisierung · installiert ist Version {Updater.Current}", 28, 82));
        string[] modes = { "auto", "notify", "off" };
        var mode = Combo(new Rectangle(30, 112, 250, 28), new[] { "Automatisch installieren", "Nur benachrichtigen", "Nicht suchen" }, null);
        mode.SelectedIndex = Math.Max(0, Array.IndexOf(modes, _s.UpdateMode));
        mode.SelectedIndexChanged += (_, _) => { _s.UpdateMode = modes[mode.SelectedIndex]; _s.Save(); };
        int[] hours = { 1, 6, 12, 24 };
        var every = Combo(new Rectangle(290, 112, 160, 28), new[] { "stündlich", "alle 6 Stunden", "alle 12 Stunden", "täglich" }, null);
        every.SelectedIndex = Math.Max(0, Array.IndexOf(hours, _s.UpdateHours));
        every.SelectedIndexChanged += (_, _) => { _s.UpdateHours = hours[every.SelectedIndex]; _updateTimer.Interval = _s.UpdateHours * 3600000; _s.Save(); };
        var check = Flat("Jetzt prüfen", new Rectangle(465, 110, 180, 32));
        check.Primary = true;
        check.Click += async (_, _) => await CheckUpdate(true);
        _updateState = new Txt { ForeColor = Dim, AutoEllipsis = true, Bounds = new Rectangle(30, 148, 620, 24) };
        p.Controls.AddRange(new Control[] { mode, every, check, _updateState });

        p.Controls.Add(Caption("Programm", 28, 196));
        _autostart = Check("Mit Windows starten", 30, 226, !Offscreen && Program.AutostartEnabled());
        _autostart.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            try
            {
                if (_autostart.Checked && !File.Exists(Program.Target)) throw new Exception("Dafür bitte zuerst „Auf diesem PC installieren“.");
                Program.Autostart(_autostart.Checked);
            }
            catch (Exception e) { Msg.Show(this, e.Message, Program.Name); }
        };
        var tray = Check("Beim Schließen im Infobereich weiterlaufen", 30, 256, _s.CloseToTray);
        tray.CheckedChanged += (_, _) => { _s.CloseToTray = tray.Checked; _s.Save(); };
        var rain = Check("Bewegter Hintergrund", 30, 286, _s.Rain);
        rain.CheckedChanged += (_, _) => { _s.Rain = rain.Checked; _s.Save(); ShowRain(); };
        p.Controls.AddRange(new Control[] { _autostart, tray, rain });
        p.Controls.Add(new Txt { Text = "Akku-Warnung ab", ForeColor = Dim, Bounds = new Rectangle(30, 326, 130, 24) });
        Slider(p, 160, 322, 5, 50, _s.LowBatteryPercent, " %", v => { _s.LowBatteryPercent = v; _s.Save(); });

        p.Controls.Add(Caption("Akzentfarbe", 28, 368));
        string[] colors = { "#00E664", "#00C8FF", "#B06CFF", "#FF4D6A", "#FFB020", "#E8ECEF" };
        for (int i = 0; i < colors.Length; i++)
        {
            var hex = colors[i];
            var dot = Flat(hex == _s.AccentColor ? "✓" : "", new Rectangle(30 + i * 54, 398, 44, 30));
            dot.Solid = true; dot.BackColor = ColorTranslator.FromHtml(hex); dot.ForeColor = Color.Black;
            dot.Click += (_, _) => { if (hex == _s.AccentColor) return; _s.AccentColor = hex; _s.Save(); ApplyAccent(); };
            _dots.Add((hex, dot));
            p.Controls.Add(dot);
        }

        p.Controls.Add(Caption("Einstellungen sichern", 28, 446));
        var export = Flat("Exportieren …", new Rectangle(30, 476, 200, 32));
        var import = Flat("Importieren …", new Rectangle(238, 476, 200, 32));
        var reset = Flat("Zurücksetzen", new Rectangle(446, 476, 200, 32));
        export.Click += (_, _) =>
        {
            using var d = new SaveFileDialog { Filter = "Einstellungen|*.json", FileName = "ghub-logicals-einstellungen.json" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try { _s.Write(d.FileName); } catch (Exception e) { Msg.Show(this, e.Message, Program.Name); }
        };
        import.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Einstellungen|*.json" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            var other = Settings.Read(d.FileName);
            if (other == null) { Msg.Show(this, "Diese Datei enthält keine gültigen Einstellungen.", Program.Name); return; }
            if (Msg.Show(this, "Die importierte Datei kann Programme und Makros auf Tasten legen. Nur Dateien aus sicherer Quelle laden. Importieren?", Program.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Replace(other);
        };
        reset.Click += (_, _) =>
        {
            if (Msg.Show(this, "Alle Einstellungen auf den Anfangszustand setzen? Die alten werden als einstellungen.alt.json aufgehoben.", Program.Name, MessageBoxButtons.YesNo) == DialogResult.Yes) Replace(new Settings().Complete());
        };
        var folder = Flat("Ordner öffnen", new Rectangle(30, 516, 200, 32));
        folder.Click += (_, _) => { Directory.CreateDirectory(Settings.Folder); Process.Start("explorer.exe", "\"" + Settings.Folder + "\""); };
        p.Controls.AddRange(new Control[] { export, import, reset, folder });
        p.Controls.Add(Caption("Design", 358, 368));
        for (int i = 0; i < Backdrop.Designs.Length; i++)
        {
            var (id, title) = Backdrop.Designs[i];
            var pick = Flat(title, new Rectangle(360 + i * 73, 398, 70, 30));
            pick.Primary = id == _s.Design;
            pick.Click += (_, _) => { if (id == _s.Design) return; SetDesign(id); _s.Save(); };
            _designs.Add((id, pick));
            p.Controls.Add(pick);
        }
        if (!string.Equals(Environment.ProcessPath, Program.Target, StringComparison.OrdinalIgnoreCase))
        {
            var install = Flat("Auf diesem PC installieren", new Rectangle(238, 516, 408, 32));
            install.Click += (_, _) => { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--install") { UseShellExecute = false }); Exit(); };
            p.Controls.Add(install);
        }
    }

    /// <summary>Andere Einstellungen übernehmen und neu starten; die bisherigen bleiben als Sicherung.</summary>
    void Replace(Settings other)
    {
        _s.Write(Path.Combine(Settings.Folder, "einstellungen.alt.json"));
        _apply.Stop(); _dirty.Clear();
        other.Save();
        Restart();
    }

    void Restart()
    {
        Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--restart") { UseShellExecute = false });
        Exit();
    }

    /// <summary>Anderes Design sofort anzeigen; die Akzentfarbe gilt für jedes.</summary>
    public void SetDesign(string id)
    {
        _s.Design = id;
        foreach (var (design, button) in _designs) { button.Primary = design == id; button.Invalidate(); }
        ShowRain();
    }

    readonly List<(string Id, NeonButton Button)> _designs = new();

    void ShowRain()
    {
        Backdrop.Design = Backdrop.Designs.Any(d => d.Id == _s.Design) ? _s.Design : "matrix";
        Matrix.Init(ClientSize, DeviceDpi / 96f, _s.Rain);
        if (_s.Rain) _rain.Start(); else _rain.Stop();
        Invalidate(true);
    }
}
