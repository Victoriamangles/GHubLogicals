using System.Drawing.Drawing2D;

#pragma warning disable WFO1000
namespace GHubLogicals;

/// <summary>Anklickbare Stelle am Gerät.</summary>
sealed class Spot
{
    public string Key, Text = "";
    public bool Selected, Lit, Left;
    public int Row;        // fester Platz des Fähnchens
    public PointF OnPhoto; // Lage im Originalbild, 0 bis 1
    public PointF At;
    public RectangleF Label;
}

/// <summary>Originalbild des Geräts mit anklickbaren Punkten und festen Fähnchen links und rechts.</summary>
sealed class DeviceView : Control
{
    const int LabelWidth = 142;
    Image _photo;
    Bitmap _cache;
    public readonly List<Spot> Spots = new();
    public event Action<int> SpotClicked;

    public void SetPhoto(Image photo) { _photo = photo; _cache?.Dispose(); _cache = null; Invalidate(); }

    public DeviceView(Image photo)
    {
        _photo = photo;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
    }

    public void Redraw() { _cache?.Dispose(); _cache = null; Invalidate(); }

    protected override void OnMouseMove(MouseEventArgs e) { Cursor = Hit(e.Location) >= 0 ? Cursors.Hand : Cursors.Default; base.OnMouseMove(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Hit(e.Location) is int i && i >= 0) { Focus(); SpotClicked?.Invoke(i); }
        base.OnMouseUp(e);
    }

    int Hit(Point p)
    {
        int best = -1;
        float d = 14 * DeviceDpi / 96f;
        for (int i = 0; i < Spots.Count; i++)
        {
            float to = MathF.Sqrt(MathF.Pow(p.X - Spots[i].At.X, 2) + MathF.Pow(p.Y - Spots[i].At.Y, 2));
            if (to < d) { d = to; best = i; }
        }
        return best >= 0 ? best : Spots.FindIndex(s => s.Label.Contains(p));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Matrix.Paint(this, e.Graphics);
        _cache ??= Draw();
        e.Graphics.DrawImageUnscaled(_cache, 0, 0);
    }

    Bitmap Draw()
    {
        var bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = DeviceDpi / 96f;
        float fit = Math.Min((Width - (2 * LabelWidth + 16) * k) / _photo.Width, (Height - 8 * k) / _photo.Height);
        var box = new RectangleF((Width - _photo.Width * fit) / 2, (Height - _photo.Height * fit) / 2, _photo.Width * fit, _photo.Height * fit);
        Glow(g, Width / 2f, Height / 2f, box.Height * 0.62f);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(_photo, box);
        DrawSpots(g, k, box);
        return bmp;
    }

    static void Glow(Graphics g, float x, float y, float r)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(x - r, y - r, 2 * r, 2 * r);
        using var glow = new PathGradientBrush(path) { CenterColor = Color.FromArgb(110, MainForm.Accent), SurroundColors = new[] { Color.Transparent } };
        g.FillPath(glow, path);
    }

    void DrawSpots(Graphics g, float k, RectangleF box)
    {
        foreach (var s in Spots) s.At = new PointF(box.X + s.OnPhoto.X * box.Width, box.Y + s.OnPhoto.Y * box.Height);
        float w = LabelWidth * k, h = 38 * k, gap = 5 * k;
        foreach (var s in Spots)
        {
            int count = Spots.Count(o => o.Left == s.Left);
            float top = (Height - (count * (h + gap) - gap)) / 2;
            s.Label = new RectangleF(s.Left ? 4 * k : Width - w - 4 * k, top + s.Row * (h + gap), w, h);
        }
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
        using var accent = new SolidBrush(MainForm.Accent);
        using var fg = new SolidBrush(MainForm.Fg);
        using var small = new Font("Segoe UI", 8.25f);
        using var bold = new Font("Consolas", 9f, FontStyle.Bold);
        foreach (var s in Spots)
        {
            bool left = s.Label.X < Width / 2f;
            var color = s.Lit || s.Selected ? MainForm.Accent : Matrix.Mix(MainForm.Accent, Color.Black, .22f);
            var edge = new PointF(left ? s.Label.Right : s.Label.Left, s.Label.Y + s.Label.Height / 2);
            if (s.Selected || s.Lit)
                using (var pen = new Pen(color, 1.8f * k))
                    g.DrawLines(pen, new[] { edge, new PointF(edge.X + (left ? 12 : -12) * k, edge.Y), s.At });
            float r = (s.Selected || s.Lit ? 8 : 5.5f) * k;
            using (var fill = new SolidBrush(s.Lit ? Color.White : s.Selected ? MainForm.Accent : Color.FromArgb(225, 6, 10, 14))) g.FillEllipse(fill, s.At.X - r, s.At.Y - r, 2 * r, 2 * r);
            using (var pen = new Pen(color, 1.6f * k)) g.DrawEllipse(pen, s.At.X - r, s.At.Y - r, 2 * r, 2 * r);
            using (var back = new SolidBrush(s.Lit ? Matrix.Mix(MainForm.Accent, Color.Black, .5f) : Color.FromArgb(235, s.Selected ? Matrix.Mix(MainForm.Card, MainForm.Accent, .24f) : MainForm.Card))) { using var tag = Matrix.Round(s.Label, 8 * k); g.FillPath(back, tag); }
            using (var pen = new Pen(s.Selected ? MainForm.Accent : MainForm.Line)) { using var tag = Matrix.Round(s.Label, 8 * k); g.DrawPath(pen, tag); }
            g.DrawString(s.Key, bold, accent, new RectangleF(s.Label.X + 8 * k, s.Label.Y + 3 * k, s.Label.Width - 12 * k, 17 * k), format);
            g.DrawString(s.Text, small, fg, new RectangleF(s.Label.X + 8 * k, s.Label.Y + 19 * k, s.Label.Width - 12 * k, 17 * k), format);
        }
    }

    protected override void OnSizeChanged(EventArgs e) { Redraw(); base.OnSizeChanged(e); }
}
