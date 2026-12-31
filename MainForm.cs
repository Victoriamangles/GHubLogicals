using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHubLogicals;

sealed partial class MainForm : Form
{
    internal static readonly Color Bg = Color.Black;
    internal static Color Card, Line, Fg, Dim, Accent;

    static MainForm() => Theme("#00E664");

    /// <summary>Alle Farben aus der Akzentfarbe ableiten.</summary>
    static void Theme(string hex)
    {
        Color a;
        try { a = ColorTranslator.FromHtml(hex); } catch { a = Color.FromArgb(0, 230, 100); }
        static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        Accent = a;
        Card = Mix(Color.FromArgb(9, 11, 13), a, .05f);
        Line = Mix(Color.FromArgb(34, 38, 42), a, .24f);
        Fg = Mix(Color.FromArgb(226, 230, 232), a, .1f);
        Dim = Mix(Color.FromArgb(134, 142, 148), a, .16f);
    }

    readonly Settings _s = Settings.Load();
    readonly Headset _h = new();
    readonly NotifyIcon _tray = new();
    readonly System.Windows.Forms.Timer _poll = new() { Interval = 5000 };
    readonly System.Windows.Forms.Timer _apply = new() { Interval = 250 };
    readonly HashSet<string> _dirty = new();
    readonly Surface _content = new();
    readonly List<Surface> _pages = new();
    readonly List<NeonButton> _nav = new();

    Txt _status, _battery, _batteryDetail, _lockState;
    Surface _batteryBar;
    int _batteryPct;
    bool _online, _exit, _warned, _loading, _busy;
    readonly bool _startHidden;
    Slide[] _eq; Txt[] _eqVal; Drop _preset;
    Slide _side, _vol, _mic; Toggle _micMute, _autostart;
    public bool Offscreen;
    bool _relockTried;
    public int PageCount => _pages.Count;
    readonly System.Windows.Forms.Timer _rain = new() { Interval = 80 };

