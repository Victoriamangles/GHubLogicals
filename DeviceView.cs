using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

#pragma warning disable WFO1000
namespace GHubLogicals;

/// <summary>Anklickbare Taste am Gerät.</summary>
sealed class Spot
{
    public string Key, Text = "";
    public string Label;        // Beschriftung auf der Taste (Gänge, unbekannte Mäuse)
    public bool Selected;
    public int Part;            // Tastennummer im Ersatzmodell
    public PointF[][] Polys = Array.Empty<PointF[]>();  // Umrisse, 0 bis 1 bezogen auf das Foto; leer = in dieser Ansicht nicht zu sehen
    public PointF[] Poly { set => Polys = new[] { value }; }
    public PointF[][] At = Array.Empty<PointF[]>();     // Umrisse auf dem Bildschirm

    /// <summary>Ecken abrunden: jede Ecke wird durch einen Bogen ersetzt, der höchstens bis zur Mitte der Kanten reicht.</summary>
    public static PointF[] Smooth(float radius, PointF[] p)
    {
        var result = new List<PointF>();
        for (int i = 0; i < p.Length; i++)
        {
            PointF c = p[i], a = Toward(c, p[(i + p.Length - 1) % p.Length]), b = Toward(c, p[(i + 1) % p.Length]);
            for (int n = 0; n <= 6; n++)
            {
                float t = n / 6f, u = 1 - t;
                result.Add(new PointF(u * u * a.X + 2 * u * t * c.X + t * t * b.X, u * u * a.Y + 2 * u * t * c.Y + t * t * b.Y));
            }
        }
        return result.ToArray();

        PointF Toward(PointF from, PointF to)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y, len = MathF.Sqrt(dx * dx + dy * dy);
            float t = len == 0 ? 0 : Math.Min(radius / len, .5f);
            return new PointF(from.X + dx * t, from.Y + dy * t);
        }
    }

    public static PointF[] Px(float w, float h, params float[] xy) =>
        Enumerable.Range(0, xy.Length / 2).Select(i => new PointF(xy[2 * i] / w, xy[2 * i + 1] / h)).ToArray();

    public static PointF[] Oval(float w, float h, float cx, float cy, float rx, float ry) =>
        Enumerable.Range(0, 20).Select(i => new PointF((cx + rx * MathF.Cos(i * MathF.PI / 10)) / w, (cy + ry * MathF.Sin(i * MathF.PI / 10)) / h)).ToArray();
}

/// <summary>Zeichnet ein Modell in Software: Bildpunkte plus je Punkt die Tastennummer.</summary>
static class Renderer
{
    public const int Nothing = -1;

    public sealed class Picture
    {
        public int Width, Height;
        public int[] Color;       // vormultipliziertes ARGB
        public short[] Button;    // Tastennummer oder Nothing
    }

