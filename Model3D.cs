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

    // ---------- Maus G502 X Plus (Umrisse in Bildpunkten der Draufsicht, 376 × 543) ----------

    const float Mm = .243f, Mx = 212, My = 272;
    static float ML(float y) => Curve(y, (0, 150), (8, 105), (30, 72), (80, 58), (150, 47), (220, 50), (300, 64), (370, 58), (430, 55), (480, 70), (520, 112), (542, 180));
    static float MR(float y) => Curve(y, (0, 250), (8, 305), (30, 338), (80, 357), (150, 372), (220, 374), (300, 364), (370, 354), (430, 345), (480, 322), (520, 285), (542, 215));
    static float MH(float y) => Curve(y, (0, 13), (40, 21), (110, 30), (200, 37), (300, 41), (380, 38), (450, 30), (505, 19), (542, 8));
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
        float py = Math.Clamp(q.Y, 3, 539), mid = (ML(py) + MR(py)) / 2, half = (MR(py) - ML(py)) / 2;
        float px = Math.Clamp(q.X, mid - half * .9f, mid + half * .9f);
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

    public static Model3D Mouse() => BuildMouse(true);

    static Model3D BuildMouse(bool logitech)
    {
        var m = new Model3D { Yaw = MathF.PI + .55f, Pitch = 1.0f };

        m.Use(Rgb(38, 40, 45), .25f);
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= 80; i++)
        {
            float py = 1 + 540f * (.5f - .5f * MathF.Cos(MathF.PI * i / 80));
            float mid = (ML(py) + MR(py)) / 2, half = (MR(py) - ML(py)) / 2, high = MH(py);
            var r = new List<Vector3>();
            for (int k = 0; k <= 48; k++)
            {
                float t = MathF.PI * k / 48;
                r.Add(MouseAt(mid - half * Se(MathF.Cos(t), Ex), py, high * MathF.Pow(MathF.Max(0, MathF.Sin(t)), Ey)));
            }
            r.Add(MouseAt(mid + half * .9f, py, -3)); r.Add(MouseAt(mid - half * .9f, py, -3));
            rings.Add(r.ToArray());
        }
        m.Loft(rings);

        // Daumenauflage
        m.Use(Rgb(30, 32, 36), .12f);
        m.Patch(Pts(70, 262, 40, 278, 8, 335, 2, 420, 12, 478, 52, 505, 100, 500, 84, 400, 92, 300),
            (q, h) => MouseAt(q.X, q.Y, h + 2 + Math.Max(0, q.X - 30) * .03f), 5, 26, 3, 3);

        void Top(int button, int shade, Vector2[] shape, float radius, float height = 1.1f, float gloss = .5f)
        {
            m.Use(Rgb(shade, shade + 3, shade + 9), gloss, button);
            m.Patch(shape, OnTop, height, radius, 4.5f, 5);
        }

        if (logitech)
        {
            // G1 / G2 – die großen Haupttasten
            Top(0, 50, Pts(110, 24, 150, 9, 187, 6, 187, 318, 150, 312, 118, 292, 104, 262, 101, 200, 107, 100), 14);
            Top(1, 50, Pts(264, 6, 312, 14, 338, 32, 357, 90, 368, 180, 366, 300, 330, 318, 264, 334), 14);
            // G8 (vorn) und G7 auf der linken Schulter
            Top(9, 66, Pts(76, 62, 103, 40, 100, 118, 96, 147, 58, 157, 61, 108), 9, 1.5f);
            Top(10, 66, Pts(57, 165, 95, 155, 96, 205, 101, 244, 78, 252, 56, 226, 52, 195), 9, 1.5f);
        }
        else
        {
            Top(0, 50, Pts(110, 24, 150, 9, 187, 6, 187, 318, 118, 292, 101, 200, 107, 100), 14);
            Top(1, 50, Pts(264, 6, 312, 14, 357, 90, 368, 180, 366, 300, 264, 334), 14);
        }

        // Mittelsteg
        m.Use(Rgb(27, 29, 33), .65f);
        m.Patch(Pts(192, 8, 260, 8, 259, 328, 225, 336, 194, 326), OnTop, .5f, 10, 2, 8);

        // Rad nach links / rechts
        Top(6, 72, Pts(193, 166, 206, 148, 206, 186), 4, 2.2f);
        Top(7, 72, Pts(258, 166, 245, 148, 245, 186), 4, 2.2f);

        // Mausrad
        float wy = MouseTop(225, 165) - 6;
        Vector3 wc = MouseAt(225.5f, 165, wy);
        void Wheel(Color c, float gloss, int button, float x, float r, int around = 56)
        {
            m.Use(c, gloss, button);
            m.Loft(new[] { (-x, r - 1.8f), (-x * .75f, r), (x * .75f, r), (x, r - 1.8f) }
                .Select(s => Ring(around, a => wc + new Vector3(s.Item1, s.Item2 * MathF.Sin(a), s.Item2 * MathF.Cos(a)))).ToList());
        }
        Wheel(Rgb(20, 21, 23), .15f, 2, 4.6f, 11.6f);
        for (int i = 0; i < 26; i++) // Riffelung
        {
            float a = i * MathF.Tau / 26;
            m.Use(Rgb(62, 66, 72), .4f, 2);
            var o = wc + new Vector3(0, MathF.Sin(a), MathF.Cos(a)) * 11.6f;
            m.Tube(t => o + new Vector3(-3.4f + 6.8f * t, 0, 0), 3, Vector3.UnitY, .45f, .45f, 1, 8);
        }

        // Radmodus (nur mechanisch) und G9
        if (logitech)
        {
            Top(-1, 92, Oval(218, 247, 13, 15), 4, 1.4f, .7f);
            Top(4, 92, Pts(206, 282, 231, 281, 229, 310, 208, 311), 6, 1.5f, .7f);
        }

        // Daumentasten: G4 hinten, G5 vorn, DPI-Shift als Flügel davor
        void Side(int button, Vector2[] shape, float radius, float height)
        {
            m.Use(Rgb(84, 90, 100), .6f, button);
            m.Patch(shape, OnSide, height, radius, 4, 7);
        }
        // Umrisse als (Bildzeile, Höhe): kleine Bildzeile = vorn
        Side(3, Pts(250, 13, 312, 15, 326, 20, 318, 27, 254, 26), 5, 2.2f);
        Side(5, Pts(178, 14, 240, 13, 243, 26, 192, 27, 172, 21), 5, 2.2f);
        if (logitech) Side(8, Pts(102, 5, 166, 7, 172, 14, 158, 20, 112, 17), 5, 4f);

        // Lichtleiste hinten
        m.Use(Color.White, 0, -1, true);
        foreach (var path in new[] { Pts(84, 350, 100, 388, 135, 428, 200, 460, 270, 468, 318, 446, 338, 418), Pts(270, 468, 284, 492, 290, 504) })
            m.Tube(t => OnTop(Spline(path, t), .15f), 90, Vector3.UnitY, .75f, .75f, 1, 8);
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

    // ---------- Headset G935 (x: linke Hörmuschel = +x, Blickrichtung des Trägers = +z) ----------

    public static Model3D Headset()
    {
        var m = new Model3D { Yaw = -2.12f, Pitch = .12f };

        // Bügel
        Vector3 Band(float t, float r, float x) { float a = MathF.PI * t; return new Vector3(MathF.Cos(a) * x, 14 + MathF.Sin(a) * r, -4); }
        m.Use(Rgb(36, 38, 43), .55f);
        m.Tube(t => Band(.06f + .88f * t, 100, 88), 60, Vector3.UnitZ, 17, 5.5f, .45f);
        m.Use(Rgb(22, 23, 26), .08f);
        m.Tube(t => Band(.2f + .6f * t, 90, 80), 44, Vector3.UnitZ, 14, 5.5f, .7f);
        m.Use(Color.White, 0, -1, true);
        m.Tube(t => Band(.3f + .4f * t, 106, 93), 30, Vector3.UnitZ, .9f, .9f, 1, 8);

        foreach (int side in new[] { 1, -1 })
        {
            float s = side;
            // Gabel zwischen Bügel und Muschel
            m.Use(Rgb(52, 55, 62), .6f);
            m.Tube(t => new Vector3(s * (86 + 9 * MathF.Sin(t * MathF.PI * .7f)), 36 - 44 * t, -5), 20, Vector3.UnitZ, 9, 4, .5f);

            // Muschel: Querschnitte von innen nach außen, leicht nach oben gezogen
            Vector3[] Cup(float x, float ry, float rz, float exp = .72f) => Ring(64, a =>
            {
                float c = Se(MathF.Cos(a), exp), n = Se(MathF.Sin(a), exp);
                return new Vector3(s * x, -40 + ry * n, rz * c * (1 - .1f * n) - 4 - 6 * n);
            });
            m.Use(Rgb(33, 35, 40), .55f);
            m.Loft(new[] { Cup(78, 48, 35), Cup(84, 55, 41), Cup(96, 56, 42), Cup(104, 52, 38), Cup(108, 44, 31), Cup(110, 30, 20) });
            // Außenplatte mit Kante
            m.Use(Rgb(46, 49, 56), .8f);
            m.Patch(Pts(-22, 34, 6, 40, 20, 8, 12, -34, -6, -38, -24, -4),
                (q, h) => new Vector3(s * (109.6f + h), -40 + q.Y, q.X - 2), 2.4f, 9, 2.5f, 7);
            // Lichtstreifen am vorderen und hinteren Rand
            m.Use(Color.White, 0, -1, true);
            m.Tube(t => { float a = -1.05f + 2.1f * t; return new Vector3(s * 104.6f, -40 + 47 * MathF.Sin(a), 33 * MathF.Cos(a) - 2 - 6 * MathF.Sin(a)); }, 36, Vector3.UnitX, 1.3f, 1.3f, 1, 10);
            // G-Zeichen
            m.Tube(t => { float a = .5f + 5.2f * t; return new Vector3(s * 112.6f, -62 + 6 * MathF.Sin(a), -1 + 6 * MathF.Cos(a)); }, 30, Vector3.UnitX, .9f, .9f, 1, 8);

            // Polster
            m.Use(Rgb(24, 25, 28), .06f);
            var pad = new List<Vector3[]>();
            for (int i = 0; i <= 64; i++)
            {
                float a = i * MathF.Tau / 64, c = Se(MathF.Cos(a), .75f), n = Se(MathF.Sin(a), .75f);
                var centre = new Vector3(s * 68, -40 + 42 * n, 28 * c - 4 - 4 * n);
                var outward = Vector3.Normalize(new Vector3(0, n, c));
                pad.Add(Ring(18, b => centre + outward * (12 * MathF.Cos(b)) + Vector3.UnitX * (s * 11 * MathF.Sin(b))));
            }
            m.Loft(pad, true, false);
            m.Use(Rgb(16, 17, 20), .02f);
            m.Loft(new[] { Cup(72, 34, 22), Cup(79, 40, 28) });
        }

        // Tastenleiste hinten an der linken Muschel
        var up = Vector3.Normalize(new Vector3(0, 1, .06f));
        var across = Vector3.Normalize(new Vector3(.82f, 0, .57f));   // zeigt nach außen-vorn
        var origin = new Vector3(94, -40, -41);
        var right = -across;
        var face = Plane(origin, right, up);
        var outN = Vector3.Normalize(Vector3.Cross(right, up));
        if (outN.Z > 0) face = Plane(origin, across, up);
        m.Use(Rgb(26, 28, 32), .4f);
        m.Patch(Pts(-12, -44, 12, -44, 13, 36, -11, 40), (q, h) => face(q, h - 2.5f), 5, 9, 3, 6);
        void Key(int button, Vector2[] shape, float radius)
        {
            m.Use(Rgb(82, 88, 98), .65f, button);
            m.Patch(shape, (q, h) => face(q, h + 2.2f), 3.2f, radius, 1.8f, 5);
        }
        Key(0, Pts(-8, -30, 8, -28, 8, -13, -8, -15), 4);    // G1 unten
        Key(1, Pts(-8, -10, 8, -8, 8, 7, -8, 5), 4);         // G2 Mitte
        Key(2, Pts(-8, 10, 8, 12, 8, 26, -8, 24), 4);        // G3 oben
        m.Use(Rgb(40, 44, 50), .5f);
        m.Patch(Box(-4, 29, 8, 6), (q, h) => face(q, h + 2.2f), 2.4f, 2.5f, 1.2f, 5);   // Ein/Aus
        m.Use(Rgb(58, 62, 70), .5f);
        m.Patch(Oval(0, -37, 4, 6), (q, h) => face(q, h + 2), 3, 1, 1.5f, 4);           // Lautstärkerad

        // Mikrofonarm (links vorn)
        Vector3 Mic(float t)
        {
            Vector3 a = new(100, -68, 20), b = new(108, -100, 68), c = new(62, -92, 92);
            return Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t);
        }
        m.Use(Rgb(28, 30, 34), .5f);
        m.Tube(Mic, 40, Vector3.UnitY, 3.4f, 3.4f, 1, 14);
        m.Use(Rgb(20, 21, 24), .15f);
        m.Tube(t => Mic(.9f + .1f * t) + new Vector3(-12, 0, 5) * t, 12, Vector3.UnitY, 7, 7, .8f, 20);
        return m;
    }

    // ---------- Lenkrad G29 (Umrisse in Bildpunkten des Vorderbilds, Mitte 250/232) ----------

    static Func<Vector2, float, Vector3> Face(float z) => (q, h) => new Vector3((q.X - 250) * .68f, (232 - q.Y) * .68f, z + h);

    public static Model3D Wheel()
    {
        var m = new Model3D { Yaw = .28f, Pitch = .16f };
        const float Rim = 140, Thick = 17;

        // Kranz mit blauer Mittenmarke
        void Arc(Color c, float gloss, float from, float to, int steps, float w, float r = Rim, float z = 0)
        {
            m.Use(c, gloss);
            m.Tube(t => { float a = from + (to - from) * t; return new Vector3(r * MathF.Cos(a), r * MathF.Sin(a), z); }, steps, Vector3.UnitZ, w, w, .9f, 28);
        }
        const float Half = MathF.PI / 2, Mark = .055f;
        Arc(Rgb(30, 31, 34), .22f, Half + Mark, Half + MathF.Tau - Mark, 150, Thick);
        Arc(Rgb(0, 150, 214), .5f, Half - Mark, Half + Mark, 6, Thick + .2f);
        Arc(Rgb(74, 78, 86), .2f, 0, MathF.Tau, 150, .9f, Rim - Thick + 1, Thick * .55f);

        void Plate(Color c, float gloss, float z, float height, float radius, Vector2[] shape, int button = -1)
        {
            m.Use(c, gloss, button);
            m.Patch(shape, Face(z), height, radius, 3, 14, true);
        }

        // Metallspeichen und Nabe
        var metal = Rgb(112, 116, 124);
        Plate(metal, .8f, -8, 8, 14, Pts(55, 215, 120, 196, 180, 160, 320, 160, 380, 196, 445, 215, 440, 275, 385, 290, 345, 330, 330, 372, 300, 445, 268, 445, 262, 385, 238, 385, 232, 445, 200, 445, 170, 372, 155, 330, 115, 290, 60, 275));
        Plate(Rgb(34, 35, 39), .35f, 0, 9, 16, Pts(118, 168, 190, 150, 310, 150, 382, 168, 392, 232, 342, 252, 318, 282, 182, 282, 158, 252, 108, 232));
        Plate(Rgb(24, 25, 28), .6f, 9, 8, 40, Oval(250, 232, 56, 56, 40));
        Plate(Rgb(70, 74, 82), .7f, 17, 2, 4, Oval(250, 232, 30, 30));
        for (int i = 0; i < 6; i++)
            Plate(Rgb(150, 154, 162), .9f, 17, 1.6f, 1, Oval(250 + 43 * MathF.Cos(i * MathF.PI / 3), 232 + 43 * MathF.Sin(i * MathF.PI / 3), 4, 4, 10));

        var key = Rgb(46, 49, 55);
        void Key(int input, Vector2[] shape, Color? c = null, float z = 9, float height = 5) => Plate(c ?? key, .65f, z, height, 5, shape, input);

        // Steuerkreuz
        Plate(Rgb(22, 23, 26), .3f, 9, 2, 6, Oval(154, 192, 25, 25));
        Key(32, Pts(148, 171, 160, 171, 160, 186, 154, 191, 148, 186));
        Key(33, Pts(175, 186, 175, 198, 160, 198, 155, 192, 160, 186));
        Key(34, Pts(160, 213, 148, 213, 148, 198, 154, 193, 160, 198));
        Key(35, Pts(133, 198, 133, 186, 148, 186, 153, 192, 148, 198));
        // Aktionstasten
        Plate(Rgb(22, 23, 26), .3f, 9, 2, 6, Oval(346, 192, 33, 33));
        Key(3, Oval(345.5f, 175, 9, 9)); Key(2, Oval(364, 192, 9, 9));
        Key(0, Oval(345.5f, 210.5f, 9, 9)); Key(1, Oval(328, 194.5f, 9, 9));
        // Schaltwippen hinter den Speichen
        var paddle = Rgb(156, 160, 170);
        Key(5, Pts(106, 140, 134, 134, 138, 150, 122, 196, 112, 226, 92, 234, 74, 228, 68, 196, 84, 162), paddle, -30, 8);
        Key(4, Pts(394, 140, 366, 134, 362, 150, 378, 196, 388, 226, 408, 234, 426, 228, 432, 196, 416, 162), paddle, -30, 8);
        var blue = Rgb(0, 138, 200);
        Key(7, Pts(156, 242, 172, 238, 174, 258, 158, 260), blue, 0, 8);
        Key(6, Pts(328, 238, 344, 242, 342, 260, 326, 258), blue, 0, 8);
        Key(11, Pts(121, 275, 143, 275, 147, 290, 127, 296), blue, 0, 8);
        Key(10, Pts(357, 275, 379, 275, 373, 296, 353, 290), blue, 0, 8);
        // Plus / Minus
        Key(19, Pts(161, 312, 163, 300, 174, 292, 190, 292, 201, 300, 203, 312), null, 2, 9);
        Key(20, Pts(161, 315, 203, 315, 201, 326, 190, 335, 174, 335, 163, 326), null, 2, 9);
        // Drehrad: zwei Ringhälften und Druckknopf
        var red = Rgb(196, 36, 34);
        Vector2[] Dial(int side) => Enumerable.Range(0, 20).Select(n =>
        {
            float r = n < 10 ? 34 : 20, a = (-84 + (n < 10 ? n : 19 - n) * 168f / 9) * MathF.PI / 180;
            return new Vector2(317 + side * r * MathF.Cos(a), 312 + r * MathF.Sin(a));
        }).ToArray();
        Plate(Rgb(30, 31, 34), .4f, 0, 6, 8, Oval(317, 312, 37, 37, 36));
        Key(21, Dial(1), red, 6, 7); Key(22, Dial(-1), red, 6, 7);
        Key(23, Oval(317, 312, 17, 17), Rgb(120, 124, 132), 6, 10);
        // Share, Options, PS
        Plate(Rgb(22, 23, 26), .3f, 0, 5, 5, Box(234, 290, 34, 82));
        Key(8, Box(240, 320, 22, 12), null, 5, 4); Key(9, Box(240, 336, 22, 12), null, 5, 4); Key(24, Oval(251, 360, 10, 8), null, 5, 4);

        // Lenksäule und Fuß
        m.Use(Rgb(28, 29, 33), .3f);
        m.Tube(t => new Vector3(0, -t * 26, -16 - 70 * t), 14, Vector3.UnitX, 42, 40, .6f);
        m.Use(Rgb(22, 23, 26), .2f);
        m.Tube(t => new Vector3(-108 + 216 * t, -122, -78), 8, Vector3.UnitY, 30, 34, .35f);

        // Schalthebel „Driving Force Shifter“ daneben
        Plate(Rgb(30, 32, 36), .4f, -20, 16, 16, Box(520, 108, 160, 300));
        Plate(Rgb(20, 21, 24), .2f, -4, 4, 20, Oval(600, 146, 24, 24));
        for (int n = 0; n < 7; n++)
        {
            float x = 535 + n % 2 * 70, y = 185 + n / 2 * 52;
            Key(12 + n, Box(x, y, 60, 40), Rgb(70, 75, 84), -4, 8);
        }
        return m;
    }
}
