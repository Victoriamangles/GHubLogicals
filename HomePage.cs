using System.Drawing.Drawing2D;

namespace GHubLogicals;

/// <summary>Startseite: ein Banner je Gerät, von dort geht es in dessen Einstellungen.</summary>
sealed partial class MainForm
{
    static readonly (string Name, int[] Pages)[] Devices = { ("G29", new[] { 7 }), ("G935", new[] { 0, 1, 2, 3, 4, 8 }), ("Maus", new[] { 5, 6 }), ("App", new[] { 9, 10 }) };
    readonly Surface _home = new();
    readonly DeviceCard[] _cards = new DeviceCard[3];
    Surface _nbar;
    NeonButton _back;

    void BuildHome()
    {
        _home.Bounds = new Rectangle(0, 0, 1080, 720);
        _home.Controls.Add(new Txt { Text = "Deine Geräte", Font = new Font("Segoe UI Semibold", 24f), ForeColor = Fg, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, 28, 1080, 50) });
        _home.Controls.Add(new Txt { Text = "Gerät auswählen und einstellen – alles an einem Ort", ForeColor = Dim, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, 82, 1080, 24) });
        for (int i = 0; i < _cards.Length; i++)
        {
            int n = i;
            _cards[i] = new DeviceCard(i) { Title = Devices[i].Name, Kind = new[] { "Lenkrad", "Headset", "Maus" }[i], Bounds = new Rectangle(34 + i * 342, 122, 328, 534) };
            _cards[i].Click += (_, _) => SelectPage(Devices[n].Pages[0]);
            _home.Controls.Add(_cards[i]);
        }
        var profiles = Flat("Profile", new Rectangle(34, 668, 328, 36));
        profiles.Click += (_, _) => SelectPage(9);
        var settings = Flat("Einstellungen", new Rectangle(376, 668, 328, 36));
        settings.Click += (_, _) => SelectPage(10);
        _home.Controls.Add(profiles); _home.Controls.Add(settings);
        _home.Controls.Add(new Txt { Text = "Version " + Updater.Current, ForeColor = Dim, TextAlign = ContentAlignment.MiddleRight, Bounds = new Rectangle(778, 674, 268, 24) });
        _body.Controls.Add(_home);

        _back = Flat("Alle Geräte", new Rectangle(0, 20, 190, 44));
        _back.Glyph = "\uE72B";
        _back.Nav = true; _back.BackColor = Card; _back.ForeColor = Dim;
        _back.Click += (_, _) => SelectHome();
        _nbar.Controls.Add(_back);
    }

    public void SelectHome()
    {
        _nbar.Visible = _content.Visible = false;
        _home.Visible = true;
        ShowCards();
    }

    /// <summary>Seitenleiste nur mit den Seiten des gewählten Geräts.</summary>
    void ShowDevice(int page)
    {
        var d = Devices.First(x => x.Pages.Contains(page));
        for (int i = 0; i < _nav.Count; i++)
        {
            int at = Array.IndexOf(d.Pages, i);
            bool mine = at >= 0;
            _nav[i].Visible = mine;
            if (mine) _nav[i].Top = (int)((86 + at * 48) * DeviceDpi / 96f);
        }
        _status.Visible = d.Name == "G935";
        _mouseStatus.Visible = d.Name == "Maus";
        _home.Visible = false;
        _nbar.Visible = _content.Visible = true;
    }

    void ShowCards()
    {
        if (_cards[0] == null) return;
        _cards[0].Show(_wheelMode switch { G29.Mode.Native => "Verbunden", G29.Mode.Compat => "Kompatibilitätsmodus", G29.Mode.Ps4 => "Auf PS4 gestellt", _ => "Nicht angeschlossen" }, _wheelMode != G29.Mode.Missing);
        _cards[1].Show(_online ? $"Verbunden · Akku {_batteryPct} %" : _h.IsOpen ? "Ausgeschaltet" : "Nicht gefunden", _online);
        _cards[2].Title = _s.MouseControl && _m.IsOpen ? _m.Name : "Maus";
        _cards[2].Show(!_s.MouseControl ? (_s.UniversalMouse ? "Zusatztasten aktiv" : "Nicht übernommen") : !_m.IsOpen ? "Nicht erreichbar" : _mousePct >= 0 ? $"Verbunden · Akku {_mousePct} %" : "Verbunden",
            _s.MouseControl ? _m.IsOpen : _s.UniversalMouse);
    }
}

sealed class DeviceCard : Control
{
    readonly Image _photo;
    readonly Model3D _model;
    Image _shot;
    int _shotKey;
    string _state = "–";
    bool _on, _hover;
    public string Title, Kind;
    string _shown;

    public DeviceCard(int art)
    {
        var name = art == 0 ? "g29" : art == 1 ? "headset" : "mouse_top";
        // ohne eigenes Foto (öffentliche Fassung) zeigt die Karte ersatzweise das Modell
        if (Pictures.Has(name)) _photo = Pictures.Load(name);
        else _model = art == 0 ? Model3D.Wheel() : art == 1 ? Model3D.Headset() : Model3D.Mouse();
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
    }