    public static Matrix4x4 Turn(float yaw, float pitch) => Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch);

    const float Distance = 900;

    /// <summary>Maßstab, bei dem das Modell aus der Startansicht das Feld füllt.</summary>
    public static (float Scale, Vector3 Centre) Fit(Model3D m, int width, int height)
    {
        var min = new Vector3(float.MaxValue); var max = new Vector3(float.MinValue);
        foreach (var p in m.P) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        var centre = (min + max) / 2;
        var turn = Turn(m.Yaw, m.Pitch);
        float x = 1, y = 1;
        foreach (var p in m.P)
        {
            var q = Vector3.Transform(p - centre, turn);
            float d = Distance / (Distance - q.Z);
            x = Math.Max(x, Math.Abs(q.X * d)); y = Math.Max(y, Math.Abs(q.Y * d));
        }
        return (Math.Min(width * .46f / x, height * .47f / y), centre);
    }

    public static Picture Draw(Model3D m, int width, int height, float yaw, float pitch, float scale, Vector3 centre, Color accent, int ss = 2)
    {
        int w = width * ss, h = height * ss;
        var turn = Turn(yaw, pitch);
        var normals = m.Normals;
        int count = m.P.Count;
        var sx = new float[count]; var sy = new float[count]; var sz = new float[count];
        var nv = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            var q = Vector3.Transform(m.P[i] - centre, turn);
            float d = 1 / (Distance - q.Z), k = scale * ss * Distance * d;
            sx[i] = w / 2f + q.X * k; sy[i] = h / 2f - q.Y * k; sz[i] = d;
            nv[i] = Vector3.TransformNormal(normals[i], turn);
        }

        var color = new int[w * h];
        var depth = new float[w * h];
        var tri = new int[w * h];
        var key = Vector3.Normalize(new Vector3(-.45f, .7f, .55f));
        var fill = Vector3.Normalize(new Vector3(.75f, .15f, .45f));
        var half = Vector3.Normalize(key + Vector3.UnitZ);

        const int Bands = 24;
        var bins = new List<int>[Bands];
        for (int i = 0; i < Bands; i++) bins[i] = new List<int>();
        int bandHeight = h / Bands + 1;
        for (int t = 0; t < m.T.Count; t += 3)
        {
            float a = sy[m.T[t]], b = sy[m.T[t + 1]], c = sy[m.T[t + 2]];
            int from = Math.Max(0, (int)Math.Min(a, Math.Min(b, c)) / bandHeight), to = Math.Min(Bands - 1, (int)Math.Max(a, Math.Max(b, c)) / bandHeight);
            for (int i = from; i <= to; i++) bins[i].Add(t);
        }

        Parallel.For(0, Bands, band =>
        {
            int top = band * bandHeight, bottom = Math.Min(h, top + bandHeight);
            foreach (int t in bins[band])
            {
                int i0 = m.T[t], i1 = m.T[t + 1], i2 = m.T[t + 2];
                float x0 = sx[i0], y0 = sy[i0], x1 = sx[i1], y1 = sy[i1], x2 = sx[i2], y2 = sy[i2];
                float area = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0);
                if (Math.Abs(area) < 1e-6f) continue;
                int minX = Math.Max(0, (int)Math.Min(x0, Math.Min(x1, x2))), maxX = Math.Min(w - 1, (int)Math.Max(x0, Math.Max(x1, x2)) + 1);
                int minY = Math.Max(top, (int)Math.Min(y0, Math.Min(y1, y2))), maxY = Math.Min(bottom - 1, (int)Math.Max(y0, Math.Max(y1, y2)) + 1);
                var part = m.Parts[m.Of[t / 3]];
                var basis = new Vector3(part.Color.R, part.Color.G, part.Color.B);   // Leuchtteile in Originalfarbe
                float inv = 1 / area;
                for (int y = minY; y <= maxY; y++)
                {
                    float py = y + .5f;
                    for (int x = minX; x <= maxX; x++)
                    {
                        float px = x + .5f;
                        float u = ((x1 - px) * (y2 - py) - (y1 - py) * (x2 - px)) * inv;
                        float v = ((x2 - px) * (y0 - py) - (y2 - py) * (x0 - px)) * inv;
                        float s = 1 - u - v;
                        if (u < -1e-5f || v < -1e-5f || s < -1e-5f) continue;
                        int at = y * w + x;
                        float z = u * sz[i0] + v * sz[i1] + s * sz[i2];
                        if (z <= depth[at]) continue;
                        depth[at] = z; tri[at] = t / 3 + 1;
                        Vector3 c = basis;
                        if (!part.Glow)
                        {
                            var n = Vector3.Normalize(nv[i0] * u + nv[i1] * v + nv[i2] * s);
                            if (n.Z < 0) n = -n;
                            float diffuse = .45f + .75f * Math.Max(0, Vector3.Dot(n, key)) + .3f * Math.Max(0, Vector3.Dot(n, fill));
                            float spec = Math.Max(0, Vector3.Dot(n, half));
                            spec *= spec; spec *= spec; spec *= spec; spec *= spec; spec *= spec;   // hoch 32
                            float rim = 1 - n.Z; rim = rim * rim * rim;
                            // neutrales Studiolicht: Glanzteile spiegeln zwei weiche Lichtkästen (oben und seitlich)
                                var mirror = 2 * n.Z * n - Vector3.UnitZ;
                                float box = Soft(mirror.Y, .42f, .85f) + .7f * Soft(mirror.X, -.92f, -.55f) + .4f * Soft(mirror.X, .7f, .95f);
                                float shine = Math.Max(0, part.Gloss - .3f);
                                c = basis * diffuse + new Vector3(spec * part.Gloss * 170 + box * shine * shine * 72 + Math.Max(0, n.Y) * part.Gloss * 16)
                                    + new Vector3(120, 128, 140) * (rim * .3f);
                        }
                        c = Vector3.Clamp(c, Vector3.Zero, new Vector3(255));
                        color[at] = unchecked((int)0xFF000000) | (int)c.X << 16 | (int)c.Y << 8 | (int)c.Z;
                    }
                }
            }
        });

        // verkleinern (glatte Kanten) und Tastennummern merken
        var result = new Picture { Width = width, Height = height, Color = new int[width * height], Button = new short[width * height] };
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                int a = 0, r = 0, g = 0, b = 0;
                for (int j = 0; j < ss; j++)
                    for (int i = 0; i < ss; i++)
                    {
                        uint c = (uint)color[(y * ss + j) * w + x * ss + i];
                        a += (int)(c >> 24); r += (int)(c >> 16 & 255); g += (int)(c >> 8 & 255); b += (int)(c & 255);
                    }
                int n = ss * ss;
                result.Color[y * width + x] = a / n << 24 | r / n << 16 | g / n << 8 | b / n;
                int t = tri[(y * ss + ss / 2) * w + x * ss + ss / 2];
                result.Button[y * width + x] = t == 0 ? (short)Nothing : (short)m.Parts[m.Of[t - 1]].Button;
            }
        });
        return result;
    }

    static float Soft(float v, float from, float to)
    {
        float e = Math.Min(v - from, to - v) / .09f;
        return e <= 0 ? 0 : e >= 1 ? 1 : e * e * (3 - 2 * e);
    }

    /// <summary>Ruhiges Bild eines Modells, z. B. für die Karten der Übersicht.</summary>
    public static Bitmap Snapshot(Model3D m, int width, int height, Color accent)
    {
        var (scale, centre) = Fit(m, width, height);
        var picture = Draw(m, width, height, m.Yaw, m.Pitch, scale, centre, accent);
        return ToBitmap(picture.Color, width, height, null);
    }

    public static Bitmap ToBitmap(int[] pixels, int width, int height, Bitmap reuse)
    {
        if (reuse == null || reuse.Width != width || reuse.Height != height) { reuse?.Dispose(); reuse = new Bitmap(width, height, PixelFormat.Format32bppPArgb); }
        var data = reuse.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        reuse.UnlockBits(data);
        return reuse;
    }
}