    // flimmerfrei trotz bewegtem Hintergrund
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x02000000; p.Style |= 0x00020000; p.ClassStyle |= 0x00020000; return p; } }
    protected override void OnPaintBackground(PaintEventArgs e) => Matrix.Paint(this, e.Graphics);
    protected override void OnHandleCreated(EventArgs e) { Matrix.DarkTitle(Handle); base.OnHandleCreated(e); }
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _rain.Tick += (_, _) => { if (Visible && WindowState != FormWindowState.Minimized) { Matrix.Step(); Invalidate(true); } };
        ShowRain();
    }

    public MainForm(bool hidden)
    {
        _startHidden = hidden;
        Theme(_s.AccentColor);
        Text = Program.Name;
        ClientSize = new Size(880, 640);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg; ForeColor = Fg;
        Font = new Font("Segoe UI", 10f);
        Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("app.ico"));

        var side = _nbar = new Surface { Bounds = new Rectangle(0, 0, 190, 600) };
        side.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(110, Line)); e.Graphics.DrawLine(pen, side.Width - 1, 0, side.Width - 1, side.Height);
        };
        _status = new Txt { Text = "Verbinde …", ForeColor = Dim, Bounds = new Rectangle(16, 520, 160, 70) };
        side.Controls.Add(_status);
        _status.Bounds = new Rectangle(16, 506, 172, 46);
        _mouseStatus = new Txt { ForeColor = Dim, Bounds = new Rectangle(16, 556, 172, 36) };
        side.Controls.Add(_mouseStatus);
        InitMouse();
        _content.Bounds = new Rectangle(190, 0, 690, 600);
        side.Shade = Color.FromArgb(150, 4, 5, 7);
        _body.Bounds = new Rectangle(0, 40, 880, 600);
        _body.Controls.Add(side); _body.Controls.Add(_content);
        Controls.Add(_body);
        BuildTitleBar();

        _loading = true;
        foreach (var (title, build) in new (string, Action<Surface>)[] {
            ("Übersicht", BuildOverview), ("Equalizer", BuildEq), ("Mikrofon", BuildMic),
            ("Beleuchtung", BuildLight), ("G-Tasten", BuildKeys), ("Maustasten", BuildMouseKeys), ("Maus-Setup", BuildMouseSetup),
            ("Lenkrad G29", BuildWheel), ("G HUB-Sperre", BuildLock), ("Profile", BuildProfiles), ("Einstellungen", BuildSettings) })
        {
            int i = _pages.Count;
            var page = new Surface { Bounds = new Rectangle(0, 0, 690, 600), Visible = false };
            page.Controls.Add(new Txt { Text = title, Font = new Font("Segoe UI Semibold", 21f), ForeColor = Fg, Bounds = new Rectangle(24, 14, 600, 46) });
            page.Paint += (_, e) =>
            {
                float k = e.Graphics.DpiX / 96;
                var r = new RectangleF(30 * k, 62 * k, 120 * k, 3 * k);
                using var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, Accent, Color.FromArgb(0, Accent), 0f);
                e.Graphics.FillRectangle(br, r);
            };
            build(page);
            page.Cards.AddRange(title switch
            {
                "Übersicht" => new[] { new Rectangle(14, 72, 662, 192), new Rectangle(14, 272, 662, 262) },
                "Beleuchtung" => new[] { new Rectangle(14, 72, 662, 212), new Rectangle(14, 292, 662, 212) },
                "G-Tasten" => new[] { new Rectangle(14, 418, 662, 108) },
                "Maustasten" => new[] { new Rectangle(14, 402, 662, 188) },
                _ => new[] { new Rectangle(14, 72, 662, 512) }
            });
            _pages.Add(page); _content.Controls.Add(page);
            var b = Flat(title, new Rectangle(0, 70 + i * 46, 190, 44));
            b.Nav = true;
            b.Glyph = new[] { "\uE80F", "\uE9E9", "\uE720", "\uE706", "\uE765", "\uE962", "\uE9F5", "\uE7FC", "\uE72E", "\uE77B", "\uE713" }[i];
            b.Click += (_, _) => SelectPage(i);
            _nav.Add(b); side.Controls.Add(b);
        }
        BuildHome();
        _loading = false;
        SelectHome();

        _tray.Icon = Icon; _tray.Text = Program.Name; _tray.Visible = true;
        var menu = new ContextMenuStrip { Renderer = new DarkRenderer(), ShowImageMargin = false };
        menu.Items.Add("Öffnen", null, (_, _) => ShowWindow());
        menu.Items.Add("Mikrofon stumm an/aus", null, (_, _) => Run(GKeyActions.MicMute, 0));
        menu.Items.Add("Einstellungen", null, (_, _) => { ShowWindow(); SelectPage(10); });
        menu.Items.Add("Nach Updates suchen", null, async (_, _) => { ShowWindow(); SelectPage(10); await CheckUpdate(true); });
        menu.Items.Add("Beenden", null, (_, _) => Exit());
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowWindow();

        _h.GKeyPressed += i => BeginInvoke(() => Run(_s.GKeys[i], i));
        _poll.Tick += (_, _) => { Poll(); ShowCards(); };
        _apply.Tick += (_, _) => Flush();
        HandleCreated += (_, _) =>
        {
            if (_poll.Enabled) return;
            _poll.Start();
            InitBackground();
            if (!Offscreen) MicBoom.Watch(up => { Audio.Boom(up); BeginInvoke(SyncAudio); });
            BeginInvoke(() => { Poll(); ShowCards(); if (!_startHidden && !Offscreen) ShowWindow(); });
        };
    }

    public void SelectPage(int i)
    {
        ShowDevice(i);
        for (int p = 0; p < _pages.Count; p++)
        {
            _pages[p].Visible = p == i;
            _nav[p].BackColor = Card;
            _nav[p].ForeColor = p == i ? Accent : Fg;
        }
    }

    public void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); SyncAudio(); }

    public void Exit()
    {
        _exit = true;
        _poll.Stop(); _watch.Stop(); _updateTimer.Stop(); Flush();
        _universal?.Dispose();
        _h.CaptureGKeys(false); _h.Dispose();
        ReleaseMouse();
        _tray.Visible = false; _tray.Dispose();
        Application.Exit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            if (!_s.CloseToTray) BeginInvoke(Exit);
            else
            {
                Hide();
                if (_pending != null && _s.UpdateMode == "auto") BeginInvoke(async () => await InstallUpdate());
            }
        }
        else if (!_exit && !e.Cancel) ReleaseMouse(); // Abmelden/Herunterfahren
        base.OnFormClosing(e);
    }

    // ---------- Seiten ----------

    void BuildOverview(Surface p)
    {
        p.Controls.Add(Caption("Akku", 28, 80));
        _battery = new Txt { Text = "–", Font = new Font("Segoe UI Light", 44f), Bounds = new Rectangle(24, 104, 300, 90) };
        _batteryDetail = new Txt { ForeColor = Dim, Bounds = new Rectangle(30, 196, 600, 24) };
        _batteryBar = new Surface { Bounds = new Rectangle(30, 228, 620, 14) };
        _batteryBar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float w = _batteryBar.Width - 1, h = _batteryBar.Height - 1;
            using (var track = Matrix.Round(new RectangleF(0, 0, w, h), h / 2))
            {
                using var back = new SolidBrush(Color.FromArgb(70, Line));
                g.FillPath(back, track);
            }
            if (_batteryPct <= 0) return;
            using var fill = Matrix.Round(new RectangleF(0, 0, Math.Max(h, w * _batteryPct / 100f), h), h / 2);
            using var br = new SolidBrush(_batteryPct <= _s.LowBatteryPercent ? Color.OrangeRed : Accent);
            g.FillPath(br, fill);
        };
        p.Controls.AddRange(new Control[] { _battery, _batteryDetail, _batteryBar });
        p.Controls.Add(Caption("Lautstärke Headset", 28, 280));
        _vol = Slider(p, 28, 306, 0, 100, Math.Max(0, Audio.GetVolume(0)), "", v => Audio.SetVolume(0, v));
        var def = Flat("Als Standardgerät für Ton und Mikrofon setzen", new Rectangle(30, 380, 380, 36));
        def.Primary = true;
        def.Click += (_, _) => { if (Audio.HeadsetId(0) is string r) Audio.SetDefault(r); if (Audio.HeadsetId(1) is string c) Audio.SetDefault(c); };
        var snd = Flat("Windows-Soundeinstellungen (Raumklang)", new Rectangle(30, 426, 380, 36));
        snd.Click += (_, _) => Process.Start(new ProcessStartInfo("explorer.exe", "mmsys.cpl"));
        p.Controls.AddRange(new Control[] { def, snd });
        p.Controls.Add(Note("Raumklang: In den Soundeinstellungen beim Headset unter „Raumklang“ kann „Windows Sonic“ gewählt werden (ersetzt Logitechs DTS).", 30, 476, 620, 50));
    }

    void BuildEq(Surface p)
    {
        _preset = Combo(new Rectangle(30, 74, 300, 28), Presets.All.Select(x => x.Name).Append("Eigene").ToArray(), _s.EqPreset);
        _preset.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            var pr = Presets.All.FirstOrDefault(x => x.Name == _preset.Text);
            if (pr.Name != null) ApplyPreset(pr.Name, pr.Gains);
        };
        p.Controls.Add(_preset);
        string[] hz = { "32", "64", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
        _eq = new Slide[10]; _eqVal = new Txt[10];
        for (int i = 0; i < 10; i++)
        {
            int n = i, x = 30 + i * 64;
            _eqVal[i] = new Txt { Text = Db(_s.Eq[i]), TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(x, 120, 56, 22) };
            _eq[i] = new Slide { Orientation = Orientation.Vertical, Minimum = -12, Maximum = 12, Value = _s.Eq[i], AutoSize = false, Bounds = new Rectangle(x + 6, 146, 45, 330) };
            _eq[i].ValueChanged += (_, _) =>
            {
                _eqVal[n].Text = Db(_eq[n].Value);
                if (_loading) return;
                _s.Eq[n] = _eq[n].Value;
                _loading = true; _preset.SelectedItem = "Eigene"; _loading = false;
                _s.EqPreset = "Eigene"; Dirty("eq");
            };
            p.Controls.Add(_eqVal[i]); p.Controls.Add(_eq[i]);
            p.Controls.Add(new Txt { Text = hz[i], ForeColor = Dim, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(x, 480, 56, 22) });
        }
        _refresh.Add(() =>
        {
            for (int i = 0; i < 10; i++) { _eq[i].Value = _s.Eq[i]; _eqVal[i].Text = Db(_s.Eq[i]); }
            _preset.SelectedItem = Presets.All.Any(x => x.Name == _s.EqPreset) ? _s.EqPreset : "Eigene";
        });
        p.Controls.Add(Note("Der Equalizer läuft direkt im Headset (−12 bis +12 dB).", 30, 520, 600, 30));
    }

    static string Db(int v) => v > 0 ? "+" + v : v.ToString();

    void ApplyPreset(string name, int[] gains)
    {
        _loading = true;
        for (int i = 0; i < 10; i++) _eq[i].Value = gains[i];
        _preset.SelectedItem = name;
        _loading = false;
        _s.Eq = (int[])gains.Clone(); _s.EqPreset = name; Dirty("eq");
    }

    void BuildMic(Surface p)
    {
        p.Controls.Add(Caption("Mithörton (eigene Stimme im Kopfhörer)", 28, 80));
        _side = Slider(p, 28, 106, 0, 100, _s.Sidetone, " %", v => { _s.Sidetone = v; Dirty("side"); });
        p.Controls.Add(Caption("Mikrofon-Pegel", 28, 190));
        _mic = Slider(p, 28, 216, 0, 100, Math.Max(0, Audio.GetVolume(1)), " %", v => Audio.SetVolume(1, v));
        _micMute = Check("Mikrofon stummschalten", 30, 296, Audio.GetMute(1));
        _micMute.CheckedChanged += (_, _) => { if (!_loading) Audio.SetMute(1, _micMute.Checked); };
        p.Controls.Add(_micMute);
        p.Controls.Add(Note("Mikrofonarm hoch = stumm, runter = wieder an (übernimmt dieses Programm, es muss dafür laufen). Das Lautstärkerad arbeitet direkt.", 30, 340, 620, 60));
    }

    void BuildLight(Surface p)
    {
        ZoneControls(p, "Logo", _s.Logo, 80);
        ZoneControls(p, "Seitenstreifen", _s.Strips, 300);
        p.Controls.Add(Note("Ohne Beleuchtung hält der Akku deutlich länger.", 30, 540, 600, 30));
    }

    void ZoneControls(Surface p, string title, Zone z, int y)
    {
        p.Controls.Add(Caption(title, 28, y));
        var fx = Combo(new Rectangle(30, y + 30, 200, 28), new[] { "Aus", "Feste Farbe", "Atmen", "Farbwechsel" }, null);
        fx.SelectedIndex = Math.Clamp(z.Effect, 0, 3);
        fx.SelectedIndexChanged += (_, _) => { z.Effect = fx.SelectedIndex; Dirty("light"); };
        var col = Flat("Farbe wählen", new Rectangle(250, y + 29, 160, 30));
        col.Solid = true;
        void Paint() { col.BackColor = ColorTranslator.FromHtml(z.Color); col.ForeColor = col.BackColor.GetBrightness() > 0.5f ? Color.Black : Color.White; col.Invalidate(); }
        Paint();
        col.Click += (_, _) =>
        {
            if (ColorPick.Ask(this, ColorTranslator.FromHtml(z.Color)) is not Color picked) return;
            z.Color = $"#{picked.R:X2}{picked.G:X2}{picked.B:X2}"; Paint(); Dirty("light");
        };
        p.Controls.Add(fx); p.Controls.Add(col);
        p.Controls.Add(new Txt { Text = "Helligkeit", ForeColor = Dim, Bounds = new Rectangle(30, y + 74, 100, 24) });
        Slider(p, 130, y + 70, 1, 100, z.Brightness, " %", v => { z.Brightness = v; Dirty("light"); });
        p.Controls.Add(new Txt { Text = "Dauer", ForeColor = Dim, Bounds = new Rectangle(30, y + 134, 100, 24) });
        Slider(p, 130, y + 130, 1, 20, Math.Clamp(z.PeriodMs / 1000, 1, 20), " s", v => { z.PeriodMs = v * 1000; Dirty("light"); });
    }

    void BuildKeys(Surface p)
    {
        var view = new DeviceView(Pictures.Load("headset")) { Bounds = new Rectangle(0, 68, 690, 350) };
        foreach (var at in new PointF[] { new(0.572f, 0.782f), new(0.572f, 0.710f), new(0.553f, 0.644f) }) // Lage aus den G-HUB-Daten
            view.Spots.Add(new Spot { Key = "G" + (view.Spots.Count + 1), OnPhoto = at, Left = true, Row = 2 - view.Spots.Count });
        p.Controls.Add(view);

        int key = 0;
        var caption = Caption("", 28, 424);
        var act = Combo(new Rectangle(30, 454, 260, 28), GKeyActions.All, _s.GKeys[0]);
        var pick = Flat("Programm wählen …", new Rectangle(305, 453, 190, 30));
        var path = new Txt { ForeColor = Dim, AutoEllipsis = true, Bounds = new Rectangle(30, 490, 630, 24) };
        p.Controls.AddRange(new Control[] { caption, act, pick, path, Note("G-Taste am Headset anklicken und belegen.", 30, 540, 630, 30) });

        void Show()
        {
            for (int i = 0; i < 3; i++)
            {
                var s = view.Spots[i];
                s.Text = _s.GKeys[i] == GKeyActions.Program && !string.IsNullOrEmpty(_s.GKeyPrograms[i]) ? Path.GetFileNameWithoutExtension(_s.GKeyPrograms[i]) : _s.GKeys[i];
                s.Selected = i == key;
            }
            caption.Text = "Taste G" + (key + 1);
            bool was = _loading; _loading = true;
            act.SelectedItem = _s.GKeys[key];
            _loading = was;
            pick.Visible = path.Visible = _s.GKeys[key] == GKeyActions.Program;
            path.Text = _s.GKeyPrograms[key];
            view.Redraw();
        }
        view.SpotClicked += i => { key = i; Show(); };
        act.SelectedIndexChanged += (_, _) => { if (_loading) return; _s.GKeys[key] = act.Text; _s.Save(); Show(); };
        pick.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Programme und Verknüpfungen|*.exe;*.lnk;*.bat|Alle Dateien|*.*", DereferenceLinks = false };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            _s.GKeyPrograms[key] = d.FileName; _s.Save(); Show();
        };
        _h.GKeyPressed += i => Post(async () => { view.Spots[i].Lit = true; view.Redraw(); await Task.Delay(300); view.Spots[i].Lit = false; view.Redraw(); });
        Show();
    }

    void BuildLock(Surface p)
    {
        _lockState = new Txt { Bounds = new Rectangle(30, 80, 630, 90) };
        p.Controls.Add(_lockState);
        var on = Flat("G HUB aussperren", new Rectangle(30, 190, 300, 40));
        on.Primary = true;
        var off = Flat("Sperre aufheben (G HUB zulassen)", new Rectangle(345, 190, 300, 40));
        on.Click += (_, _) => Lock(true);
        off.Click += (_, _) =>
        {
            if (Msg.Show(this, "G HUB darf das Headset danach wieder steuern. Sperre wirklich aufheben?", Program.Name, MessageBoxButtons.YesNo) == DialogResult.Yes) Lock(false);
        };
        p.Controls.AddRange(new Control[] { on, off });
        p.Controls.Add(Note("Gesperrt werden die Steuer- und Audioschnittstellen dieses Headsets. Die Maus wird unter „Maus-Setup“ übernommen.", 30, 300, 620, 60));
        ShowLockState();
    }

    void ShowLockState()
    {
        bool hid = Lockout.HidLocked(), logi = Lockout.LogitechAudioActive();
        _lockState.Text = (hid ? "✔ Steuerung: G HUB ist ausgesperrt." : "✖ Steuerung: G HUB kann zugreifen.") + "\n" +
                          (logi ? "✖ Audio: Logitech-Treiber ist aktiv." : "✔ Audio: reiner Windows-Treiber, ohne Logitech.") + "\n" +
                          (hid ? "• G HUB sieht den USB-Stecker noch und zeigt „blockiert“." : "• G HUB kann das Headset normal anzeigen.");
        _lockState.ForeColor = hid && !logi ? Accent : Color.Orange;
    }

    async void Lock(bool locked)
    {
        if (_busy) return;
        if (!Program.IsAdmin) { Msg.Show(this, "Dafür sind Administratorrechte nötig.", Program.Name); return; }
        _busy = true; UseWaitCursor = true; _h.Close();
        var log = new List<string>();
        try
        {
            await Task.Run(() =>
            {
                Lockout.SetHid(locked, log.Add);
                if (Lockout.LogitechAudioActive() == locked) Lockout.SetAudioDriver(!locked, log.Add);
                GHub.Refresh(log.Add);
            });
        }
        catch (Exception e) { Msg.Show(this, e.Message + "\n\n" + string.Join("\n", log), Program.Name); }
        _busy = false; UseWaitCursor = false; _online = false;
        _s.LockWanted = locked; _s.Save();
        ShowLockState(); Poll();
    }

    // ---------- Gerät ----------

    void Poll()
    {
        if (_busy) return;
        PollMouse();
        PollWheel();
        if (_s.LockWanted && !Offscreen && Program.IsAdmin)
        {
            bool needed = Lockout.NeedsRelock();
            if (!needed) _relockTried = false;
            else if (!_relockTried) { _relockTried = true; Lock(true); return; }
        }
        Headset.Battery b = null;
        if (_h.IsOpen || _h.Open()) b = _h.ReadBattery();
        if (b == null)
        {
            _online = false;
            _status.Text = _h.IsOpen ? "Headset ist ausgeschaltet" : _h.LastError;
            _battery.Text = "–"; _batteryDetail.Text = ""; _batteryPct = 0; _batteryBar.Invalidate();
            _tray.Text = Program.Name + " – Headset aus";
            return;
        }
        if (!_online)
        {
            _online = true;
            Dirty("eq"); Dirty("side"); Dirty("light");
            _h.CaptureGKeys(true);
        }
        else KeepLightsOff();
        _status.Text = "Headset verbunden";
        _batteryPct = b.Percent;
        _battery.Text = b.Percent + " %";
        _batteryDetail.Text = (b.Charging ? "Lädt" : "Akkubetrieb") + $" · {b.Millivolts / 1000.0:0.00} V (Schätzung aus der Spannung)";
        _batteryBar.Invalidate();
        _tray.Text = $"{Program.Name} – Akku {b.Percent} %";
        if (!b.Charging && b.Percent <= _s.LowBatteryPercent)
        {
            if (!_warned) _tray.ShowBalloonTip(5000, "Headset-Akku schwach", $"Noch etwa {b.Percent} % – bitte laden.", ToolTipIcon.Warning);
            _warned = true;
        }
        else if (b.Charging || b.Percent > _s.LowBatteryPercent + 5) _warned = false;
        if (Visible) SyncAudio();
    }

    void SyncAudio()
    {
        if (_vol == null || MouseButtons != MouseButtons.None) return;
        _loading = true;
        int v = Audio.GetVolume(0), m = Audio.GetVolume(1);
        if (v >= 0) _vol.Value = v;
        if (m >= 0) _mic.Value = m;
        _micMute.Checked = Audio.GetMute(1);
        _loading = false;
    }

    void Dirty(string what)
    {
        if (_loading) return;
        _dirty.Add(what); _apply.Stop(); _apply.Start();
    }

    void Flush()
    {
        _apply.Stop();
        if (_dirty.Count == 0) return;
        _s.Save();
        if (_h.IsOpen)
        {
            if (_dirty.Contains("eq")) _h.SetEq(_s.Eq);
            if (_dirty.Contains("side")) _h.SetSidetone(_s.Sidetone);
            if (_dirty.Contains("light")) { Light(0, _s.Logo); Light(1, _s.Strips); }
        }
        _dirty.Clear();
    }

    void Light(int i, Zone z, bool store = true) => _h.SetLight(i, z.Effect, ColorTranslator.FromHtml(z.Color), z.Brightness, z.PeriodMs, store);

    /// <summary>"Aus" bei jeder Abfrage erneut senden, falls das Headset zwischendurch neu gestartet ist.</summary>
    void KeepLightsOff()
    {
        if (_s.Logo.Effect == 0) Light(0, _s.Logo, false);
        if (_s.Strips.Effect == 0) Light(1, _s.Strips, false);
    }

    // ---------- G-Tasten ----------

    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
    static void Key(byte vk) { keybd_event(vk, 0, 1, IntPtr.Zero); keybd_event(vk, 0, 3, IntPtr.Zero); }

    void Run(string action, int key)
    {
        switch (action)
        {
            case GKeyActions.PlayPause: Key(0xB3); break;
            case GKeyActions.Next: Key(0xB0); break;
            case GKeyActions.Prev: Key(0xB1); break;
            case GKeyActions.MicMute:
                bool m = !Audio.GetMute(1); Audio.SetMute(1, m); SyncAudio();
                _tray.ShowBalloonTip(1500, Program.Name, m ? "Mikrofon stumm" : "Mikrofon an", ToolTipIcon.Info); break;
            case GKeyActions.SoundMute: Audio.SetMute(0, !Audio.GetMute(0)); break;
            case GKeyActions.EqNext:
                int i = Array.FindIndex(Presets.All, x => x.Name == _s.EqPreset);
                var next = Presets.All[(i + 1) % Presets.All.Length];
                ApplyPreset(next.Name, next.Gains); break;
            case GKeyActions.Light:
                bool on = _s.Logo.Effect == 0 && _s.Strips.Effect == 0;
                _s.Logo.Effect = _s.Strips.Effect = on ? 1 : 0; Dirty("light"); break;
            case GKeyActions.Program:
                // Über den Explorer starten, damit das Programm ohne Administratorrechte läuft
                if (File.Exists(_s.GKeyPrograms[key])) Process.Start("explorer.exe", "\"" + _s.GKeyPrograms[key] + "\"");
                break;
        }
    }

    // ---------- Bausteine ----------

    static Txt Caption(string t, int x, int y) => new() { Text = t, Font = new Font("Segoe UI Semibold", 11f), Bounds = new Rectangle(x, y, 500, 24) };
    static Txt Note(string t, int x, int y, int w, int h) => new() { Text = t, ForeColor = Dim, Bounds = new Rectangle(x, y, w, h) };

    static NeonButton Flat(string text, Rectangle r)
    {
        return new NeonButton { Text = text, Bounds = r, BackColor = Card, ForeColor = Fg, Cursor = Cursors.Hand };
    }

    static Drop Combo(Rectangle r, string[] items, string selected)
    {
        var c = new Drop { Bounds = r, BackColor = Card, ForeColor = Fg };
        c.Items.AddRange(items);
        if (selected != null) c.SelectedItem = items.Contains(selected) ? selected : items[^1];
        return c;
    }

    static Toggle Check(string t, int x, int y, bool value) => new() { Text = t, Checked = value, Bounds = new Rectangle(x, y, 620, 28) };

    Slide Slider(Surface p, int x, int y, int min, int max, int value, string unit, Action<int> changed)
    {
        int w = x > 100 ? 430 : 530;
        var t = new Slide { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), AutoSize = false, Bounds = new Rectangle(x, y, w, 32) };
        var l = new Txt { Text = t.Value + unit, Bounds = new Rectangle(x + w + 12, y + 4, 80, 24) };
        t.ValueChanged += (_, _) => { l.Text = t.Value + unit; if (!_loading) changed(t.Value); };
        p.Controls.Add(t); p.Controls.Add(l);
        return t;
    }
}
