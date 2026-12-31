using System.Drawing.Drawing2D;

#pragma warning disable WFO1000
namespace GHubLogicals;

/// <summary>Belegungs-Banner unter dem Gerätebild: Art wählen, dann alles anklicken (Stil wie in G HUB).</summary>
sealed class AssignPanel : Control
{
    Binding _b;
    string _title = "", _cat = BindTypes.None, _info = "";
    string[] _cats = Array.Empty<string>();
    bool _locked;
    public event Action Changed;

    readonly List<(RectangleF At, Action Click)> _hits = new();
    int _hover = -1;

    static readonly Dictionary<string, string> Short = new()
    {
        [BindTypes.Key] = "Tasten", [BindTypes.Text] = "Text", [BindTypes.Program] = "Programm"
    };
    static readonly string[] Quick = { "Strg+C", "Strg+V", "Strg+X", "Strg+Z", "Strg+S", "Alt+Tab", "Alt+F4", "Win+D", "Win+Umschalt+S", "Strg+Umschalt+Esc", "Enter", "Esc", "Leertaste", "Entf", "F5", "F11" };

    public AssignPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
    }

    /// <summary>Belegung anzeigen. Die Art-Reiter wechseln nur die Ansicht, erst ein Klick auf eine Aktion ändert etwas.</summary>
    public void Show(string title, Binding b, string[] cats, string info, bool locked = false)
    {
        if (!ReferenceEquals(b, _b) || title != _title) _cat = cats.Contains(b.Type) ? b.Type : cats[0];
        _title = title; _b = b; _cats = cats; _info = info; _locked = locked;
        Invalidate();
    }

    void Set(string type, string value)
    {
        _b.Type = type; _b.Value = value; _b.Steps = new(); _b.Mode = BindTypes.Hold;
        Done();
    }

    void Done() { Invalidate(); Changed?.Invoke(); }

    /// <summary>Makro anfangen, ohne ein vorhandenes zu verlieren.</summary>
    void Macro(Action<List<string>> edit)
    {
        if (_b.Type != BindTypes.Macro) { _b.Type = BindTypes.Macro; _b.Value = ""; _b.Steps = new(); _b.Mode = BindTypes.Hold; }
        edit(_b.Steps);
        Done();
    }

    static void Tap(List<string> steps, params string[] keys)
    {
        if (steps.Count > 0) steps.Add("50ms");
        foreach (var k in keys) steps.Add("+" + k);
        steps.Add("30ms");
        foreach (var k in keys.Reverse()) steps.Add("-" + k);
    }

    string Record(bool combo)
    {
        using var d = new Recorder(combo);
        return d.ShowDialog(FindForm()) == DialogResult.OK ? d.Result : "";
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Hit(e.Location);
        if (h != _hover) { _hover = h; Invalidate(); }
        Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Hit(e.Location) is int i && i >= 0) { Focus(); _hits[i].Click(); }
        base.OnMouseUp(e);
    }

    int Hit(Point p)
    {
        float k = DeviceDpi / 96f;
        return _hits.FindIndex(h => h.At.Contains(p.X / k, p.Y / k));
    }

    Graphics _g;
    Font _font, _bold, _head;
    float _x, _y, _w;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = _g = e.Graphics;
        Matrix.Paint(this, g);
        _hits.Clear();
        if (_b == null) return;
        float k = DeviceDpi / 96f;
        g.ScaleTransform(k, k);   // ab hier wird in 96-dpi-Punkten gezeichnet
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        _w = Width / k;
        float tall = Height / k;
        using var font = _font = new Font("Segoe UI", 13f, GraphicsUnit.Pixel);
        using var bold = _bold = new Font("Segoe UI Semibold", 13f, GraphicsUnit.Pixel);
        using var head = _head = new Font("Segoe UI Semibold", 17f, GraphicsUnit.Pixel);

        using (var card = Matrix.Round(new RectangleF(.5f, .5f, _w - 1.5f, tall - 1.5f), 16))
        {
            using var fill = new SolidBrush(Color.FromArgb(215, MainForm.Card));
            using var edge = new Pen(Color.FromArgb(150, MainForm.Line));
            g.FillPath(fill, card); g.DrawPath(edge, card);
        }
        float named = g.MeasureString(_title, head).Width;
        Write(_title, head, MainForm.Fg, 16, 10, named + 4);
        Write(_locked ? "" : "Jetzt: " + _b, font, MainForm.Accent, 30 + named, 13, _w - named - 46);
        if (_locked) { Write(_info, font, MainForm.Dim, 16, 48, _w - 32, 80); return; }

        _x = 16; _y = 42;
        foreach (var c in _cats)
        {
            var cat = c;
            Tile(Short.GetValueOrDefault(c, c), c == _cat, () => { _cat = cat; Invalidate(); }, 54, 30);
        }
        using (var line = new Pen(Color.FromArgb(90, MainForm.Line))) g.DrawLine(line, 16, _y + 39, _w - 16, _y + 39);
        _x = 16; _y += 48;

        switch (_cat)
        {
            case BindTypes.Default: Simple("Standard übernehmen", BindTypes.Default, "Die Taste macht wieder das, was das Gerät selbst vorsieht."); break;
            case BindTypes.None: Simple("Keine Aktion übernehmen", BindTypes.None, "Die Taste löst nichts aus."); break;
            case BindTypes.GShift: Simple("G-Shift auf diese Taste legen", BindTypes.GShift, "Solange gehalten, gilt die zweite Belegungsebene."); break;
            case BindTypes.Mouse: Values(BindTypes.MouseValues); break;
            case BindTypes.Media: Values(BindTypes.MediaValues); break;
            case BindTypes.Dpi: Values(BindTypes.DpiValues); break;
            case BindTypes.Function: Values(BindTypes.FunctionValues); break;
            case BindTypes.Key:
                Tile("● Kombination aufnehmen …", false, () => { var r = Record(true); if (r.Length > 0) Set(BindTypes.Key, r); });
                Break(40);
                foreach (var q in Quick)
                {
                    var v = q;
                    Tile(q, _b.Type == BindTypes.Key && _b.Value == q, () => Set(BindTypes.Key, v), 70);
                }
                break;
            case BindTypes.Text:
                Tile("Text eingeben …", false, () =>
                {
                    var t = Prompt.Ask(FindForm(), "Text tippen", _b.Type == BindTypes.Text ? _b.Value.Replace("\n", "\\n") : "");
                    if (t != null) Set(BindTypes.Text, t.Replace("\\n", "\n"));
                });
                Break(42);
                Write(_b.Type == BindTypes.Text ? "Getippt wird: " + _b.Value.Replace("\n", " ⏎ ") : "Der Text wird beim Drücken der Taste getippt (\\n = Enter).", font, MainForm.Dim, 16, _y, _w - 32, 60);
                break;
            case BindTypes.Program:
                Tile("Programm wählen …", false, () =>
                {
                    using var d = new OpenFileDialog { Filter = "Programme und Verknüpfungen|*.exe;*.lnk;*.bat|Alle Dateien|*.*", DereferenceLinks = false };
                    if (d.ShowDialog(FindForm()) == DialogResult.OK) Set(BindTypes.Program, d.FileName);
                });
                Tile("Webadresse eingeben …", false, () =>
                {
                    var t = Prompt.Ask(FindForm(), "Webadresse", "https://");
                    if (!string.IsNullOrWhiteSpace(t)) Set(BindTypes.Program, t.Trim());
                });
                Break(42);
                Write(_b.Type == BindTypes.Program ? _b.Value : "Startet das Programm oder öffnet die Seite ohne Administratorrechte.", font, MainForm.Dim, 16, _y, _w - 32, 40);
                break;
            case BindTypes.Macro: Macros(tall); break;
        }
        if (_cat != BindTypes.Macro && _info.Length > 0) Write(_info, font, MainForm.Dim, 16, tall - 24, _w - 32);
    }

    void Simple(string button, string type, string explain)
    {
        Tile(button, _b.Type == type, () => Set(type, ""));
        Break(42);
        Write(explain, _font, MainForm.Dim, 16, _y, _w - 32);
    }

    void Values(string[] values)
    {
        var type = _cat;
        foreach (var value in values)
        {
            var v = value;
            Tile(v, _b.Type == type && _b.Value == v, () => Set(type, v), 140);
        }
    }

    void Macros(float tall)
    {
        var steps = _b.Type == BindTypes.Macro ? _b.Steps : new List<string>();
        float top = _y;
        if (steps.Count == 0) Write("Noch keine Schritte – aufnehmen oder unten anklicken.", _font, MainForm.Dim, 16, top + 6, _w - 32);
        for (int i = 0; i < steps.Count; i++)
        {
            int n = i;
            var s = steps[i];
            var text = s.StartsWith('+') ? "▼ " + s[1..] : s.StartsWith('-') ? "▲ " + s[1..] : "⏱ " + s;
            // höchstens zwei Zeilen zeigen
            if (_y > top + 30 && _x > _w - 220) { Write($"… und {steps.Count - i} weitere", _font, MainForm.Dim, _x + 4, _y + 6, 200); break; }
            Tile(text + "  ✕", false, () => Macro(l => l.RemoveAt(n)), 50, 28);
        }
        _x = 16; _y = top + 66;
        Tile("● Aufnehmen …", false, () => { var r = Record(false); if (r.Length > 0) Macro(l => { l.Clear(); l.AddRange(r.Split(' ')); }); });
        Tile("+ Taste …", false, () => { var r = Record(true); if (r.Length > 0) Macro(l => Tap(l, r.Split('+'))); });
        Tile("+ Linksklick", false, () => Macro(l => Tap(l, "Maus1")));
        Tile("+ Rechtsklick", false, () => Macro(l => Tap(l, "Maus2")));
        Tile("+ Mittelklick", false, () => Macro(l => Tap(l, "Maus3")));
        Tile("+ Pause 50 ms", false, () => Macro(l => l.Add("50ms")));
        Tile("Leeren", false, () => Macro(l => l.Clear()));
        _x = 16; _y += 38;
        foreach (var mode in BindTypes.Modes)
        {
            var m = mode;
            Tile(m, _b.Type == BindTypes.Macro && _b.Mode == m, () => Macro(_ => _b.Mode = m));
        }
        _x += 16;
        int step = _b.Gap >= 200 ? 50 : _b.Gap >= 50 ? 10 : 5;
        Tile("−", false, () => { _b.Gap = Math.Max(5, _b.Gap - step); Done(); }, 34);
        var gap = $"Wiederholpause {_b.Gap} ms";
        Write(gap, _font, MainForm.Fg, _x, _y + 8, 180);
        _x += _g.MeasureString(gap, _font).Width + 10;
        Tile("+", false, () => { _b.Gap = Math.Min(1000, _b.Gap + step); Done(); }, 34);
    }

    void Break(float down) { _x = 16; _y += down; }

    void Tile(string text, bool on, Action click, float min = 0, float high = 32)
    {
        float wide = Math.Max(min, _g.MeasureString(text, _font).Width + 18);
        if (_x + wide > _w - 16 && _x > 16) { _x = 16; _y += high + 6; }
        var r = new RectangleF(_x, _y, wide, high);
        bool hover = _hits.Count == _hover;
        var accent = MainForm.Accent;
        using (var path = Matrix.Round(r, 9))
        {
            using var fill = new SolidBrush(on ? Color.FromArgb(235, accent) : Color.FromArgb(hover ? 72 : 26, accent));
            using var edge = new Pen(on || hover ? accent : Color.FromArgb(110, MainForm.Line));
            _g.FillPath(fill, path); _g.DrawPath(edge, path);
        }
        using var ink = new SolidBrush(on && accent.GetBrightness() > .3f ? Color.FromArgb(6, 10, 12) : MainForm.Fg);
        using var center = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        _g.DrawString(text, on ? _bold : _font, ink, r, center);
        _hits.Add((r, click));
        _x += wide + 6;
    }

    void Write(string text, Font font, Color color, float x, float y, float wide, float high = 22)
    {
        using var ink = new SolidBrush(color);
        using var format = new StringFormat(high <= 22 ? StringFormatFlags.NoWrap : 0) { Trimming = StringTrimming.EllipsisCharacter };
        _g.DrawString(text, font, ink, new RectangleF(x, y, wide, high), format);
    }
}

/// <summary>Kleines dunkles Eingabefenster für eine Zeile Text.</summary>
sealed class Prompt : DarkForm
{
    readonly Field _field;

    Prompt(string title, string start)
    {
        Text = title;
        ClientSize = new Size(460, 156);
        _field = new Field { Bounds = new Rectangle(16, 56, 428, 30), BackColor = Color.FromArgb(10, 13, 17), ForeColor = MainForm.Fg, Text = start };
        var ok = new NeonButton { Text = "Übernehmen", Primary = true, Bounds = new Rectangle(16, 104, 208, 36), BackColor = MainForm.Card, ForeColor = MainForm.Fg };
        var cancel = new NeonButton { Text = "Abbrechen", Bounds = new Rectangle(236, 104, 208, 36), BackColor = MainForm.Card, ForeColor = MainForm.Fg };
        ok.Click += (_, _) => DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        AcceptButton = ok; CancelButton = cancel;
        Controls.AddRange(new Control[] { _field, ok, cancel });
    }

    public static string Ask(IWin32Window owner, string title, string start)
    {
        using var d = new Prompt(title, start);
        return d.ShowDialog(owner) == DialogResult.OK ? d._field.Text : null;
    }
}
