using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GHubLogicals;

/// <summary>Die wählbaren Designs neben dem Matrix-Regen. Alle Farben kommen aus der Akzentfarbe.</summary>
static class Backdrop
{
    public static readonly (string Id, string Name)[] Designs = { ("matrix", "Matrix"), ("aurora", "Polarlicht"), ("carbon", "Karbon"), ("horizont", "Horizont") };
    public static string Design = "matrix";

    /// <summary>Eckenrundung der Karten und Knöpfe passend zum Design.</summary>
    public static float Corner => Design switch { "aurora" => 1.6f, "carbon" => .4f, "horizont" => .15f, _ => 1f };

    static Bitmap _small, _weave;
    static int _weaveKey;

    public static void Draw(Graphics g, Size size, float scale, float t)
    {
        if (Design == "aurora") Aurora(g, size, t);
        else if (Design == "carbon") Carbon(g, size, scale, t);
        else Horizon(g, size, scale, t);
    }

    // Weiche Lichtbänder, klein berechnet und vergrößert
    static void Aurora(Graphics g, Size size, float t)
    {
        const int Step = 5;
        int w = size.Width / Step + 1, h = size.Height / Step + 1;
        if (_small == null || _small.Width != w || _small.Height != h) { _small?.Dispose(); _small = new Bitmap(w, h, PixelFormat.Format32bppPArgb); }
        var a = MainForm.Accent;
        // zwei Nachbarfarben aus der Akzentfarbe (Kanäle getauscht und gemischt)
        var colors = new[] { a, Matrix.Mix(a, Color.FromArgb(a.B, a.R, a.G), .65f), Matrix.Mix(a, Color.FromArgb(a.G, a.B, a.R), .65f) };
        var pixels = new int[w * h];
        for (int x = 0; x < w; x++)
        {
            float u = (float)x / w;
            var mid = new float[3]; var width = new float[3]; var power = new float[3];
            for (int i = 0; i < 3; i++)
            {
                mid[i] = .14f + i * .23f + .11f * MathF.Sin(u * (3.1f + i) + t * (.11f + .04f * i) + i * 2.1f) + .05f * MathF.Sin(u * 9 - t * .09f + i);
                width[i] = .075f + .03f * MathF.Sin(u * 5 + t * .07f + i * 4);
                power[i] = (.42f - i * .07f) * (.65f + .35f * MathF.Sin(u * 17 + t * .21f + i * 1.7f));
            }
            for (int y = 0; y < h; y++)
            {
                float v = (float)y / h, r = 5, gr = 7, b = 12;
                for (int i = 0; i < 3; i++)
                {
                    float d = (v - mid[i]) / width[i];
                    // nach oben lang auslaufend, unten weich begrenzt
                    float light = power[i] * MathF.Exp(d < 0 ? -d * d * .22f : -d * d * 2.2f);
                    r += colors[i].R * light; gr += colors[i].G * light; b += colors[i].B * light;
                }
                pixels[y * w + x] = unchecked((int)0xFF000000) | Math.Min(255, (int)r) << 16 | Math.Min(255, (int)gr) << 8 | Math.Min(255, (int)b);
            }
        }
        var data = _small.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        _small.UnlockBits(data);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(_small, new Rectangle(0, 0, size.Width, size.Height), 0, 0, w, h, GraphicsUnit.Pixel, edges);
    }

