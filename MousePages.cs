using System.Diagnostics;

namespace GHubLogicals;

/// <summary>Seiten und Gerätepflege für die Maus.</summary>
sealed partial class MainForm
{
    readonly Mouse _m = new();
    MouseEngine _engine;
    int _mousePct = -1;
    Txt _mouseStatus, _mouseInfo, _dpiActive, _shiftWhere;
    DeviceView _mouseView;
    AssignPanel _mousePanel;
    int _selected = 4;
    bool _layer;
    Toggle _mouseControl, _anyMouse, _shiftLayer;
    UniversalMouse _universal;
    string _spotKey;
    bool _fromSide;              // Maus von der Seite statt von oben
    NeonButton _turn;

    void InitMouse()
    {
        _engine = new MouseEngine(_s, _m);
        _engine.Info += text => Post(() => { _tray.ShowBalloonTip(1000, Program.Name, text, ToolTipIcon.None); ShowDpi(); });
        _universal = new UniversalMouse(i => _s.UniversalButtons[i].Type is not (BindTypes.None or BindTypes.Default), (i, down) => _engine.Universal(i, down));
        if (!Offscreen) _universal.Active = _s.UniversalMouse;
        _engine.Function = action => Post(() => Run(action));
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

    // Reihenfolge wie die Maus ihre Tasten meldet; die Nummer ist zugleich die Taste im Ersatzmodell.
    // Gemessen am Gerät: die Fadenkreuz-Taste am Daumen meldet sich als Nummer 8, die Taste hinter dem Rad als 4.
    static readonly string[] G502Names =
    {
        "G1 · Linksklick", "G2 · Rechtsklick", "G3 · Radklick", "G4 · Daumen hinten", "G9 · hinterm Rad", "G5 · Daumen vorn",
        "Rad nach links", "Rad nach rechts", "G6 · DPI-Shift-Taste (Fadenkreuz)", "G8 · vorn links", "G7 · links hinten",
    };
    // Umrisse auf dem Foto (806 × 660), gleiche Reihenfolge wie die Namen
    static PointF[] M(params float[] xy) => Spot.Px(806, 660, xy);
    static readonly PointF[][] G502Shapes =
    {
        M(477,43, 563,17, 567,377, 435,419, 457,180, 473,47),
        M(646,4, 730,53, 767,143, 769,315, 657,348),
        M(590,130, 603,125, 627,128, 635,133, 637,247, 623,252, 590,250, 583,245),
        M(117,444, 130,437, 166,500, 151,501, 150,520),
        M(600,342, 626,334, 627,368, 607,375, 600,370),
        M(238,155, 245,135, 333,122, 333,142),
        M(542,177, 567,167, 568,213, 542,203),
        M(653,173, 673,180, 675,202, 653,210),
        M(172,193, 242,183, 282,237, 213,247),
        M(453,48, 472,47, 458,177, 428,172, 442,67),
        M(422,200, 456,183, 438,355, 407,317, 405,293),
    };
    // Lage derselben Umrisse auf dem Foto der ganzen Maus von oben (mouse_top, ohne die Ausschnitte links)
    static PointF OnTop(PointF p) => new((p.X * 804 - 346) / 458, p.Y * 660 / 661.4f);
    // Seitenfoto (1000 × 418): die drei Daumentasten. Gibt es das Foto, stehen sie nur dort.
    static PointF[] MSide(params float[] xy) => Spot.Smooth(.008f, Spot.Px(1000, 418, xy));
    static readonly Dictionary<int, PointF[]> SideShapes = new()
    {
        [3] = MSide(560,160, 640,148, 709,133, 711,138, 697,182, 690,186, 565,207, 563,190),
        [5] = MSide(406,182, 416,188, 480,175, 545,164, 549,168, 550,209, 500,219, 400,237, 382,242),
        [8] = MSide(312,270, 350,262, 409,255, 418,262, 468,322, 467,331, 425,341, 378,346, 370,341),
    };
    // „Jede Maus“: Mitte, Daumen hinten, Daumen vorn, Rad links, Rad rechts
    static readonly (string Name, int Part)[] AnySpots =
        { ("Mittlere Taste", 2), ("Daumen hinten", 3), ("Daumen vorn", 5), ("Rad nach links", 6), ("Rad nach rechts", 7) };

    static readonly string[] MouseCats = { BindTypes.None, BindTypes.Default, BindTypes.Mouse, BindTypes.Key, BindTypes.Macro, BindTypes.Text,
        BindTypes.Media, BindTypes.Dpi, BindTypes.Function, BindTypes.Program, BindTypes.GShift };

    /// <summary>Umrisse passend zur angeschlossenen Maus aufbauen.</summary>
    void SetSpots()
    {
        if (_mouseView == null) return;
        bool g502 = !Any && (!_m.IsOpen || _m.IsG502X);
        int count = Any ? AnySpots.Length : g502 ? G502Names.Length : _m.Count;
        bool turns = (g502 || Any) && Pictures.Has("mouse_top") && Pictures.Has("mouse_side");
        if (!turns) _fromSide = false;
        var key = $"{Any}|{g502}|{count}|{turns}|{_fromSide}";
        if (key == _spotKey) return;
        _spotKey = key;
        _mouseView.Spots.Clear();
        _turn.Visible = turns;
        _turn.Text = _fromSide ? "Von oben zeigen" : "Maus wenden: Seite";
        _turn.Invalidate();
        _mouseView.Show(_fromSide ? "mouse_side" : (g502 || Any) && !turns ? "mouse" : "mouse_top", () => g502 || Any ? Model3D.Mouse() : Model3D.OtherMouse(count));
        for (int i = 0; i < count; i++)
        {
            if (Any) _mouseView.Spots.Add(new Spot { Key = AnySpots[i].Name, Part = AnySpots[i].Part, Polys = Shape(AnySpots[i].Part) });
            else if (g502) _mouseView.Spots.Add(new Spot { Key = G502Names[i], Part = i, Polys = Shape(i) });
            else
            {
                // Unbekanntes Modell: die Lage der Tasten ist nicht bekannt, deshalb beschriftete Felder neben der Maus
                float x = i % 2 == 0 ? -.3f : 1.06f, y = .06f + i / 2 * .115f;
                _mouseView.Spots.Add(new Spot
                {
                    Key = $"Taste G{i + 1}", Part = i, Label = !_mouseView.HasPhoto && (i is 0 or 1 or 2 or 3 or 5 or 6 or 7) ? null : $"G{i + 1}",
                    Poly = new PointF[] { new(x, y), new(x + .24f, y), new(x + .24f, y + .09f), new(x, y + .09f) }
                });
            }
        }
        if (_selected >= count) _selected = count > 1 ? 1 : 0;
        // die gewählte Taste muss in dieser Ansicht zu sehen sein
        if (_mouseView.Spots[_selected].Polys.Length == 0) _selected = _mouseView.Spots.FindIndex(s => s.Polys.Length > 0);
        ShowBinding();

        PointF[][] Shape(int part) => _fromSide
            ? SideShapes.TryGetValue(part, out var side) ? new[] { side } : Array.Empty<PointF[]>()
            : !turns ? new[] { G502Shapes[part] }
            : SideShapes.ContainsKey(part) ? Array.Empty<PointF[]>() : new[] { Array.ConvertAll(G502Shapes[part], OnTop) };
    }

    /// <summary>Maus wenden: von oben oder von der Seite mit den Daumentasten.</summary>
    public void TurnMouse()
    {
        _fromSide = !_fromSide;
        SetSpots();
    }

    void BuildMouseKeys(Surface p)
    {
        _mouseView = new DeviceView("mouse", Model3D.Mouse) { Bounds = new Rectangle(14, 62, 862, 378) };
        _mouseView.SpotClicked += i => { _selected = i; ShowBinding(); };
        _mouseView.Turned += TurnMouse;
        _turn = Flat("", new Rectangle(270, 22, 180, 32));
        _turn.Click += (_, _) => TurnMouse();
        _mousePanel = new AssignPanel { Bounds = new Rectangle(14, 446, 862, 262) };
        _mousePanel.Changed += SaveBindings;
        var shift = _shiftLayer = Check("G-Shift-Ebene", 480, 27, false);
        shift.Width = 165;
        shift.CheckedChanged += (_, _) => { _layer = shift.Checked; ShowBinding(); };
        _anyMouse = Check("Jede Maus (alle Marken)", 660, 27, _s.UniversalMouse);
        _anyMouse.Width = 220;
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
        p.Controls.AddRange(new Control[] { shift, _anyMouse, _turn, _mouseView, _mousePanel });
        SetSpots();
        ShowBinding();
        _refresh.Add(ShowBinding);
    }

    void SaveBindings()
    {
        _s.Save();
        ShowBinding();
        if (!Any && _s.MouseControl && !Offscreen) ApplyMouse();
    }

    void ShowBinding()
    {
        if (_mousePanel == null || _selected >= _mouseView.Spots.Count) return;
        bool locked = !Any && _selected == 0;
        var name = _mouseView.Spots[_selected].Key + (_layer && !Any ? "  (G-Shift)" : "");
        var cats = Any ? MouseCats.Where(c => c != BindTypes.GShift).ToArray() : MouseCats;
        var info = locked ? "G1 bleibt immer Linksklick, damit du dich nicht aussperren kannst."
            : _layer && !Any ? "„Keine“ in der G-Shift-Ebene = Taste behält ihre normale Belegung."
            : Any ? "Funktioniert mit jeder Maus. „Keine“ oder „Standard“ = Taste bleibt, wie sie ist. DPI braucht eine Logitech-Maus."
            : "Taste an der Maus anklicken, Art wählen, Aktion anklicken. Gespeichert wird sofort.";
        _mousePanel.Show(name, Layer[_selected], cats, info, locked);
        for (int i = 0; i < Mouse.ButtonCount; i++) PaintRow(i);
        ShowShiftWhere();
    }

    void PaintRow(int i)
    {
        if (_mouseView == null || i >= _mouseView.Spots.Count) return;
        var s = _mouseView.Spots[i];
        s.Text = i == 0 && !Any ? "Linksklick (fest)" : Layer[i].ToString();
        s.Selected = i == _selected;
        _mouseView.Redraw();
    }

    /// <summary>Zeigt auf der Setup-Seite, auf welcher Taste DPI-Shift wirklich liegt.</summary>
    void ShowShiftWhere()
    {
        if (_shiftWhere == null) return;
        var keys = Enumerable.Range(0, G502Names.Length).Where(i => _s.Buttons[i].Type == BindTypes.Dpi && _s.Buttons[i].Value == BindTypes.DpiValues[3])
            .Select(i => G502Names[i]).ToArray();
        _shiftWhere.Text = keys.Length > 0 ? "Liegt auf: " + string.Join(", ", keys) : "Liegt noch auf keiner Taste – unter „Maustasten“ → DPI zuweisen.";
        _shiftWhere.ForeColor = keys.Length > 0 ? Accent : Color.Orange;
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
        _shiftWhere = new Txt { Bounds = new Rectangle(270, 228, 420, 22) };
        p.Controls.Add(_shiftWhere);
        ShowShiftWhere();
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