/// <summary>Foto des Geräts mit anklickbaren, umrandeten Tasten. Nur wenn kein Foto vorhanden ist
/// (öffentliche Fassung ohne Herstellerbilder), steht dort ersatzweise das drehbare Modell.</summary>
sealed class DeviceView : Control
{
    Model3D _model;
    Image _photo; Bitmap _scaled;      // Foto und dasselbe in Anzeigegröße
    public readonly List<Spot> Spots = new();
    public event Action<int> SpotClicked;
    /// <summary>Das Foto wurde zur Seite gezogen: Gerät wenden.</summary>
    public event Action Turned;
    /// <summary>Das Gerät bewegt sich leicht von selbst.</summary>
    public bool Sway;

    float _yaw, _pitch, _phase, _glowPhase, _scale;
    Vector3 _centre;
    Renderer.Picture _picture;
    PointF[] _middle = new PointF[128];
    Bitmap _frame;
    int _hover = -1;
    Point _down; bool _pressed, _dragged; float _yaw0, _pitch0;
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 40 };

    public DeviceView(string photo, Func<Model3D> model)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Show(photo, model);
        _anim.Tick += (_, _) => Animate();
    }

    public bool HasPhoto => _photo != null;

    public void Show(string photo, Func<Model3D> model)
    {
        _photo?.Dispose(); _photo = null; _model = null;
        _scaled?.Dispose(); _scaled = null; _hover = -1;
        if (Pictures.Has(photo)) { _photo = Pictures.Load(photo); Invalidate(); }
        else SetModel(model());
    }

    void SetModel(Model3D model)
    {
        _model = model; _yaw = model.Yaw; _pitch = model.Pitch; _scale = 0; _picture = null;
        Invalidate();
    }

    public void Redraw() => Invalidate();
    /// <summary>Neu rechnen (z. B. nach Farbwechsel).</summary>
    public void Recolor() { _picture = null; Invalidate(); }

    // Nur bewegen, wenn die Seite wirklich zu sehen ist
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); _anim.Enabled = Visible; }
    protected override void OnSizeChanged(EventArgs e) { _scaled?.Dispose(); _scaled = null; _scale = 0; _picture = null; Invalidate(); base.OnSizeChanged(e); }
    protected override void Dispose(bool disposing) { if (disposing) { _anim.Dispose(); _frame?.Dispose(); _scaled?.Dispose(); _photo?.Dispose(); } base.Dispose(disposing); }

    void Animate()
    {
        if (!Visible || FindForm() is not { Visible: true, WindowState: not FormWindowState.Minimized }) return;
        _glowPhase += .15f;
        // Schwingen pausiert, solange eine Taste angepeilt oder gedreht wird
        if (Sway && _photo == null && _hover < 0 && !_pressed) { _phase += .028f; _picture = null; Invalidate(); }
        else if (Spots.Any(s => s.Selected)) Invalidate();
    }

    float Yaw => _yaw + (Sway ? MathF.Sin(_phase) * .13f : 0);
    float Pitch => _pitch + (Sway ? MathF.Sin(_phase * .63f) * .04f : 0);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { _pressed = true; _dragged = false; _down = e.Location; _yaw0 = _yaw; _pitch0 = _pitch; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_pressed && _photo == null && (_dragged || Math.Abs(e.X - _down.X) + Math.Abs(e.Y - _down.Y) > 5))
        {
            _dragged = true;
            _yaw = _yaw0 + (e.X - _down.X) * .009f;
            _pitch = Math.Clamp(_pitch0 + (e.Y - _down.Y) * .008f, -1.55f, 1.55f);
            Cursor = Cursors.SizeAll;
            _picture = null; Invalidate();
        }
        else
        {
            int h = Hit(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
            Cursor = h >= 0 ? Cursors.Hand : _photo != null ? Cursors.Default : Cursors.SizeAll;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = false;
            if (_photo != null && Math.Abs(e.X - _down.X) > 40 * DeviceDpi / 96f) Turned?.Invoke();
            else if (!_dragged && Hit(e.Location) is int i && i >= 0) SpotClicked?.Invoke(i);
            if (_dragged) { _picture = null; Invalidate(); }   // wieder fein rechnen
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnDoubleClick(EventArgs e)
    {
        if (_photo == null && _hover < 0) { _yaw = _model.Yaw; _pitch = _model.Pitch; _phase = 0; _picture = null; Invalidate(); }
        base.OnDoubleClick(e);
    }

    /// <summary>Taste unter dem Zeiger: die kleinste umschließende, sonst die nächstgelegene Kante.</summary>
    int HitPhoto(Point p)
    {
        Place();
        float best = 6 * DeviceDpi / 96f, area = float.MaxValue;
        int inside = -1, close = -1;
        for (int i = 0; i < Spots.Count; i++)
        foreach (var a in Spots[i].At)
        {
            bool hit = false; float twice = 0;
            for (int j = 0, k = a.Length - 1; j < a.Length; k = j++)
            {
                if ((a[j].Y > p.Y) != (a[k].Y > p.Y) && p.X < (a[k].X - a[j].X) * (p.Y - a[j].Y) / (a[k].Y - a[j].Y) + a[j].X) hit = !hit;
                twice += a[k].X * a[j].Y - a[j].X * a[k].Y;
                float dx = a[k].X - a[j].X, dy = a[k].Y - a[j].Y, len = dx * dx + dy * dy;
                float t = len == 0 ? 0 : Math.Clamp(((p.X - a[j].X) * dx + (p.Y - a[j].Y) * dy) / len, 0, 1);
                float ex = p.X - a[j].X - t * dx, ey = p.Y - a[j].Y - t * dy, d = MathF.Sqrt(ex * ex + ey * ey);
                if (d < best) { best = d; close = i; }
            }
            if (hit && Math.Abs(twice) < area) { area = Math.Abs(twice); inside = i; }
        }
        return inside >= 0 ? inside : close;
    }

    SizeF Fit()
    {
        float k = DeviceDpi / 96f;
        float fit = Math.Min((Width - 24 * k) / _photo.Width, (Height - 30 * k) / _photo.Height);
        return new SizeF(Math.Max(1, (int)(_photo.Width * fit)), Math.Max(1, (int)(_photo.Height * fit)));
    }

    /// <summary>Lage des Fotos im Fenster; Umrisse der Tasten dazu umrechnen.</summary>
    Point Place()
    {
        var size = Fit();
        int x = (int)(Width - size.Width) / 2, y = (int)(Height - 22 * DeviceDpi / 96f - size.Height) / 2;
        foreach (var s in Spots) s.At = s.Polys.Select(a => a.Select(p => new PointF(x + p.X * size.Width, y + p.Y * size.Height)).ToArray()).ToArray();
        return new Point(x, y);
    }

    void PaintPhoto(Graphics g, float k)
    {
        var at = Place();
        if (_scaled == null)
        {
            var size = Fit();
            _scaled = new Bitmap((int)size.Width, (int)size.Height, PixelFormat.Format32bppPArgb);
            using var s = Graphics.FromImage(_scaled);
            s.InterpolationMode = InterpolationMode.HighQualityBicubic;
            s.PixelOffsetMode = PixelOffsetMode.HighQuality;
            s.DrawImage(_photo, 0, 0, _scaled.Width, _scaled.Height);
        }
        g.DrawImageUnscaled(_scaled, at);

        var accent = MainForm.Accent;
        float pulse = (MathF.Sin(_glowPhase * 2) + 1) / 2;
        using var label = new Font("Segoe UI Semibold", 9.5f);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        for (int i = 0; i < Spots.Count; i++)
        {
            var s = Spots[i];
            if (s.At.Length == 0) continue;
            using var path = new GraphicsPath();
            foreach (var a in s.At) path.AddPolygon(a);
            bool hover = i == _hover, on = s.Selected;
            if (on || hover)
            {
                using var fill = new SolidBrush(Color.FromArgb(on ? 55 + (int)(45 * pulse) : 45, accent));
                g.FillPath(fill, path);
            }
            else if (s.Label != null) { using var back = new SolidBrush(Color.FromArgb(200, MainForm.Card)); g.FillPath(back, path); }
            float wide = on ? 7 + 4 * pulse : hover ? 7 : 4;
            using (var soft = new Pen(Color.FromArgb(on || hover ? 90 : 45, accent), wide * k) { LineJoin = LineJoin.Round }) g.DrawPath(soft, path);
            using (var pen = new Pen(on || hover ? Matrix.Mix(accent, Color.White, .35f) : Color.FromArgb(215, accent), (on || hover ? 2.2f : 1.4f) * k) { LineJoin = LineJoin.Round })
                g.DrawPath(pen, path);
            if (s.Label != null)
            {
                using var fg = new SolidBrush(MainForm.Fg);
                g.DrawString(s.Label, label, fg, path.GetBounds(), center);
            }
        }
    }

    /// <summary>Taste unter dem Zeiger, mit ein paar Bildpunkten Fangbereich.</summary>
    int Hit(Point p)
    {
        if (_photo != null) return HitPhoto(p);
        if (_picture == null) return _hover;
        for (int r = 0; r <= 6; r += 2)
            for (int dy = -r; dy <= r; dy += 2)
                for (int dx = -r; dx <= r; dx += 2)
                {
                    int x = p.X + dx, y = p.Y + dy;
                    if (x < 0 || y < 0 || x >= _picture.Width || y >= _picture.Height) continue;
                    int button = _picture.Button[y * _picture.Width + x];
                    if (button < 0) continue;
                    int i = Spots.FindIndex(s => s.Part == button);
                    if (i >= 0) return i;
                }
        return -1;
    }

    void Prepare()
    {
        if (_picture != null) return;
        int width = Math.Max(1, Width), height = Math.Max(1, Height - (int)(22 * DeviceDpi / 96f));
        if (_scale == 0) (_scale, _centre) = Renderer.Fit(_model, width, height);
        // während des Ziehens grob rechnen, damit es flüssig bleibt
        _picture = Renderer.Draw(_model, width, height, Yaw, Pitch, _scale, _centre, MainForm.Accent, _pressed && _dragged ? 1 : 2);
    }

    /// <summary>Umrisse und Füllung der Tasten direkt ins Bild legen – folgt exakt ihrer Form.</summary>
    void Compose()
    {
        int w = _picture.Width, h = _picture.Height;
        var accent = MainForm.Accent;
        float pulse = (MathF.Sin(_glowPhase * 2) + 1) / 2;
        var style = new (int Fill, int FillA, int Line, int Width)[128];
        for (int i = 0; i < Spots.Count; i++)
        {
            var s = Spots[i];
            bool hover = i == _hover, on = s.Selected;
            var line = on || hover ? Matrix.Mix(accent, Color.White, .45f) : accent;
            if (s.Part >= 0 && s.Part < style.Length)
                style[s.Part] = (accent.ToArgb(), on ? 70 + (int)(60 * pulse) : hover ? 60 : 0, line.ToArgb(), on || hover ? 2 : 1);
        }

        var pixels = (int[])_picture.Color.Clone();
        var buttons = _picture.Button;
        int thick = Math.Max(1, (int)Math.Round(DeviceDpi / 96f));
        var sum = new (long X, long Y, int N)[128];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int at = y * w + x, id = buttons[at];
                if (id < 0 || id >= style.Length || style[id].Line == 0) continue;
                sum[id] = (sum[id].X + x, sum[id].Y + y, sum[id].N + 1);
                var st = style[id];
                int reach = st.Width * thick;
                bool edge = x < reach || y < reach || x >= w - reach || y >= h - reach
                    || buttons[at - reach] != id || buttons[at + reach] != id || buttons[at - reach * w] != id || buttons[at + reach * w] != id;
                if (edge) pixels[at] = st.Line;
                else if (st.FillA > 0) pixels[at] = Mix(pixels[at], st.Fill, st.FillA);
            }
        _middle = sum.Select(s => s.N == 0 ? PointF.Empty : new PointF((float)s.X / s.N, (float)s.Y / s.N)).ToArray();
        _frame = Renderer.ToBitmap(pixels, w, h, _frame);
    }

    static int Mix(int under, int over, int a)
    {
        int r = ((under >> 16 & 255) * (255 - a) + (over >> 16 & 255) * a) / 255;
        int g = ((under >> 8 & 255) * (255 - a) + (over >> 8 & 255) * a) / 255;
        int b = ((under & 255) * (255 - a) + (over & 255) * a) / 255;
        return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Matrix.Paint(this, g);
        float k = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float r = Height * .62f;
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(Width / 2f - r, Height / 2f - r, 2 * r, 2 * r);
            using var glow = new PathGradientBrush(path) { CenterColor = Color.FromArgb(70, MainForm.Accent), SurroundColors = new[] { Color.Transparent } };
            g.FillPath(glow, path);
        }
        using var label = new Font("Segoe UI Semibold", 9.5f);
        if (_photo != null) PaintPhoto(g, k);
        else
        {
            Prepare();
            Compose();
            g.DrawImageUnscaled(_frame, 0, 0);
    
            using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var fg = new SolidBrush(MainForm.Fg);
            foreach (var s in Spots)
                if (s.Label != null && s.Part < _middle.Length && _middle[s.Part] is { IsEmpty: false } c)
                    g.DrawString(s.Label, label, fg, c, centre);
        }

        // eine Zeile unten: Name und Belegung der angepeilten bzw. gewählten Taste
        int at = _hover >= 0 && _hover < Spots.Count ? _hover : Spots.FindIndex(s => s.Selected);
        if (at >= 0)
            TextRenderer.DrawText(g, $"{Spots[at].Key}  –  {Spots[at].Text}", label, new Rectangle(0, Height - (int)(22 * k), Width, (int)(22 * k)), MainForm.Fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        if (_photo == null) TextRenderer.DrawText(g, "Ziehen = drehen · Doppelklick = Ausgangsansicht", Font, new Rectangle(Width - (int)(360 * k), (int)(4 * k), (int)(346 * k), (int)(22 * k)), MainForm.Dim,
            TextFormatFlags.Right | TextFormatFlags.SingleLine);
    }
}