    public void Show(string state, bool on)
    {
        if (state == _state && on == _on && Title == _shown) return;
        _state = state; _on = on; _shown = Title; Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Return or Keys.Space) OnClick(EventArgs.Empty); base.OnKeyDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Matrix.Paint(this, g);
        bool lit = _hover || Focused && ShowFocusCues;
        float k = Width / 268f, s = DeviceDpi / 96f;
        var accent = MainForm.Accent;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        // beim Überfahren hebt sich die Karte an
        var r = new RectangleF(6 * s, (lit ? 2 : 8) * s, Width - 12 * s, Height - 12 * s);
        var area = new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
        for (int i = 5; i >= 1; i--)
        {
            using var halo = new SolidBrush(lit ? Color.FromArgb(13, accent) : Color.FromArgb(18, 0, 0, 0));
            using var around = Matrix.Round(new RectangleF(r.X - i * s, r.Y - i * s + (lit ? 0 : 3 * s), r.Width + 2 * i * s, r.Height + 2 * i * s), (20 * Backdrop.Corner + i) * s);
            g.FillPath(halo, around);
        }
        using var shape = Matrix.Round(r, 20 * s * Backdrop.Corner);
        using (var fill = new LinearGradientBrush(area, Color.FromArgb(236, Matrix.Mix(MainForm.Card, accent, lit ? .2f : .1f)), Color.FromArgb(244, 5, 6, 9), 90f))
            g.FillPath(fill, shape);
        using (var disc = new GraphicsPath())
        {
            disc.AddEllipse(14 * k, 40 * k, 240 * k, 230 * k);
            using var light = new PathGradientBrush(disc) { CenterColor = Color.FromArgb(lit ? 105 : 62, accent), SurroundColors = new[] { Color.FromArgb(0, accent) } };
            g.FillPath(light, disc);
        }
        var photo = _photo;
        if (photo == null)
        {
            int key = HashCode.Combine(accent.ToArgb(), Width);
            if (_shot == null || _shotKey != key) { _shot?.Dispose(); _shot = Renderer.Snapshot(_model, (int)(250 * k), (int)(235 * k), accent); _shotKey = key; }
            photo = _shot;
        }
        float fit = Math.Min(228 * k / photo.Width, 225 * k / photo.Height) * (lit ? 1.05f : 1f);
        if (_photo == null) fit = lit ? 1.05f : 1f;
        g.DrawImage(photo, (Width - photo.Width * fit) / 2, 155 * k - photo.Height * fit / 2 - (lit ? 6 * s : 0), photo.Width * fit, photo.Height * fit);

        using (var rim = new LinearGradientBrush(area, Color.FromArgb(lit ? 255 : 150, accent), Color.FromArgb(lit ? 150 : 70, MainForm.Line), 75f))
        using (var border = new Pen(rim, (lit ? 2 : 1) * s)) g.DrawPath(border, shape);

        Rectangle Row(int y, int h) => new((int)(12 * k), (int)(y * k), Width - (int)(24 * k), (int)(h * k));
        using var big = new Font("Segoe UI Semibold", Title.Length > 18 ? 12f : 20f);
        using var small = new Font("Segoe UI", 9.5f);
        using var caps = new Font("Segoe UI Semibold", 8.5f);
        TextRenderer.DrawText(g, string.Join("\u2009", Kind.ToUpperInvariant().ToCharArray()), caps, Row(282, 20), accent, TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, Title, big, Row(304, 44), MainForm.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);

        // Statusschild
        var wide = TextRenderer.MeasureText(g, _state, small).Width + 30 * s;
        var pill = new RectangleF((Width - wide) / 2, 354 * k, wide, 26 * s);
        using (var path = Matrix.Round(pill, 13 * s))
        {
            using var back = new SolidBrush(Color.FromArgb(_on ? 46 : 70, _on ? accent : MainForm.Line));
            g.FillPath(back, path);
        }
        using (var dot = new SolidBrush(_on ? accent : MainForm.Dim)) g.FillEllipse(dot, pill.X + 10 * s, pill.Y + 9.5f * s, 7 * s, 7 * s);
        TextRenderer.DrawText(g, _state, small, new Rectangle((int)(pill.X + 20 * s), (int)pill.Y, (int)(pill.Width - 22 * s), (int)pill.Height), _on ? MainForm.Fg : MainForm.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);

        var go = new RectangleF(r.X + 20 * s, 392 * k, r.Width - 40 * s, 32 * k);
        using (var path = Matrix.Round(go, 11 * s * Backdrop.Corner))
        {
            using var fill = new LinearGradientBrush(new RectangleF(go.X, go.Y - 1, go.Width, go.Height + 2),
                lit ? Matrix.Mix(accent, Color.White, .18f) : Color.FromArgb(34, accent), lit ? Matrix.Mix(accent, Color.Black, .3f) : Color.FromArgb(14, accent), 90f);
            g.FillPath(fill, path);
            using var edge = new Pen(Color.FromArgb(lit ? 255 : 110, accent), s); g.DrawPath(edge, path);
        }
        TextRenderer.DrawText(g, "Einstellungen  ›", small, Rectangle.Round(go), lit && accent.GetBrightness() > .3f ? Color.FromArgb(6, 10, 12) : MainForm.Fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
