using System.Collections.ObjectModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

#pragma warning disable WFO1000 // keine Designer-Serialisierung nötig
namespace GHubLogicals;

/// <summary>Eigene Fensterleiste statt der Windows-Titelzeile.</summary>
sealed partial class MainForm
{
    readonly Surface _body = new();

    void BuildTitleBar()
    {
        var bar = new Surface { Bounds = new Rectangle(0, 0, 1080, 40), Shade = Color.FromArgb(190, 3, 4, 6) };
        bar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            float k = g.DpiX / 96;
            using var line = new LinearGradientBrush(bar.ClientRectangle, Accent, Color.FromArgb(0, Accent), 0f);
            g.FillRectangle(line, 0, bar.Height - Math.Max(1, k), bar.Width * .6f, Math.Max(1, k));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var logo = new RectangleF(14 * k, 11 * k, 18 * k, 18 * k);
            using (var path = Matrix.Round(logo, 6 * k))
            {
                using var fill = new LinearGradientBrush(logo, Matrix.Mix(Accent, Color.White, .3f), Matrix.Mix(Accent, Color.Black, .45f), 60f);
                g.FillPath(fill, path);
            }
            using var font = new Font("Segoe UI Semibold", 10f);
            TextRenderer.DrawText(g, "GHub Logicals", font, new Rectangle((int)(40 * k), 0, (int)(240 * k), bar.Height), Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        };
        bar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) Window.Drag(Handle); };
        NeonButton Button(string glyph, int x, string name)
        {
            var b = new NeonButton { Glyph = glyph, Ghost = true, Bounds = new Rectangle(x, 5, 40, 30), ForeColor = Fg, TabStop = false, AccessibleName = name, Cursor = Cursors.Hand };
            bar.Controls.Add(b);
            return b;
        }
        Button("\uE921", 990, "Minimieren").Click += (_, _) => WindowState = FormWindowState.Minimized;
        var close = Button("\uE8BB", 1034, "Schließen");
        close.Danger = true;
        close.Click += (_, _) => Close();
        Controls.Add(bar);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (WindowState != FormWindowState.Minimized) Window.Round(this);
    }
}

static class Window
{
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    public static void Drag(IntPtr h) { ReleaseCapture(); SendMessage(h, 0xA1, 2, IntPtr.Zero); }

    public static void Round(Control c, float radius = 14)
    {
        using var path = Matrix.Round(new RectangleF(0, 0, c.Width, c.Height), radius * c.DeviceDpi / 96f);
        c.Region = new Region(path);
    }
}

/// <summary>Rahmenloser Dialog im Stil des Programms.</summary>
class DarkForm : Form
{
    protected DarkForm()
    {
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = MainForm.Card; ForeColor = MainForm.Fg; Font = new Font("Segoe UI", 10f);
        DoubleBuffered = true;
    }

    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x00020000; return p; } }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Window.Round(this); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Window.Drag(Handle); base.OnMouseDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Matrix.Round(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 14 * k))
        {
            using var pen = new Pen(Color.FromArgb(200, MainForm.Accent), k);
            g.DrawPath(pen, path);
        }
        using var font = new Font("Segoe UI Semibold", 11.5f);
        TextRenderer.DrawText(g, Text, font, new Rectangle((int)(16 * k), (int)(10 * k), Width - (int)(32 * k), (int)(30 * k)), MainForm.Accent, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        base.OnPaint(e);
    }
}

/// <summary>Meldungen und Rückfragen im eigenen Design.</summary>
sealed class Msg : DarkForm
{
    Msg(string text, string caption, MessageBoxButtons buttons)
    {
        Text = caption;
        using var font = new Font("Segoe UI", 10f);
        // in 96-dpi-Punkten messen, das Skalieren übernimmt das Fenster
        float dpi = DeviceDpi / 96f;
        var need = TextRenderer.MeasureText(text, font, new Size((int)(428 * dpi), 2000), TextFormatFlags.WordBreak);
        int h = Math.Clamp((int)(need.Height / dpi) + 10, 44, 460);
        ClientSize = new Size(460, h + 118);
        Controls.Add(new Label { Text = text, Bounds = new Rectangle(16, 50, 428, h), BackColor = Color.Transparent });
        NeonButton Button(string label, DialogResult result, int x, bool primary)
        {
            var b = new NeonButton { Text = label, Primary = primary, Bounds = new Rectangle(x, h + 66, 140, 36), BackColor = MainForm.Card, ForeColor = MainForm.Fg, Cursor = Cursors.Hand };
            b.Click += (_, _) => DialogResult = result;
            Controls.Add(b);
            return b;
        }
        if (buttons == MessageBoxButtons.YesNo)
        {
            var no = Button("Nein", DialogResult.No, 304, false);
            Button("Ja", DialogResult.Yes, 154, true);
            CancelButton = no; ActiveControl = no;
        }
        else { var ok = Button("OK", DialogResult.OK, 304, true); AcceptButton = CancelButton = ok; }
    }

    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons = MessageBoxButtons.OK)
    {
        using var m = new Msg(text, caption, buttons);
        if (owner is not Form { Visible: true }) { m.StartPosition = FormStartPosition.CenterScreen; m.ShowInTaskbar = true; return m.ShowDialog(); }
        return m.ShowDialog(owner);
    }
}