    // Kohlefasergewebe mit langsam wanderndem Glanz
    static void Carbon(Graphics g, Size size, float scale, float t)
    {
        var a = MainForm.Accent;
        int cell = Math.Max(4, (int)(7 * scale)), key = HashCode.Combine(size, a.ToArgb(), cell);
        if (_weave == null || _weaveKey != key)
        {
            using var tile = new Bitmap(cell * 2, cell * 2);
            using (var tg = Graphics.FromImage(tile))
            {
                tg.Clear(Color.FromArgb(9, 10, 12));
                var light = Matrix.Mix(Color.FromArgb(34, 36, 41), a, .08f);
                var dark = Color.FromArgb(12, 13, 15);
                for (int i = 0; i < 4; i++)
                {
                    var r = new Rectangle(i % 2 * cell, i / 2 * cell, cell, cell);
                    using var fill = new LinearGradientBrush(r, light, dark, i is 0 or 3 ? 0f : 90f);
                    tg.FillRectangle(fill, r.X, r.Y, cell - 1, cell - 1);
                }
            }
            _weave?.Dispose();
            _weave = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            _weaveKey = key;
            using var wg = Graphics.FromImage(_weave);
            using (var brush = new TextureBrush(tile)) wg.FillRectangle(brush, 0, 0, size.Width, size.Height);
            using (var shade = new LinearGradientBrush(new Rectangle(0, 0, size.Width, size.Height), Color.FromArgb(40, 0, 0, 0), Color.FromArgb(190, 0, 0, 0), 90f))
                wg.FillRectangle(shade, 0, 0, size.Width, size.Height);
            // Rennstreifen
            using var stripe = new SolidBrush(Color.FromArgb(34, a));
            float x = size.Width * .72f, s = size.Height * .45f;
            foreach (var (off, wide) in new[] { (0f, 46f), (62f, 14f), (88f, 5f) })
                wg.FillPolygon(stripe, new PointF[] { new(x + off * scale, 0), new(x + (off + wide) * scale, 0), new(x - s + (off + wide) * scale, size.Height), new(x - s + off * scale, size.Height) });
        }
        g.DrawImageUnscaled(_weave, 0, 0);
        float span = size.Width * .5f, pos = (t * 28 * scale) % (size.Width + span * 2) - span;
        var band = new RectangleF(pos, -1, span, size.Height + 2);
        using var sweep = new LinearGradientBrush(band, Color.Transparent, Color.Transparent, 12f);
        sweep.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, a), Color.FromArgb(26, a), Color.FromArgb(0, a) }, Positions = new[] { 0f, .5f, 1f } };
        g.FillRectangle(sweep, band);
    }

    // Gitterboden bis zum Horizont, der auf einen zuläuft
    static void Horizon(Graphics g, Size size, float scale, float t)
    {
        var a = MainForm.Accent;
        int w = size.Width, h = size.Height, horizon = (int)(h * .56f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var sky = new LinearGradientBrush(new Rectangle(0, -1, w, horizon + 2), Color.FromArgb(4, 5, 10), Matrix.Mix(Color.FromArgb(8, 8, 16), a, .24f), 90f))
            g.FillRectangle(sky, 0, 0, w, horizon);
        var stars = new Random(7);
        for (int i = 0; i < 110; i++)
        {
            float x = stars.Next(w), y = stars.Next(horizon - (int)(30 * scale)), phase = stars.Next(628) / 100f;
            using var dot = new SolidBrush(Color.FromArgb(40 + (int)(70 * (MathF.Sin(t * 1.3f + phase) + 1) / 2), Matrix.Mix(a, Color.White, .6f)));
            g.FillEllipse(dot, x, y, 1.8f * scale, 1.8f * scale);
        }
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(-w * .1f, horizon - h * .17f, w * 1.2f, h * .34f);
            using var glow = new PathGradientBrush(path) { CenterColor = Color.FromArgb(90, a), SurroundColors = new[] { Color.FromArgb(0, a) } };
            g.FillPath(glow, path);
        }
        using (var ground = new SolidBrush(Color.FromArgb(5, 6, 10))) g.FillRectangle(ground, 0, horizon, w, h - horizon);
        float depth = h - horizon;
        for (int i = -16; i <= 16; i++)
        {
            using var line = new Pen(Color.FromArgb(70, a), scale);
            g.DrawLine(line, w / 2f + i * 16 * scale, horizon, w / 2f + i * 150 * scale, h);
        }
        for (int i = 0; i < 14; i++)
        {
            float z = (i + 1 - t * .35f % 1) / 14f, y = horizon + depth * (1 - z) * (1 - z);
            using var line = new Pen(Color.FromArgb((int)(20 + 90 * (1 - z)), a), scale);
            g.DrawLine(line, 0, y, w, y);
        }
        using var edge = new Pen(Color.FromArgb(190, a), 1.6f * scale);
        g.DrawLine(edge, 0, horizon, w, horizon);
    }
}
