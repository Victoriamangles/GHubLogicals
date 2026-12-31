using System.Diagnostics;

namespace GHubLogicals;

/// <summary>Seiten und Gerätepflege für die Maus.</summary>
sealed partial class MainForm
{
    readonly Mouse _m = new();
    MouseEngine _engine;
    int _mousePct = -1;
    Txt _mouseStatus, _mouseInfo, _dpiActive;
    DeviceView _mouseView;
    readonly bool[] _buttonDown = new bool[Mouse.ButtonCount];
    int _selected = 4;
    bool _layer;
    Drop _type, _value, _mode;
    Field _text;
    Slide _gap;
    Txt _gapText, _hint;
    NeonButton _record, _browse;
    Toggle _mouseControl, _anyMouse, _shiftLayer;
    UniversalMouse _universal;
    string _spotKey;

    void InitMouse()
    {
        _engine = new MouseEngine(_s, _m);
        _engine.Pressed += (i, down) => Post(() => { _buttonDown[i] = down; PaintRow(i); });
        _engine.Info += text => Post(() => { _tray.ShowBalloonTip(1000, Program.Name, text, ToolTipIcon.None); ShowDpi(); });
        _universal = new UniversalMouse(i => _s.UniversalButtons[i].Type is not (BindTypes.None or BindTypes.Default), (i, down) => _engine.Universal(i, down));
        if (!Offscreen) _universal.Active = _s.UniversalMouse;
        _engine.MicMute = () => Post(() => Run(GKeyActions.MicMute, 0));
        _m.Woke += () => Post(() => { if (_s.MouseControl) ApplyMouse(); });
    }

