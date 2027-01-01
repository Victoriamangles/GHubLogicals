using System.Numerics;

namespace GHubLogicals;

/// <summary>Ein Bauteil: Farbe, Glanz und – bei Tasten – die Nummer, unter der es angeklickt wird.</summary>
readonly record struct Part(Color Color, float Gloss, int Button, bool Glow);

/// <summary>Dreiecksgitter eines Geräts. Maße in Millimetern, x = rechts, y = oben, z = zum Betrachter.
/// Eigene Geräte: Bauteile mit den Werkzeugen unten (Loft, Tube, Patch …) zusammensetzen.</summary>
sealed class Model3D
{
    public readonly List<Vector3> P = new();
    public readonly List<int> T = new();        // je Dreieck drei Punkte
    public readonly List<int> Of = new();       // je Dreieck das Bauteil
    public readonly List<Part> Parts = new();
    Vector3[] _normals;
    int _part;

    public float Yaw, Pitch;                    // Ansicht beim Öffnen

    void Use(Color c, float gloss = .3f, int button = -1, bool glow = false) { _part = Parts.Count; Parts.Add(new Part(c, gloss, button, glow)); }

    int V(Vector3 p) { P.Add(p); return P.Count - 1; }
    void Tri(int a, int b, int c) { T.Add(a); T.Add(b); T.Add(c); Of.Add(_part); }

    public Vector3[] Normals
    {
        get
        {
            if (_normals != null) return _normals;
            var n = new Vector3[P.Count];
            for (int i = 0; i < T.Count; i += 3)
            {
                var f = Vector3.Cross(P[T[i + 1]] - P[T[i]], P[T[i + 2]] - P[T[i]]);
                for (int k = 0; k < 3; k++)
                {
                    var old = n[T[i + k]];
                    n[T[i + k]] = old + (Vector3.Dot(old, f) < 0 ? -f : f);
                }
            }
            for (int i = 0; i < n.Length; i++) n[i] = n[i].LengthSquared() > 1e-12f ? Vector3.Normalize(n[i]) : Vector3.UnitY;
            return _normals = n;
        }
    }

    // ---------- Werkzeuge ----------

    /// <summary>Verbindet gleich lange Querschnitte zu einem Körper.</summary>
    void Loft(IReadOnlyList<Vector3[]> rings, bool closed = true, bool caps = true)
    {
        var id = rings.Select(r => r.Select(V).ToArray()).ToArray();
        int n = id[0].Length;
        for (int i = 0; i + 1 < id.Length; i++)
            for (int k = 0; k < (closed ? n : n - 1); k++)
            {
                int j = (k + 1) % n;
                Tri(id[i][k], id[i][j], id[i + 1][j]); Tri(id[i][k], id[i + 1][j], id[i + 1][k]);
            }
        if (!caps) return;
        foreach (var r in new[] { rings[0], rings[^1] })
        {
            var mid = V(r.Aggregate(Vector3.Zero, (s, v) => s + v) / r.Length);
            var edge = r.Select(V).ToArray();
            for (int k = 0; k < n; k++) Tri(mid, edge[k], edge[(k + 1) % n]);
        }
    }

    static Vector3[] Ring(int n, Func<float, Vector3> f) => Enumerable.Range(0, n).Select(i => f(i * MathF.Tau / n)).ToArray();

    /// <summary>Superellipse: exp 1 = Ellipse, kleiner = eckiger.</summary>
    static float Se(float v, float exp) => MathF.Sign(v) * MathF.Pow(MathF.Abs(v), exp);

