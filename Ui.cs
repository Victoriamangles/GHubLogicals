using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

#pragma warning disable WFO1000 // keine Designer-Serialisierung nötig
namespace GHubLogicals;

/// <summary>Sehr dunkler Matrix-Regen; alle Bedienelemente zeichnen ihren Ausschnitt davon als Hintergrund.</summary>
static class Matrix
{
    const string Glyphs = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ0123456789<>=+*";
    static readonly Random Rnd = new();
    static Bitmap _frame, _glow, _out;
    static float[] _y, _v;
    static int _cell;
    static float _scale, _time;
    static Font _font;

    public static void Init(Size size, float scale, bool rain = true)
    {
        _frame?.Dispose(); _glow?.Dispose(); _out?.Dispose();
        _cell = (int)(14 * scale);
        _scale = scale;
        _font = new Font("MS Gothic", _cell * 0.8f, GraphicsUnit.Pixel);
        _frame = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(_frame)) g.Clear(Color.FromArgb(6, 7, 9));
        int n = size.Width / _cell + 1;
        _y = new float[n]; _v = new float[n];
        for (int i = 0; i < n; i++) { _y[i] = Rnd.Next(-40, size.Height / _cell); _v[i] = 0.35f + (float)Rnd.NextDouble() * 0.65f; }
        _glow = Glow(size);
        _out = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        if (Backdrop.Design != "matrix") { _time = 40; Scene(); }
        else if (rain) for (int i = 0; i < 90; i++) Step();
        Compose();
    }

    /// <summary>Weiches Licht in der Akzentfarbe, das über dem Regen liegt.</summary>
    static Bitmap Glow(Size size)
    {
        var bmp = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        void Spot(float x, float y, float rx, float ry, int alpha)
        {
            using var path = new GraphicsPath();
            path.AddEllipse(x - rx, y - ry, 2 * rx, 2 * ry);
            using var br = new PathGradientBrush(path) { CenterColor = Color.FromArgb(alpha, MainForm.Accent), SurroundColors = new[] { Color.FromArgb(0, MainForm.Accent) } };
            g.FillPath(br, path);
        }
        Spot(size.Width * .5f, 0, size.Width * .75f, size.Height * .55f, 58);
        Spot(size.Width, size.Height, size.Width * .55f, size.Height * .6f, 40);
        Spot(0, size.Height * .8f, size.Width * .35f, size.Height * .5f, 22);
        return bmp;
    }

    static void Compose()
    {
        using var g = Graphics.FromImage(_out);
        g.DrawImageUnscaled(_frame, 0, 0);
        if (Backdrop.Design == "matrix") g.DrawImageUnscaled(_glow, 0, 0);
    }

    static void Scene()
    {
        using var g = Graphics.FromImage(_frame);
        Backdrop.Draw(g, _frame.Size, _scale, _time);
    }

    public static void Step()
    {
        if (Backdrop.Design != "matrix") { _time += .08f; Scene(); if (_out != null) Compose(); return; }
        using var g = Graphics.FromImage(_frame);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var fade = new SolidBrush(Color.FromArgb(26, 6, 7, 9))) g.FillRectangle(fade, 0, 0, _frame.Width, _frame.Height);
        using var head = new SolidBrush(Color.FromArgb(MainForm.Accent.R * 2 / 5, MainForm.Accent.G * 2 / 5, MainForm.Accent.B * 2 / 5));
        using var black = new SolidBrush(Color.FromArgb(6, 7, 9));
        for (int i = 0; i < _y.Length; i++)
        {
            int before = (int)Math.Floor(_y[i]);
            _y[i] += _v[i];
            int row = (int)Math.Floor(_y[i]);
            if (row == before || row < 0) continue;
            g.FillRectangle(black, i * _cell, row * _cell, _cell, _cell);
            g.DrawString(Glyphs[Rnd.Next(Glyphs.Length)].ToString(), _font, head, i * _cell - 1, row * _cell);
            if (row * _cell > _frame.Height && Rnd.Next(12) == 0) _y[i] = Rnd.Next(-30, 0);
        }
        if (_out != null) Compose();
    }

    public static void Paint(Control c, Graphics g)
    {
        int x = 0, y = 0;
        List<(Surface Page, int X, int Y)> pages = null;
        var p = c;
        for (; p != null && p is not Form; p = p.Parent)
        {
            if (p is Surface s && (s.Cards.Count > 0 || s.Shade.A > 0)) (pages ??= new()).Add((s, x, y));
            x += p.Left; y += p.Top;
        }
        if (p is DarkForm || c is DarkForm) { g.Clear(MainForm.Card); return; }
        if (_out == null) g.Clear(Color.Black);
        else g.DrawImage(_out, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(x, y, c.Width, c.Height), GraphicsUnit.Pixel);
        if (pages == null) return;
        // Karten der Seite hinter allen Bedienelementen, damit jedes denselben Ausschnitt zeigt
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = c.DeviceDpi / 96f;
        foreach (var (page, px, py) in pages)
        {
            // Abdunklung von Seiten- und Titelleiste liegt auch hinter deren Bedienelementen
            if (page.Shade.A > 0) { using var shade = new SolidBrush(page.Shade); g.FillRectangle(shade, -px, -py, page.Width, page.Height); }
            foreach (var card in page.Cards)
                Card(g, new RectangleF(card.X * k - px, card.Y * k - py, card.Width * k, card.Height * k), k);
        }
        g.SmoothingMode = mode;
    }

    /// <summary>Schwebende Glaskarte: Schatten, Verlauf, Lichtkante.</summary>
    static void Card(Graphics g, RectangleF r, float k)
    {
        for (int i = 3; i >= 1; i--)
        {
            using var shade = new SolidBrush(Color.FromArgb(26, 0, 0, 0));
            using var around = Round(new RectangleF(r.X - i * k, r.Y - i * k + 4 * k, r.Width + 2 * i * k, r.Height + 2 * i * k), (16 * Backdrop.Corner + i) * k);
            g.FillPath(shade, around);
        }
        using var path = Round(r, 16 * k * Backdrop.Corner);
        var area = new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2);
        using (var fill = new LinearGradientBrush(area, Color.FromArgb(226, Mix(MainForm.Card, MainForm.Accent, .07f)), Color.FromArgb(238, 7, 9, 12), 90f))
            g.FillPath(fill, path);
        using var rim = new LinearGradientBrush(area, Color.FromArgb(120, MainForm.Accent), Color.FromArgb(70, MainForm.Line), 60f);
        using var edge = new Pen(rim, Math.Max(1, k));
        g.DrawPath(edge, path);
    }

    public static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    public const string Icons = "Segoe MDL2 Assets";

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    public static void DarkTitle(IntPtr h) { int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); }
}