/// <summary>Farbwahl mit Vorschlägen, Reglern und Hex-Feld.</summary>
sealed class ColorPick : DarkForm
{
    Color _color;
    bool _sync;

    ColorPick(Color start)
    {
        Text = "Farbe wählen";
        ClientSize = new Size(420, 340);
        var preview = new NeonButton { Solid = true, Bounds = new Rectangle(16, 100, 110, 34), TabStop = false };
        var hex = new Field { Bounds = new Rectangle(140, 102, 130, 30), BackColor = Color.FromArgb(10, 13, 17), ForeColor = MainForm.Fg, MaxLength = 7 };
        var hue = new Slide { Maximum = 359, Bounds = new Rectangle(110, 150, 296, 32) };
        var sat = new Slide { Maximum = 100, Bounds = new Rectangle(110, 190, 296, 32) };
        var val = new Slide { Maximum = 100, Bounds = new Rectangle(110, 230, 296, 32) };
        void Show(Color c, object source)
        {
            _color = c; _sync = true;
            preview.BackColor = c; preview.Invalidate();
            if (source != hex) hex.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            if (source != hue)
            {
                int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
                hue.Value = (int)c.GetHue();
                sat.Value = max == 0 ? 0 : (int)Math.Round((max - min) * 100.0 / max);
                val.Value = (int)Math.Round(max * 100 / 255.0);
            }
            _sync = false;
        }
        string[] swatches = { "#FF0000", "#FF6A00", "#FFD500", "#00E664", "#00C8FF", "#2455FF", "#8A2BFF", "#FF2D92", "#FFFFFF" };
        for (int i = 0; i < swatches.Length; i++)
        {
            var c = ColorTranslator.FromHtml(swatches[i]);
            var dot = new NeonButton { Solid = true, BackColor = c, Bounds = new Rectangle(16 + i * 44, 50, 36, 34), Cursor = Cursors.Hand, AccessibleName = swatches[i] };
            dot.Click += (_, _) => Show(c, dot);
            Controls.Add(dot);
        }
        foreach (var (label, slide) in new[] { ("Farbton", hue), ("Sättigung", sat), ("Helligkeit", val) })
        {
            Controls.Add(new Label { Text = label, ForeColor = MainForm.Dim, BackColor = Color.Transparent, Bounds = new Rectangle(16, slide.Top + 6, 90, 22) });
            slide.ValueChanged += (_, _) => { if (!_sync) Show(Hsv(hue.Value, sat.Value / 100.0, val.Value / 100.0), hue); };
            Controls.Add(slide);
        }
        hex.TextChanged += (_, _) =>
        {
            var t = hex.Text.Trim().TrimStart('#');
            if (!_sync && t.Length == 6 && int.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out int rgb)) Show(Color.FromArgb(255, Color.FromArgb(rgb)), hex);
        };
        var ok = new NeonButton { Text = "Übernehmen", Primary = true, Bounds = new Rectangle(16, 286, 188, 36), BackColor = MainForm.Card, ForeColor = MainForm.Fg };
        var cancel = new NeonButton { Text = "Abbrechen", Bounds = new Rectangle(216, 286, 188, 36), BackColor = MainForm.Card, ForeColor = MainForm.Fg };
        ok.Click += (_, _) => DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        AcceptButton = ok; CancelButton = cancel;
        Controls.AddRange(new Control[] { preview, hex, ok, cancel });
        Show(start, null);
    }

    static Color Hsv(double h, double s, double v)
    {
        double F(int n) { double k = (n + h / 60) % 6; return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return Color.FromArgb((int)Math.Round(F(5) * 255), (int)Math.Round(F(3) * 255), (int)Math.Round(F(1) * 255));
    }

    public static Color? Ask(IWin32Window owner, Color start)
    {
        using var d = new ColorPick(start);
        return d.ShowDialog(owner) == DialogResult.OK ? d._color : null;
    }
}

/// <summary>Textfeld mit abgerundetem Rahmen.</summary>
sealed class Field : Control
{
    readonly TextBox _box = new() { BorderStyle = BorderStyle.None };
    public new event KeyEventHandler KeyDown;