    void Post(Action a) { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); }

    // ---------- Gerät ----------

    void PollMouse()
    {
        if (Offscreen || !_s.MouseControl) { if (!_s.MouseControl) _mouseStatus.Text = _s.UniversalMouse ? "Zusatztasten aktiv" : "Maus: Standard"; return; }
        GHub.KeepStopped = true;
        if (GHub.Running()) GHub.Restart(_ => { });
        if (!_m.IsOpen)
        {
            if (_m.Open()) ApplyMouse();
        }
        else
        {
            var taken = _m.IsTaken(_engine.Map());
            if (taken == false) ApplyMouse();
            else if (taken == null) { _engine.StopAll(); _m.Close(); if (_m.Open()) ApplyMouse(); }
        }
        var b = _m.IsOpen ? _m.Battery() : null;
        _mousePct = b?.Percent ?? -1;
        _mouseStatus.Text = !_m.IsOpen ? "Keine Logitech-Maus" : _m.Count > 0 ? "Maus übernommen" : "Maus verbunden";
        _mouseInfo.Text = !_m.IsOpen ? "Keine Logitech-Maus erreichbar (aus, im Standby oder nicht angeschlossen)."
            : $"{_m.Name} · {(_m.Wireless ? "Empfänger" : "Kabel/Bluetooth")}{(b == null ? "" : $" · Akku {b.Value.Percent} %{(b.Value.Charging ? " (lädt)" : "")}")}";
        SetSpots();
    }

    void ApplyMouse()
    {
        if (!_m.IsOpen) return;
        _engine.StopAll();
        _m.Take(_engine.Map());
        _engine.ApplyDpi();
        _m.SetRate(_s.RateMs);
        _m.SetColor(_s.MouseLight ? ColorTranslator.FromHtml(_s.MouseColor) : Color.Black);
        SetSpots();
    }

    void ReleaseMouse()
    {
        _engine.StopAll();
        if (_m.IsOpen) { _m.Release(); _m.Close(); }
    }

    // ---------- Seite Maustasten ----------

    bool Any => _s.UniversalMouse;
    Binding[] Layer => Any ? _s.UniversalButtons : _layer ? _s.ShiftButtons : _s.Buttons;

    static readonly (string Name, float X, float Y, bool Left, int Row)[] G502Spots =
    {
        // Reihenfolge G1 bis G11: Name, Lage im Bild, Seite und Zeile des Fähnchens
        ("Links", .628f, .175f, true, 2), ("Rechts", .873f, .175f, false, 0), ("Radklick", .757f, .249f, false, 1),
        ("Daumen hinten", .189f, .744f, true, 5), ("Daumen Paddle", .283f, .331f, true, 0), ("Daumen Mitte", .363f, .212f, true, 1),
        ("Rad links", .686f, .285f, false, 3), ("Rad rechts", .826f, .285f, false, 2), ("hinterm Rad", .761f, .540f, false, 4),
        ("vorn links", .554f, .243f, true, 3), ("links hinten", .543f, .322f, true, 4)
    };
    static readonly (string Name, float X, float Y, bool Left, int Row)[] AnySpots =
    {
        ("Mittlere Taste", .755f, .25f, false, 2), ("Daumen hinten", .24f, .66f, true, 4), ("Daumen vorn", .30f, .44f, true, 2),
        ("Rad nach links", .71f, .21f, true, 0), ("Rad nach rechts", .80f, .21f, false, 0)
    };

    /// <summary>Punkte passend zur angeschlossenen Maus aufbauen.</summary>
    void SetSpots()
    {
        if (_mouseView == null) return;
        bool g502 = !Any && (!_m.IsOpen || _m.IsG502X);
        int count = Any ? 5 : g502 ? G502Spots.Length : _m.Count;
        var key = $"{Any}|{g502}|{count}";
        if (key == _spotKey) return;
        _spotKey = key;
        _mouseView.Spots.Clear();
        _mouseView.SetPhoto(Pictures.Load(g502 || Any ? "mouse" : "mouse_top"));
        for (int i = 0; i < count; i++)
        {
            if (Any || g502)
            {
                var x = (Any ? AnySpots : G502Spots)[i];
                _mouseView.Spots.Add(new Spot { Key = Any ? x.Name : $"G{i + 1} · {x.Name}", OnPhoto = new PointF(x.X, x.Y), Left = x.Left, Row = x.Row });
            }
            else
            {
                // Unbekanntes Modell: Tasten der Reihe nach links und rechts
                bool left = i % 2 == 0;
                _mouseView.Spots.Add(new Spot { Key = $"Taste G{i + 1}", OnPhoto = new PointF(left ? .36f : .64f, .12f + i / 2 * .1f), Left = left, Row = i / 2 });
            }
        }
        if (_selected >= count) _selected = count > 1 ? 1 : 0;
        if (_type != null) ShowBinding();
    }

    void BuildMouseKeys(Surface p)
    {
        _mouseView = new DeviceView(Pictures.Load("mouse")) { Bounds = new Rectangle(0, 68, 690, 334) };
        _mouseView.SpotClicked += i => { _selected = i; ShowBinding(); };
        p.Controls.Add(_mouseView);
        var shift = _shiftLayer = Check("G-Shift-Ebene", 300, 27, false);
        shift.Width = 160;
        shift.CheckedChanged += (_, _) => { _layer = shift.Checked; ShowBinding(); };
        _anyMouse = Check("Jede Maus (alle Marken)", 470, 27, _s.UniversalMouse);
        _anyMouse.Width = 215;
        _anyMouse.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            _s.UniversalMouse = _anyMouse.Checked; _s.Save();
            if (!Offscreen) _universal.Active = _s.UniversalMouse;
            _selected = 1;
            shift.Visible = !Any;
            SetSpots();
        };
        shift.Visible = !Any;

        _type = Combo(new Rectangle(30, 412, 200, 28), BindTypes.All, null);
        _value = Combo(new Rectangle(240, 412, 260, 28), new[] { "" }, null);
        _text = new Field { Bounds = new Rectangle(240, 411, 420, 30), BackColor = Card, ForeColor = Fg };
        _record = Flat("Aufnehmen …", new Rectangle(30, 452, 150, 30));
        _browse = Flat("Programm wählen …", new Rectangle(30, 452, 190, 30));
        _mode = Combo(new Rectangle(190, 453, 250, 28), BindTypes.Modes, null);
        _gapText = new Txt { ForeColor = Dim, Bounds = new Rectangle(448, 456, 238, 24) };
        _gap = new Slide { Minimum = 5, Maximum = 1000, AutoSize = false, Bounds = new Rectangle(30, 488, 420, 32) };
        _hint = Note("", 30, 526, 630, 66);
        p.Controls.AddRange(new Control[] { shift, _anyMouse, _type, _value, _text, _record, _browse, _mode, _gapText, _gap, _hint });

        _type.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            var b = Layer[_selected];
            b.Type = _type.Text; b.Steps = new(); b.Mode = BindTypes.Hold;
            b.Value = b.Type switch { BindTypes.Mouse => BindTypes.MouseValues[0], BindTypes.Media => BindTypes.MediaValues[0], BindTypes.Dpi => BindTypes.DpiValues[0], _ => "" };
            ShowBinding(); SaveBindings();
        };
        _value.SelectedIndexChanged += (_, _) => { if (!_loading) { Layer[_selected].Value = _value.Text; SaveBindings(); } };
        _text.Leave += (_, _) => CommitText();
        _text.KeyDown += (_, e) => { if (e.KeyCode == Keys.Return) { e.SuppressKeyPress = true; CommitText(); } };
        _mode.SelectedIndexChanged += (_, _) => { if (!_loading) { Layer[_selected].Mode = _mode.Text; SaveBindings(); } };
        _gap.ValueChanged += (_, _) => { _gapText.Text = $"Wiederholpause: {_gap.Value} ms"; if (!_loading) { Layer[_selected].Gap = _gap.Value; SaveBindings(); } };
        _record.Click += (_, _) =>
        {
            bool combo = Layer[_selected].Type == BindTypes.Key;
            using var d = new Recorder(combo);
            if (d.ShowDialog(this) != DialogResult.OK || d.Result.Length == 0) return;
            _text.Text = d.Result; CommitText();
        };
        _browse.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Programme und Verknüpfungen|*.exe;*.lnk;*.bat|Alle Dateien|*.*", DereferenceLinks = false };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            _text.Text = d.FileName; CommitText();
        };
        SetSpots();
        ShowBinding();
        _refresh.Add(ShowBinding);
    }

    void CommitText()
    {
        var b = Layer[_selected];
        if (b.Type == BindTypes.Macro) b.Steps = _text.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        else if (b.Type is BindTypes.Key or BindTypes.Program) b.Value = _text.Text.Trim();
        else if (b.Type == BindTypes.Text) b.Value = _text.Text.Replace("\\n", "\n");
        else return;
        SaveBindings();
    }

    void SaveBindings()
    {
        _s.Save();
        for (int i = 0; i < Mouse.ButtonCount; i++) PaintRow(i);
        if (!Any && _s.MouseControl && !Offscreen) ApplyMouse();
    }

    void ShowBinding()
    {
        bool was = _loading; _loading = true;
        var b = Layer[_selected];
        bool locked = !Any && _selected == 0;
        _type.SelectedItem = b.Type;
        _type.Enabled = !locked;
        var values = b.Type switch { BindTypes.Mouse => BindTypes.MouseValues, BindTypes.Media => BindTypes.MediaValues, BindTypes.Dpi => BindTypes.DpiValues, _ => null };
        _value.Visible = values != null && !locked;
        if (values != null) { _value.Items.Clear(); _value.Items.AddRange(values); _value.SelectedItem = b.Value; }
        bool text = b.Type is BindTypes.Key or BindTypes.Macro or BindTypes.Text or BindTypes.Program;
        _text.Visible = text;
        _text.Text = b.Type == BindTypes.Macro ? string.Join(" ", b.Steps) : b.Value.Replace("\n", "\\n");
        _record.Visible = b.Type is BindTypes.Key or BindTypes.Macro;
        _browse.Visible = b.Type == BindTypes.Program;
        _mode.Visible = _gap.Visible = _gapText.Visible = b.Type == BindTypes.Macro;
        _mode.SelectedItem = b.Mode;
        _gap.Value = Math.Clamp(b.Gap, 5, 1000);
        _gapText.Text = $"Wiederholpause: {_gap.Value} ms";
        _hint.Text = locked ? "G1 bleibt immer Linksklick, damit du dich nicht aussperren kannst."
            : b.Type switch
            {
                BindTypes.Macro => "Schritte: +Taste drückt, -Taste lässt los, 50ms wartet. Maustasten: Maus1 (links), Maus2 (rechts), Maus3 (Mitte).",
                BindTypes.Key => "Zum Beispiel Strg+Umschalt+Esc oder Alt+F4. Enter übernimmt.",
                BindTypes.Program => "Pfad zu einem Programm oder eine Internetadresse. Enter übernimmt.",
                BindTypes.Text => "Der Text wird beim Drücken getippt (\\n = Enter).",
                _ => _layer ? "„Keine“ in der G-Shift-Ebene = Taste behält ihre normale Belegung." : Any ? "Funktioniert mit jeder Maus. „Keine“ oder „Standard“ = Taste bleibt, wie sie ist. DPI-Funktionen brauchen eine Logitech-Maus."
                    : "Punkt an der Maus anklicken und belegen. „Standard“ = Taste macht, was die Maus selbst vorsieht."
            };
        _loading = was;
        for (int i = 0; i < Mouse.ButtonCount; i++) PaintRow(i);
    }

    void PaintRow(int i)
    {
        if (_mouseView == null || i >= _mouseView.Spots.Count) return;
        var s = _mouseView.Spots[i];
        s.Text = i == 0 && !Any ? "Linksklick (fest)" : Layer[i].ToString();
        s.Selected = i == _selected;
        s.Lit = !Any && _buttonDown[i];
        _mouseView.Redraw();
    }

    // ---------- Seite Maus-Setup ----------

    void BuildMouseSetup(Surface p)
    {
        _mouseControl = Check("Maus mit diesem Programm steuern (ein laufendes G HUB wird beendet)", 30, 78, _s.MouseControl);
        _mouseInfo = new Txt { ForeColor = Dim, Text = "–", Bounds = new Rectangle(30, 112, 630, 24) };
        _mouseControl.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            _s.MouseControl = _mouseControl.Checked; _s.Save();
            if (!_s.MouseControl) { ReleaseMouse(); GHub.KeepStopped = false; GHub.Start(); }
            Poll();
        };
        p.Controls.AddRange(new Control[] { _mouseControl, _mouseInfo });

        p.Controls.Add(Caption("DPI-Stufen (mit Komma getrennt)", 28, 152));
        var levels = new Field { Text = string.Join(", ", _s.DpiLevels), Bounds = new Rectangle(30, 178, 400, 30), BackColor = Card, ForeColor = Fg };
        _dpiActive = new Txt { ForeColor = Dim, Bounds = new Rectangle(445, 182, 220, 24) };
        void Commit()
        {
            var v = levels.Text.Split(',', ';').Select(x => int.TryParse(x.Trim(), out int d) ? Math.Clamp(d / 50 * 50, 100, 25600) : 0).Where(d => d > 0).ToArray();
            if (v.Length > 0) { _s.DpiLevels = v; _s.DpiIndex = Math.Clamp(_s.DpiIndex, 0, v.Length - 1); _s.Save(); if (!Offscreen) _engine.ApplyDpi(); }
            levels.Text = string.Join(", ", _s.DpiLevels); ShowDpi();
        }
        levels.Leave += (_, _) => Commit();
        levels.KeyDown += (_, e) => { if (e.KeyCode == Keys.Return) { e.SuppressKeyPress = true; Commit(); } };
        p.Controls.Add(levels); p.Controls.Add(_dpiActive);
        ShowDpi();
        _refresh.Add(() => { levels.Text = string.Join(", ", _s.DpiLevels); ShowDpi(); });

        p.Controls.Add(Caption("DPI-Shift (solange gehalten)", 28, 226));
        var shift = new Slide { Minimum = 2, Maximum = 512, Value = Math.Clamp(_s.DpiShift / 50, 2, 512), AutoSize = false, Bounds = new Rectangle(30, 252, 530, 32) };
        var shiftText = new Txt { Text = _s.DpiShift + " DPI", Bounds = new Rectangle(572, 256, 100, 24) };
        shift.ValueChanged += (_, _) => { _s.DpiShift = shift.Value * 50; shiftText.Text = _s.DpiShift + " DPI"; _s.Save(); };
        p.Controls.Add(shift); p.Controls.Add(shiftText);

        p.Controls.Add(Caption("Abfragerate", 28, 298));
        int[] ms = { 1, 2, 4, 8 };
        var rate = Combo(new Rectangle(30, 326, 200, 28), new[] { "1000 Hz", "500 Hz", "250 Hz", "125 Hz" }, null);
        rate.SelectedIndex = Math.Max(0, Array.IndexOf(ms, _s.RateMs));
        rate.SelectedIndexChanged += (_, _) => { _s.RateMs = ms[rate.SelectedIndex]; _s.Save(); if (!Offscreen) _m.SetRate(_s.RateMs); };
        p.Controls.Add(rate);

        p.Controls.Add(Caption("Beleuchtung Maus", 28, 376));
        var light = Check("Licht an", 30, 404, _s.MouseLight);
        var col = Flat("Farbe wählen", new Rectangle(30, 440, 200, 30));
        col.Solid = true;
        void Paint() { col.BackColor = ColorTranslator.FromHtml(_s.MouseColor); col.ForeColor = col.BackColor.GetBrightness() > 0.5f ? Color.Black : Color.White; col.Invalidate(); }
        void Send() { _s.Save(); if (!Offscreen) _m.SetColor(_s.MouseLight ? ColorTranslator.FromHtml(_s.MouseColor) : Color.Black); }
        Paint();
        light.CheckedChanged += (_, _) => { _s.MouseLight = light.Checked; Send(); };
        col.Click += (_, _) =>
        {
            if (ColorPick.Ask(this, ColorTranslator.FromHtml(_s.MouseColor)) is not Color picked) return;
            _s.MouseColor = $"#{picked.R:X2}{picked.G:X2}{picked.B:X2}"; Paint(); Send();
        };
        p.Controls.Add(light); p.Controls.Add(col);
        _refresh.Add(() => { light.Checked = _s.MouseLight; Paint(); });
    }

    void ShowDpi()
    {
        if (_dpiActive != null) _dpiActive.Text = $"aktiv: {_s.DpiLevels[Math.Clamp(_s.DpiIndex, 0, _s.DpiLevels.Length - 1)]} DPI";
    }
}