sealed class Surface : Panel
{
    public Color Shade { get; set; }
    public readonly List<Rectangle> Cards = new(); // in Entwurfspunkten (96 dpi)
    public Surface() => DoubleBuffered = true;
    protected override void OnPaintBackground(PaintEventArgs e) => Matrix.Paint(this, e.Graphics);
}

sealed class Txt : Label
{
    public Txt() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    protected override void OnPaintBackground(PaintEventArgs e) => Matrix.Paint(this, e.Graphics);
}

/// <summary>Abgerundeter Knopf mit Verlauf, Leuchtrand und optionalem Symbol.</summary>
sealed class NeonButton : Button
{
    bool _hover, _down;
    public bool Nav, Solid, Primary, Ghost, Danger;
    public string Glyph;
    public NeonButton() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Matrix.Paint(this, g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = DeviceDpi / 96f;
        var accent = MainForm.Accent;
        bool active = Nav && ForeColor == accent;
        var r = Nav ? new RectangleF(10 * k, 2 * k, Width - 20 * k, Height - 4 * k) : new RectangleF(1, 1, Width - 3, Height - 3);
        var area = new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
        var text = ForeColor;
        using (var path = Matrix.Round(r, (Ghost ? 8 : 11) * k * Backdrop.Corner))
        {
            if (Solid)
            {
                using var fill = new SolidBrush(_hover ? ControlPaint.Light(BackColor, .25f) : BackColor);
                g.FillPath(fill, path);
            }
            else if (Primary && Enabled)
            {
                using var fill = new LinearGradientBrush(area, Matrix.Mix(accent, Color.White, _hover ? .35f : .12f), Matrix.Mix(accent, Color.Black, _down ? .55f : .32f), 90f);
                g.FillPath(fill, path);
                text = accent.GetBrightness() > .3f ? Color.FromArgb(6, 10, 12) : Color.White;
            }
            else if (active || Nav && _hover)
            {
                using var fill = new LinearGradientBrush(area, Color.FromArgb(active ? 92 : 40, accent), Color.FromArgb(active ? 14 : 8, accent), 0f);
                g.FillPath(fill, path);
            }
            else if (Ghost)
            {
                if (_hover) { using var fill = new SolidBrush(Danger ? Color.FromArgb(220, 48, 60) : Color.FromArgb(48, accent)); g.FillPath(fill, path); text = Color.White; }
            }
            else if (!Nav)
            {
                using var fill = new LinearGradientBrush(area, Color.FromArgb(235, Matrix.Mix(BackColor, accent, _hover ? .26f : .12f)), Color.FromArgb(240, Matrix.Mix(BackColor, accent, _down ? .2f : .02f)), 90f);
                g.FillPath(fill, path);
            }
            if (!Nav && !Ghost && !Primary)
            {
                using var pen = new Pen(_hover || Focused && ShowFocusCues ? accent : Color.FromArgb(Enabled ? 190 : 80, MainForm.Line), _hover ? 1.6f * k : k);
                g.DrawPath(pen, path);
            }
        }
        if (active)
        {
            using var bar = new SolidBrush(accent);
            using var mark = Matrix.Round(new RectangleF(10 * k, Height * .26f, 3.5f * k, Height * .48f), 2 * k);
            g.FillPath(bar, mark);
        }
        if (!Enabled) text = Color.FromArgb(96, 102, 108);
        var one = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        if (Glyph != null && (Ghost || Nav))
        {
            using var icons = new Font(Matrix.Icons, Ghost ? 9f : 12f);
            var at = Ghost ? ClientRectangle : new Rectangle((int)(22 * k), 0, (int)(28 * k), Height);
            TextRenderer.DrawText(g, Glyph, icons, at, active ? accent : text, one | TextFormatFlags.HorizontalCenter);
            if (Ghost) return;
        }
        var box = Nav ? new Rectangle((int)((Glyph != null ? 56 : 24) * k), 0, Width - (int)((Glyph != null ? 62 : 30) * k), Height) : ClientRectangle;
        TextRenderer.DrawText(g, Text, Font, box, active ? MainForm.Fg : text, one | (Nav ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
    }
}

/// <summary>Schieberegler (waagrecht oder senkrecht) im Neon-Stil.</summary>
sealed class Slide : Control
{
    int _min, _max = 100, _value;
    bool _drag;
    public Orientation Orientation = Orientation.Horizontal;
    public event EventHandler ValueChanged;
    public int Minimum { get => _min; set { _min = value; Invalidate(); } }
    public int Maximum { get => _max; set { _max = value; Invalidate(); } }
    public int Value
    {
        get => _value;
        set { value = Math.Clamp(value, _min, _max); if (value == _value) return; _value = value; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty); }
    }

    public Slide()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
    }