    public Field()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _box.KeyDown += (_, e) => KeyDown?.Invoke(this, e);
        _box.TextChanged += (_, _) => OnTextChanged(EventArgs.Empty);
        _box.GotFocus += (_, _) => Invalidate();
        _box.LostFocus += (_, _) => Invalidate();
        Controls.Add(_box);
        Cursor = Cursors.IBeam;
    }

    public override string Text { get => _box?.Text ?? ""; set { if (_box != null) _box.Text = value; } }
    public int MaxLength { set => _box.MaxLength = value; }
    Color Inside => Matrix.Mix(BackColor, Color.Black, .25f);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = (int)(10 * DeviceDpi / 96f);
        _box.Font = Font;
        _box.BackColor = Inside; _box.ForeColor = ForeColor;
        _box.SetBounds(pad, (Height - _box.PreferredHeight) / 2, Width - 2 * pad, _box.PreferredHeight);
    }

    protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); _box.BackColor = Inside; Invalidate(); }
    protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); _box.ForeColor = ForeColor; }
    protected override void OnClick(EventArgs e) { _box.Focus(); base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Matrix.Paint(this, g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Matrix.Round(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 9 * DeviceDpi / 96f);
        using var back = new SolidBrush(Inside);
        using var edge = new Pen(_box.Focused ? MainForm.Accent : MainForm.Line);
        g.FillPath(back, path); g.DrawPath(edge, path);
    }
}

sealed class DropItems : Collection<object>
{
    public Action Cleared;
    public void AddRange(IEnumerable<object> items) { foreach (var i in items) Add(i); }
    protected override void ClearItems() { base.ClearItems(); Cleared?.Invoke(); }
}

/// <summary>Eigene Auswahlliste statt des Windows-Kombinationsfelds.</summary>
sealed class Drop : Control
{
    int _index = -1;
    bool _hover;
    ContextMenuStrip _menu;
    public readonly DropItems Items = new();
    public event EventHandler SelectedIndexChanged, DropDown, SelectionChangeCommitted;

    public Drop()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Items.Cleared = () => { _index = -1; Invalidate(); };
        Cursor = Cursors.Hand;
    }

    public int SelectedIndex
    {
        get => _index;
        set
        {
            if (value < -1 || value >= Items.Count || value == _index) return;
            _index = value; Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object SelectedItem
    {
        get => _index >= 0 && _index < Items.Count ? Items[_index] : null;
        set { int i = Items.IndexOf(value); if (i >= 0) SelectedIndex = i; }
    }

    public override string Text { get => SelectedItem?.ToString() ?? ""; set { } }

    void Choose(int i)
    {
        if (i < 0 || i >= Items.Count || i == _index) return;
        SelectedIndex = i;
        SelectionChangeCommitted?.Invoke(this, EventArgs.Empty);
    }

    void Open()
    {
        DropDown?.Invoke(this, EventArgs.Empty);
        _menu?.Dispose();
        _menu = new ContextMenuStrip { Renderer = new DarkRenderer(), ShowImageMargin = false, Font = Font };
        for (int i = 0; i < Items.Count; i++)
        {
            int n = i;
            var item = new ToolStripMenuItem(Items[i].ToString()) { Checked = i == _index, AutoSize = false, Size = new Size(Width - 2, Height), ForeColor = MainForm.Fg };
            item.Click += (_, _) => Choose(n);
            _menu.Items.Add(item);
        }
        _menu.MaximumSize = new Size(0, (int)(320 * DeviceDpi / 96f));
        _menu.Show(this, new Point(0, Height + 2));
    }

    protected override void OnClick(EventArgs e) { Focus(); Open(); base.OnClick(e); }
    protected override bool IsInputKey(Keys k) => k is Keys.Up or Keys.Down || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down) Choose(_index + 1);
        else if (e.KeyCode == Keys.Up) Choose(_index - 1);
        else if (e.KeyCode is Keys.Space or Keys.Return) Open();
        base.OnKeyDown(e);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void Dispose(bool disposing) { if (disposing) _menu?.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Matrix.Paint(this, g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = DeviceDpi / 96f;
        bool lit = Enabled && (_hover || Focused && ShowFocusCues);
        using (var path = Matrix.Round(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 9 * k))
        {
            using var back = new LinearGradientBrush(ClientRectangle, Matrix.Mix(MainForm.Card, MainForm.Accent, lit ? .2f : .1f), MainForm.Card, 90f);
            using var edge = new Pen(lit ? MainForm.Accent : MainForm.Line);
            g.FillPath(back, path); g.DrawPath(edge, path);
        }
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        var color = Enabled ? MainForm.Fg : Color.FromArgb(96, 102, 108);
        TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(8 * k), 0, Width - (int)(34 * k), Height), color, flags | TextFormatFlags.Left);
        using var icons = new Font(Matrix.Icons, 8f);
        TextRenderer.DrawText(g, "\uE70D", icons, new Rectangle(Width - (int)(28 * k), 0, (int)(24 * k), Height), MainForm.Accent, flags | TextFormatFlags.HorizontalCenter);
    }
}

/// <summary>Dunkle Menüs (Auswahllisten und Infobereich).</summary>
sealed class DarkRenderer : ToolStripProfessionalRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(MainForm.Card);
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(MainForm.Line);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        bool chosen = e.Item is ToolStripMenuItem { Checked: true };
        if (!e.Item.Selected && !chosen) return;
        using var br = new SolidBrush(Color.FromArgb(e.Item.Selected ? 72 : 34, MainForm.Accent));
        e.Graphics.FillRectangle(br, 2, 0, e.Item.Width - 4, e.Item.Height);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = MainForm.Fg; base.OnRenderItemText(e); }
}