/// <summary>Nimmt Tasten und Mausklicks auf.</summary>
sealed class Recorder : DarkForm
{
    readonly bool _combo;
    readonly List<string> _steps = new();
    readonly HashSet<Keys> _held = new();
    readonly List<string> _keys = new();
    readonly Stopwatch _time = new();
    readonly Label _show;
    public string Result => _combo ? string.Join("+", _keys) : string.Join(" ", _steps);

    public Recorder(bool combo)
    {
        _combo = combo;
        Text = combo ? "Tastenkombination drücken" : "Makro aufnehmen";
        ClientSize = new Size(460, 300); KeyPreview = true;
        _show = new Label { Bounds = new Rectangle(16, 52, 428, 180), BackColor = Color.FromArgb(10, 13, 17), Padding = new Padding(10),
            Text = combo ? "Jetzt die Kombination drücken." : "Jetzt Tasten drücken; Mausklicks in diesem Feld zählen mit." };
        var ok = new NeonButton { Text = "Übernehmen", Primary = true, Bounds = new Rectangle(16, 248, 208, 36), BackColor = MainForm.Card, ForeColor = MainForm.Fg };
        var cancel = new NeonButton { Text = "Abbrechen", Bounds = new Rectangle(236, 248, 208, 36), BackColor = MainForm.Card, ForeColor = MainForm.Fg };
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; };
        _show.MouseDown += (_, e) => Mouse_(e.Button, true);
        _show.MouseUp += (_, e) => Mouse_(e.Button, false);
        Controls.AddRange(new Control[] { _show, ok, cancel });
    }


    // auch Tab, Enter, Pfeile, Alt usw. abfangen
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var k = keyData & Keys.KeyCode;
        if (_held.Add(k)) Add(Input.Name(k), true);
        return true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (_held.Remove(e.KeyCode)) Add(Input.Name(e.KeyCode), false);
        e.SuppressKeyPress = true;
    }

    void Mouse_(MouseButtons b, bool down)
    {
        if (_combo) return;
        Add("Maus" + b switch { MouseButtons.Right => 2, MouseButtons.Middle => 3, MouseButtons.XButton1 => 4, MouseButtons.XButton2 => 5, _ => 1 }, down);
    }

    void Add(string name, bool down)
    {
        if (_combo)
        {
            if (down) { if (_held.Count == 1) _keys.Clear(); _keys.Add(name); }
        }
        else
        {
            if (_steps.Count > 0) _steps.Add(Math.Clamp(_time.ElapsedMilliseconds, 1, 5000) + "ms");
            _steps.Add((down ? "+" : "-") + name);
            _time.Restart();
        }
        _show.Text = Result;
    }
}