    float S => DeviceDpi / 96f;
    bool Vert => Orientation == Orientation.Vertical;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Matrix.Paint(this, g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = 8 * S, len = (Vert ? Height : Width) - 2 * k, f = (_value - _min) / (float)Math.Max(1, _max - _min);
        using var back = new Pen(Color.FromArgb(120, MainForm.Line), 7 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var fore = new Pen(MainForm.Accent, 7 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var knob = new SolidBrush(Color.White);
        using var ring = new Pen(MainForm.Accent, 2 * S);
        using var glow = new SolidBrush(Color.FromArgb(60, MainForm.Accent));
        PointF a = Vert ? new(Width / 2f, Height - k) : new(k, Height / 2f);
        PointF b = Vert ? new(Width / 2f, k) : new(Width - k, Height / 2f);
        PointF p = Vert ? new(a.X, a.Y - len * f) : new(a.X + len * f, a.Y);
        g.DrawLine(back, a, b);
        // beim Equalizer geht der Balken von der Mitte (0 dB) aus
        PointF zero = _min < 0 && Vert ? new(a.X, a.Y - len * -_min / (_max - _min)) : a;
        g.DrawLine(fore, zero, p);
        g.FillEllipse(glow, p.X - k, p.Y - k, 2 * k, 2 * k);
        g.FillEllipse(knob, p.X - k * 0.7f, p.Y - k * 0.7f, k * 1.4f, k * 1.4f);
        g.DrawEllipse(ring, p.X - k * 0.7f, p.Y - k * 0.7f, k * 1.4f, k * 1.4f);
    }

    void FromMouse(Point m)
    {
        float k = 8 * S, len = (Vert ? Height : Width) - 2 * k;
        float f = Vert ? (Height - k - m.Y) / len : (m.X - k) / len;
        Value = (int)Math.Round(_min + Math.Clamp(f, 0, 1) * (_max - _min));
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) { _drag = true; FromMouse(e.Location); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (_drag) FromMouse(e.Location); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { Value += Math.Sign(e.Delta); base.OnMouseWheel(e); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Right or Keys.Up) Value++;
        else if (e.KeyCode is Keys.Left or Keys.Down) Value--;
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

sealed class Toggle : Control
{
    bool _checked;
    public event EventHandler CheckedChanged;
    public bool Checked
    {
        get => _checked;
        set { if (value == _checked) return; _checked = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); }
    }

    public Toggle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = !Checked; base.OnKeyDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Matrix.Paint(this, g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = DeviceDpi / 96f, w = 36 * k, h = 20 * k, y = (Height - h) / 2;
        using (var path = Matrix.Round(new RectangleF(.5f, y, w, h), h / 2))
        {
            using var back = new SolidBrush(_checked ? MainForm.Accent : Color.FromArgb(28, 32, 36));
            using var pen = new Pen(_checked || Focused && ShowFocusCues ? MainForm.Accent : MainForm.Line);
            g.FillPath(back, path); g.DrawPath(pen, path);
        }
        using (var knob = new SolidBrush(_checked ? Color.Black : MainForm.Dim))
            g.FillEllipse(knob, (_checked ? w - h + 3 * k : 3 * k) + .5f, y + 3 * k, h - 6 * k, h - 6 * k);
        int left = (int)(w + 10 * k);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Width - left, Height), MainForm.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