    /// <summary>Schlauch mit rechteckig-runder Querschnittsform entlang eines Pfads.</summary>
    void Tube(Func<float, Vector3> path, int steps, Vector3 side, float w, float h, float exp = 1, int around = 24)
    {
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            var dir = Vector3.Normalize(path(Math.Min(1, t + .01f)) - path(Math.Max(0, t - .01f)));
            var u = Vector3.Normalize(side - dir * Vector3.Dot(side, dir));
            var v = Vector3.Cross(dir, u);
            var c = path(t);
            rings.Add(Ring(around, a => c + u * (w * Se(MathF.Cos(a), exp)) + v * (h * Se(MathF.Sin(a), exp))));
        }
        Loft(rings);
    }

    /// <summary>Ecken einer Umrisslinie weich abrunden.</summary>
    static List<Vector2> Round(Vector2[] p, float radius)
    {
        var o = new List<Vector2>();
        for (int i = 0; i < p.Length; i++)
        {
            Vector2 a = p[(i + p.Length - 1) % p.Length], b = p[i], c = p[(i + 1) % p.Length];
            float ra = Math.Min(radius, (a - b).Length() * .45f), rc = Math.Min(radius, (c - b).Length() * .45f);
            Vector2 s = b + Vector2.Normalize(a - b) * ra, e = b + Vector2.Normalize(c - b) * rc;
            for (int k = 0; k <= 5; k++)
            {
                float t = k / 5f;
                var q = Vector2.Lerp(Vector2.Lerp(s, b, t), Vector2.Lerp(b, e, t), t);
                if (o.Count == 0 || (o[^1] - q).LengthSquared() > .01f) o.Add(q);
            }
        }
        return o;
    }

    static float Area(IReadOnlyList<Vector2> p)
    {
        float a = 0;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += p[j].X * p[i].Y - p[i].X * p[j].Y;
        return a / 2;
    }

    static List<Vector2> Inset(List<Vector2> p, float d)
    {
        float turn = Area(p) > 0 ? 1 : -1;
        var o = new List<Vector2>(p.Count);
        for (int i = 0; i < p.Count; i++)
        {
            var e1 = Vector2.Normalize(p[i] - p[(i + p.Count - 1) % p.Count]);
            var e2 = Vector2.Normalize(p[(i + 1) % p.Count] - p[i]);
            Vector2 n1 = new(-e1.Y * turn, e1.X * turn), n2 = new(-e2.Y * turn, e2.X * turn);
            var n = n1 + n2;
            float len = n.LengthSquared() < 1e-4f ? 1 : Math.Min(1.6f, 2 / n.Length());
            o.Add(p[i] + (n.LengthSquared() < 1e-4f ? n1 : Vector2.Normalize(n)) * (d * len));
        }
        return o;
    }

    static List<(int, int, int)> Ears(List<Vector2> p)
    {
        var left = Enumerable.Range(0, p.Count).ToList();
        if (Area(p) < 0) left.Reverse();
        var o = new List<(int, int, int)>();
        float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        for (int guard = 0; left.Count > 3 && guard < 4000; guard++)
        {
            bool cut = false;
            for (int i = 0; i < left.Count && !cut; i++)
            {
                int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                if (Cross(p[a], p[b], p[c]) <= 0) continue;
                if (left.Any(k => k != a && k != b && k != c && Cross(p[a], p[b], p[k]) >= 0 && Cross(p[b], p[c], p[k]) >= 0 && Cross(p[c], p[a], p[k]) >= 0)) continue;
                o.Add((a, b, c)); left.RemoveAt(i); cut = true;
            }
            if (!cut) left.RemoveAt(0);
        }
        if (left.Count == 3) o.Add((left[0], left[1], left[2]));
        return o;
    }

    /// <summary>Erhabene Fläche mit runder Kante, die sich einer Oberfläche anschmiegt.
    /// map: Punkt der Umrissebene + Höhe über der Oberfläche → Raumpunkt.</summary>
    void Patch(Vector2[] shape, Func<Vector2, float, Vector3> map, float height, float radius, float edge, float maxEdge, bool back = false)
    {
        var outer = Round(shape, radius);
        // lange Kanten unterteilen, sonst sticht die gewölbte Fläche darunter durch
        outer = Enumerable.Range(0, outer.Count).SelectMany(i =>
        {
            Vector2 from = outer[i], to = outer[(i + 1) % outer.Count];
            int parts = Math.Max(1, (int)MathF.Ceiling((to - from).Length() / maxEdge));
            return Enumerable.Range(0, parts).Select(j => Vector2.Lerp(from, to, (float)j / parts));
        }).ToList();
        var uv = new List<Vector2>();
        var at = new List<int>();
        int Add(Vector2 q, float h) { uv.Add(q); at.Add(V(map(q, h))); return uv.Count - 1; }

        // Ränder: Flanke, Rundung, Deckfläche
        var profile = new (float In, float H)[] { (0, -.8f), (0, height * .35f), (edge * .3f, height * .75f), (edge, height) };
        List<int> last = null; List<Vector2> top = null;
        foreach (var (inset, h) in profile)
        {
            top = inset == 0 ? outer : Inset(outer, inset);
            var ring = top.Select(q => Add(q, h)).ToList();
            if (last != null)
                for (int i = 0; i < ring.Count; i++)
                {
                    int j = (i + 1) % ring.Count;
                    Tri(at[last[i]], at[last[j]], at[ring[j]]); Tri(at[last[i]], at[ring[j]], at[ring[i]]);
                }
            last = ring;
        }

        // Deckfläche fein genug teilen, damit sie der Wölbung folgt
        var mids = new Dictionary<long, int>();
        bool Long(int a, int b) => (uv[a] - uv[b]).Length() > maxEdge;
        int Mid(int a, int b)
        {
            long key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
            return mids.TryGetValue(key, out int m) ? m : mids[key] = Add((uv[a] + uv[b]) / 2, height);
        }
        void Split(int a, int b, int c, int depth)
        {
            bool ab = depth < 7 && Long(a, b), bc = depth < 7 && Long(b, c), ca = depth < 7 && Long(c, a);
            int n = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0);
            if (n == 0) { Tri(at[a], at[b], at[c]); return; }
            depth++;
            if (n == 3)
            {
                int x = Mid(a, b), y = Mid(b, c), z = Mid(c, a);
                Split(a, x, z, depth); Split(x, b, y, depth); Split(z, y, c, depth); Split(x, y, z, depth);
                return;
            }
            // so drehen, dass ab geteilt wird und (bei zwei Kanten) auch bc
            if (!ab || n == 2 && !bc) { Split(b, c, a, depth - 1); return; }
            int m = Mid(a, b);
            if (n == 1) { Split(a, m, c, depth); Split(m, b, c, depth); return; }
            int k = Mid(b, c);
            Split(m, b, k, depth); Split(a, m, k, depth); Split(a, k, c, depth);
        }
        foreach (var (a, b, c) in Ears(top)) Split(last[a], last[b], last[c], 0);
        if (back)   // ebene Teile auch von hinten schließen
        {
            var under = outer.Select(q => Add(q, -.8f)).ToList();
            foreach (var (a, b, c) in Ears(outer)) Tri(at[under[c]], at[under[b]], at[under[a]]);
        }
    }

    /// <summary>Ebene im Raum: Ursprung, Rechts, Hoch – die Höhe zeigt aus der Ebene heraus.</summary>
    static Func<Vector2, float, Vector3> Plane(Vector3 o, Vector3 u, Vector3 v)
    {
        var n = Vector3.Normalize(Vector3.Cross(u, v));
        return (q, h) => o + u * q.X + v * q.Y + n * h;
    }

    static Vector2[] Pts(params float[] xy) => Enumerable.Range(0, xy.Length / 2).Select(i => new Vector2(xy[2 * i], xy[2 * i + 1])).ToArray();
    static Vector2[] Oval(float cx, float cy, float rx, float ry, int n = 24) =>
        Enumerable.Range(0, n).Select(i => new Vector2(cx + rx * MathF.Cos(i * MathF.Tau / n), cy + ry * MathF.Sin(i * MathF.Tau / n))).ToArray();
    static Vector2[] Box(float x, float y, float w, float h) => Pts(x, y, x + w, y, x + w, y + h, x, y + h);

    static Color Rgb(int r, int g, int b) => Color.FromArgb(r, g, b);

    /// <summary>Weiche Kurve durch die Stützpunkte (ohne Knicke).</summary>
    static float Curve(float x, params (float X, float Y)[] p)
    {
        if (x <= p[0].X) return p[0].Y;
        for (int i = 0; i + 1 < p.Length; i++)
        {
            if (x > p[i + 1].X) continue;
            float Slope(int k)
            {
                int a = Math.Max(0, k - 1), b = Math.Min(p.Length - 1, k + 1);
                return (p[b].Y - p[a].Y) / (p[b].X - p[a].X);
            }
            float h = p[i + 1].X - p[i].X, t = (x - p[i].X) / h, t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * p[i].Y + (t3 - 2 * t2 + t) * h * Slope(i) + (-2 * t3 + 3 * t2) * p[i + 1].Y + (t3 - t2) * h * Slope(i + 1);
        }
        return p[^1].Y;
    }

    static Vector2 Spline(Vector2[] p, float t)
    {
        float f = Math.Clamp(t, 0, 1) * (p.Length - 1);
        int i = Math.Min(p.Length - 2, (int)f);
        float u = f - i;
        Vector2 a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(p.Length - 1, i + 2)];
        return .5f * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u * u * u);
    }

    // ---------- Beschriftungen (Strichschrift auf 4 × 6 Feldern) ----------

    static readonly Dictionary<char, string> Glyphs = new()
    {
        ['0'] = "00 40 46 06 00", ['1'] = "15 26 20;10 30", ['2'] = "06 46 43 03 00 40", ['3'] = "06 46 40 00;13 43",
        ['4'] = "06 03 43;46 40", ['5'] = "46 06 03 43 40 00", ['6'] = "46 06 00 40 43 03", ['7'] = "06 46 20",
        ['8'] = "00 40 46 06 00;03 43", ['9'] = "43 03 06 46 40 00", ['G'] = "46 06 00 40 43 23", ['L'] = "06 00 40",
        ['R'] = "00 06 46 43 03;23 40", ['S'] = "46 06 03 43 40 00", ['H'] = "00 06;40 46;03 43", ['A'] = "00 04 26 44 40;03 43",
        ['E'] = "46 06 00 40;03 33", ['O'] = "00 40 46 06 00", ['P'] = "00 06 46 43 03", ['T'] = "06 46;26 20",
        ['I'] = "26 20", ['N'] = "00 06 40 46", ['+'] = "13 33;22 24", ['-'] = "13 33",
    };

    /// <summary>Flacher Strich auf einer Fläche (Breite in Millimetern).</summary>
    void Stroke(Func<Vector2, float, Vector3> map, Vector2 a, Vector2 b, float width, float h, int steps = 5)
    {
        int l = -1, r = -1;
        for (int i = 0; i <= steps; i++)
        {
            var q = Vector2.Lerp(a, b, (float)i / steps);
            var p = map(q, h);
            var dir = map(Vector2.Lerp(a, b, Math.Min(1, (i + .5f) / steps)), h) - map(Vector2.Lerp(a, b, Math.Max(0, (i - .5f) / steps)), h);
            var side = Vector3.Cross(map(q, h + 1) - p, dir);
            if (side.LengthSquared() < 1e-10f) continue;
            side = Vector3.Normalize(side) * (width / 2);
            int l2 = V(p - side), r2 = V(p + side);
            if (l >= 0) { Tri(l, r, r2); Tri(l, r2, l2); }
            l = l2; r = r2;
        }
    }

    void Line(Func<Vector2, float, Vector3> map, Vector2[] p, float width, float h)
    {
        for (int i = 0; i + 1 < p.Length; i++) Stroke(map, p[i], p[i + 1], width, h);
    }

    /// <summary>Schrift mittig um „at“; right/up: eine Buchstabenbreite bzw. -höhe in Koordinaten der Fläche.</summary>
    void Text(Func<Vector2, float, Vector3> map, string s, Vector2 at, Vector2 right, Vector2 up, float width, float h)
    {
        float x = -(s.Length * 1.45f - .45f) / 2;
        foreach (var c in s)
        {
            if (Glyphs.TryGetValue(c, out var g))
                foreach (var line in g.Split(';'))
                    Line(map, line.Split(' ').Select(t => at + right * (x + (t[0] - '0') / 4f) + up * ((t[1] - '0') / 6f - .5f)).ToArray(), width, h);
            x += 1.45f;
        }
    }

    // ---------- Maus G502 X Plus (Umrisse in Bildpunkten der Herstelleraufnahme von oben) ----------

    const float Mm = .219f, Mx = 537, My = 372;
    static float ML(float y) => Curve(y, (72, 488), (80, 455), (95, 434), (130, 414), (190, 394), (300, 378), (390, 376), (460, 386), (530, 404), (590, 428), (640, 472), (665, 515), (672, 545));
    static float MR(float y) => Curve(y, (72, 612), (80, 640), (100, 656), (160, 669), (240, 678), (330, 686), (420, 690), (500, 686), (570, 668), (630, 636), (665, 594), (672, 558));
    static float MH(float y) => Curve(y, (72, 14), (110, 20), (162, 26), (252, 31), (342, 36), (432, 41), (505, 40), (582, 32), (636, 22), (672, 10));
    const float Ex = .5f, Ey = .72f;

    static Vector3 MouseAt(float px, float py, float y) => new((Mx - px) * Mm, y - 18, (My - py) * Mm);

    static float MouseTop(float px, float py)
    {
        float mid = (ML(py) + MR(py)) / 2, half = (MR(py) - ML(py)) / 2;
        float c = MathF.Pow(Math.Clamp(Math.Abs(px - mid) / half, 0, .995f), 1 / Ex);
        return MH(py) * MathF.Pow(MathF.Sqrt(Math.Max(0, 1 - c * c)), Ey);
    }

    /// <summary>Punkt auf dem Rücken; die Höhe zeigt senkrecht aus der Wölbung heraus.</summary>
    static Func<Vector2, float, Vector3> OnTop => (q, h) =>
    {
        // nicht bis an die steile Kante, sonst sticht das Gehäuse durch die Taste
        float py = Math.Clamp(q.Y, 74, 670), mid = (ML(py) + MR(py)) / 2, half = (MR(py) - ML(py)) / 2;
        float px = Math.Clamp(q.X, mid - half * .94f, mid + half * .94f);
        Vector3 At(float x, float y) => MouseAt(x, y, MouseTop(x, y));
        var n = Vector3.Cross(At(px + 2, py) - At(px - 2, py), At(px, py + 2) - At(px, py - 2));
        n = Vector3.Normalize(n.Y < 0 ? -n : n);
        return At(px, py) + n * (h + .5f);
    };

    /// <summary>Linke Seitenwand: q = (Bildzeile, Höhe in mm), Höhe h nach außen.</summary>
    static Func<Vector2, float, Vector3> OnSide => (q, h) =>
    {
        float py = q.X, mid = (ML(py) + MR(py)) / 2, half = (MR(py) - ML(py)) / 2;
        float s = MathF.Pow(Math.Clamp(q.Y / MH(py), 0, .995f), 1 / Ey);
        float c = MathF.Pow(MathF.Sqrt(Math.Max(0, 1 - s * s)), Ex);
        return MouseAt(mid - half * c - h / Mm, py, q.Y);
    };

    public static Model3D Mouse() => Load("mouse.ghm", MathF.PI + .5f, .95f);

    static Model3D BuildMouse(bool logitech)
    {
        var m = new Model3D { Yaw = MathF.PI + .5f, Pitch = .95f };
        var matte = Rgb(36, 37, 41);
        var piano = Rgb(16, 17, 21);

        m.Use(matte, .2f);
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= 90; i++)
        {
            float py = 73 + 598f * (.5f - .5f * MathF.Cos(MathF.PI * i / 90));
            float mid = (ML(py) + MR(py)) / 2, half = (MR(py) - ML(py)) / 2, high = MH(py);
            // die Unterseite steigt zur Spitze hin an
            float low = Curve(py, (72, 6), (120, 0), (200, -3), (640, -3), (672, 1));
            var r = new List<Vector3>();
            for (int k = 0; k <= 48; k++)
            {
                float t = MathF.PI * k / 48;
                r.Add(MouseAt(mid - half * Se(MathF.Cos(t), Ex), py, Math.Max(low, high * MathF.Pow(MathF.Max(0, MathF.Sin(t)), Ey))));
            }
            r.Add(MouseAt(mid + half * .88f, py, low)); r.Add(MouseAt(mid - half * .88f, py, low));
            rings.Add(r.ToArray());
        }
        m.Loft(rings);

        // Daumenflügel: ausgestellte Auflage mit gerillter Gummierung
        float Out(float v) => Curve(v, (318, 376), (345, 353), (420, 330), (505, 322), (538, 340), (562, 390), (590, 428));
        float Rise(float v) => Curve(v, (318, 8), (360, 13), (420, 15), (470, 16), (540, 13), (590, 7));
        Vector3 Wing(float v, float t)    // t: 0 = an der Wand, 1 = Außenkante
        {
            float inner = ML(v) + 14, x = inner + (Math.Min(Out(v), ML(v)) - inner) * t;
            return MouseAt(x, v, -3 + (Rise(v) + 3) * (1 - MathF.Pow(t, 1.7f)) + 2.2f * (1 - t * t * t * t));
        }
        m.Use(Rgb(29, 30, 33), .14f);
        var wing = new List<Vector3[]>();
        for (int i = 0; i <= 40; i++)
        {
            float v = 320 + 268f * i / 40;
            var r = Enumerable.Range(0, 13).Select(k => Wing(v, k / 12f)).ToList();
            r.Add(MouseAt(Math.Min(Out(v), ML(v)) + 6, v, -4)); r.Add(MouseAt(ML(v) + 14, v, -4));
            wing.Add(r.ToArray());
        }
        m.Loft(wing);
        m.Use(Rgb(58, 61, 67), .3f);
        for (float v0 = 322; v0 < 540; v0 += 13)
        {
            float a = v0;
            m.Tube(t => Wing(Math.Min(585, a + 62 * t), .12f + .86f * t) + new Vector3(0, .25f, 0), 14, Vector3.UnitY, .4f, .4f, 1, 6);
        }

        void Top(int button, Color c, Vector2[] shape, float radius, float height = 1.1f, float gloss = .25f)
        {
            m.Use(c, gloss, button);
            m.Patch(shape, OnTop, height, radius, 3.5f, 6);
        }

        // G1 / G2 – die großen Haupttasten
        var main = Rgb(40, 41, 46);
        Top(0, main, Pts(458, 80, 499, 77, 499, 383, 450, 396, 398, 414, 412, 360, 438, 300, 443, 225, 446, 130), 9, .9f);
        Top(1, main, Pts(576, 77, 636, 82, 655, 108, 668, 170, 678, 250, 684, 328, 632, 352, 576, 381), 9, .9f);
        var mark = Rgb(120, 124, 132);
        if (logitech)
        {
            // G8 (vorn) und G7: schmale Klavierlack-Tasten auf der linken Schulter
            Top(9, piano, Pts(442, 118, 439, 214, 401, 238, 406, 190, 419, 148), 5, 1.8f, 1f);
            Top(10, piano, Pts(438, 222, 435, 296, 412, 350, 394, 352, 392, 300, 398, 249), 5, 1.8f, 1f);
            m.Use(mark, .2f, 9); m.Text(OnTop, "G8", new(420, 196), new(8, 0), new(0, -13), .5f, 2.2f);
            m.Use(mark, .2f, 10); m.Text(OnTop, "G7", new(414, 268), new(8, 0), new(0, -13), .5f, 2.2f);
        }

        // Mittelsteg mit Akku-Anzeige
        m.Use(Rgb(25, 26, 30), .45f);
        m.Patch(Pts(503, 74, 572, 74, 573, 396, 556, 412, 520, 412, 505, 396), OnTop, .5f, 10, 2, 8);
        m.Use(Rgb(17, 18, 21), .8f);
        m.Patch(Pts(505, 76, 570, 76, 569, 100, 506, 100), OnTop, .9f, 5, 2, 6);
        m.Use(Rgb(70, 235, 110), 0, -1, true);
        m.Stroke(OnTop, new(522, 139), new(546, 133), 1.6f, 1.2f);

        // Rad nach links / rechts, Pfeilmarken daneben
        Top(6, Rgb(52, 55, 62), Pts(508, 225, 517, 207, 517, 243), 3, 1.6f, .6f);
        Top(7, Rgb(52, 55, 62), Pts(566, 225, 557, 207, 557, 243), 3, 1.6f, .6f);
        m.Use(mark, .2f);
        m.Line(OnTop, Pts(490, 219, 482, 225, 490, 231), .45f, 1.6f);
        m.Line(OnTop, Pts(584, 219, 592, 225, 584, 231), .45f, 1.6f);

        // Mausrad in dunkler Mulde
        m.Use(Rgb(8, 9, 11), .1f);
        m.Patch(Pts(517, 168, 557, 168, 557, 284, 517, 284), OnTop, .8f, 16, 2, 6);
        Vector3 wc = MouseAt(537, 226, MouseTop(537, 226) - 6.5f);
        void Wheel(Color c, float gloss, int button, float x, float r, int around = 56)
        {
            m.Use(c, gloss, button);
            m.Loft(new[] { (-x, r - 2.2f), (-x * .72f, r), (-x * .3f, r - .7f), (x * .3f, r - .7f), (x * .72f, r), (x, r - 2.2f) }
                .Select(s => Ring(around, a => wc + new Vector3(s.Item1, s.Item2 * MathF.Sin(a), s.Item2 * MathF.Cos(a)))).ToList());
        }
        Wheel(Rgb(30, 31, 35), .45f, 2, 4.3f, 11.8f);
        for (int i = 0; i < 30; i++) // schräge Riffelung
        {
            float a = i * MathF.Tau / 30;
            m.Use(Rgb(66, 70, 77), .5f, 2);
            m.Tube(t => { float b = a + .12f * t; return wc + new Vector3(-2.9f + 5.8f * t, 11.3f * MathF.Sin(b), 11.3f * MathF.Cos(b)); }, 4, Vector3.UnitY, .32f, .32f, 1, 6);
        }

        // Radmodus (nur mechanisch) und G9
        if (logitech)
        {
            m.Use(Rgb(10, 11, 13), .3f);
            m.Patch(Pts(519, 293, 556, 293, 556, 386, 519, 386), OnTop, .8f, 7, 2, 6);
            var cap = Rgb(62, 66, 73);
            Top(-1, cap, Pts(523, 297, 551, 297, 551, 330, 523, 330), 5, 2.6f, .7f);
            Top(4, cap, Pts(523, 349, 551, 349, 551, 381, 523, 381), 5, 2.6f, .7f);
            m.Use(Rgb(175, 180, 190), .2f);
            var ring = Oval(537, 313, 8, 8, 14);
            for (int i = 0; i < 14; i += 2) m.Stroke(OnTop, ring[i], ring[i + 1], .5f, 3.2f, 2);
            m.Use(Rgb(175, 180, 190), .2f, 4);
            m.Text(OnTop, "G9", new(537, 365), new(8, 0), new(0, -13), .5f, 3.2f);
        }

        // G-Zeichen auf dem Handballen
        m.Use(Rgb(76, 79, 86), .3f);
        m.Line(OnTop, Pts(478, 435, 466, 426, 450, 426, 434, 438, 431, 456, 440, 470, 456, 476, 470, 470, 477, 458), 1.5f, .3f);
        m.Line(OnTop, Pts(458, 448, 481, 447, 479, 462), 1.5f, .3f);

        // Seite: Klavierlack-Feld, G4 hinten, G5 vorn, DPI-Shift darunter
        m.Use(piano, .45f);
        m.Patch(Pts(150, 7, 300, 12, 500, 13, 520, 25, 420, 27, 250, 23, 150, 14), OnSide, .4f, 8, 1.5f, 9);
        void Side(int button, Color c, Vector2[] shape, float radius, float height)
        {
            m.Use(c, .8f, button);
            m.Patch(shape, OnSide, height, radius, 3, 7);
        }
        var thumb = Rgb(42, 44, 50);
        // Umrisse als (Bildzeile, Höhe): kleine Bildzeile = vorn
        Side(5, thumb, Pts(266, 16.5f, 382, 17, 388, 23.5f, 278, 22.5f, 260, 19.5f), 4, 2.6f);
        Side(3, thumb, Pts(398, 17, 488, 16.5f, 500, 20, 486, 24, 400, 23.5f), 4, 2.6f);
        m.Use(mark, .2f, 5); m.Text(OnSide, "G5", new(322, 19.4f), new(11, 0), new(0, 3), .45f, 4.2f);
        m.Use(mark, .2f, 3); m.Text(OnSide, "G4", new(444, 20.3f), new(11, 0), new(0, 3.2f), .45f, 3);
        if (logitech)
        {
            Side(8, thumb, Pts(232, 10, 366, 11, 372, 15, 250, 14.5f), 3, 3.4f);
            Side(8, thumb, Pts(256, 3, 344, 3.5f, 362, 11, 248, 10.5f), 4, 5);
            m.Use(mark, .2f, 8);
            var dot = Oval(0, 0, 1, 1, 12).Select(q => new Vector2(308 + q.X * 10, 7.2f + q.Y * 2.1f)).ToArray();
            for (int i = 0; i < 12; i++) m.Stroke(OnSide, dot[i], dot[(i + 1) % 12], .4f, 5.6f, 2);
        }

        // Lichtleiste: läuft von der linken Flanke über den Rücken und gabelt sich
        var violet = Rgb(196, 70, 225); var blue = Rgb(70, 190, 255);
        Color Mix(float t) => Color.FromArgb((int)(violet.R + (blue.R - violet.R) * t), (int)(violet.G + (blue.G - violet.G) * t), (int)(violet.B + (blue.B - violet.B) * t));
        void Strip(Func<float, Vector3> path, float from, float to, float w0, float w1)
        {
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f, b = (i + 1) / 14f;
                m.Use(Mix(from + (to - from) * a), 0, -1, true);
                float w = w0 + (w1 - w0) * a;
                m.Tube(t => path(a + (b - a) * t), 6, Vector3.UnitY, w, w, 1, 8);
            }
        }
        Strip(t => OnSide(Spline(Pts(385, 26, 430, 27, 470, 27.8f), t), .5f), 0, .05f, .5f, 1.2f);
        var join = OnSide(new(470, 27.8f), .5f);
        var back = Pts(412, 512, 448, 544, 515, 566, 590, 560, 632, 532, 650, 494);
        Strip(t => t < .12f ? Vector3.Lerp(join, OnTop(back[0], .25f), t / .12f) + new Vector3(-1.2f, 1.2f, 0) * MathF.Sin(MathF.PI * t / .12f) : OnTop(Spline(back, (t - .12f) / .88f), .25f), .05f, 1, 1.25f, .6f);
        Strip(t => OnTop(Spline(Pts(628, 536, 610, 590, 596, 642), t), .25f), .95f, 1, .9f, .35f);
        return m;
    }

    /// <summary>Unbekannte Maus: schlichtes Gehäuse, daneben ein Feld je gemeldeter Taste.</summary>
    public static Model3D OtherMouse(int count)
    {
        var m = BuildMouse(false);
        m.Yaw = MathF.PI + .3f; m.Pitch = 1.2f;
        for (int i = 0; i < count; i++)
        {
            if (i is 0 or 1 or 2 or 3 or 5 or 6 or 7) continue;
            m.Use(Rgb(70, 76, 86), .5f, i);
            float x = -58 - (i % 2) * 17, z = 40 - i / 2 * 12;
            m.Patch(Box(0, 0, 14, 9), (q, h) => new Vector3(x + q.X, -12 + h, z + q.Y), 4, 3, 1.5f, 6);
        }
        return m;
    }

    // ---------- Aus Blender gebaute Modelle (blender\*.py) ----------

    static Model3D Load(string name, float yaw, float pitch)
    {
        using var r = new BinaryReader(typeof(Model3D).Assembly.GetManifestResourceStream(name));
        var m = new Model3D { Yaw = yaw, Pitch = pitch };
        r.ReadInt32();                                   // Kennung "GHM1"
        for (int i = r.ReadInt32(); i > 0; i--)
            m.Parts.Add(new Part(Color.FromArgb(r.ReadInt32()), r.ReadSingle(), r.ReadInt32(), r.ReadBoolean()));
        var normals = new Vector3[r.ReadInt32()];
        Vector3 Read() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        for (int i = 0; i < normals.Length; i++) { m.P.Add(Read()); normals[i] = Read(); }
        for (int i = r.ReadInt32(); i > 0; i--)
        {
            for (int k = 0; k < 3; k++) m.T.Add(r.ReadInt32());
            m.Of.Add(r.ReadUInt16());
        }
        m._normals = normals;
        return m;
    }

    public static Model3D Headset() => Load("headset.ghm", -2.304f, .1745f);

    public static Model3D Wheel() => Load("wheel.ghm", .28f, .16f);
}
