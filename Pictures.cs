using System.Drawing.Drawing2D;

namespace GHubLogicals;

/// <summary>Gerätebilder: eingebettet, sonst aus dem Ordner „bilder“, sonst selbst gezeichnet.
/// Herstellerfotos gehören nicht in das öffentliche Repository – deshalb die Zeichnungen.</summary>
static class Pictures
{
    static readonly string[] Names = { "g29", "headset", "mouse", "mouse_side", "mouse_top" };
    public static string Folder => Path.Combine(Settings.Folder, "bilder");

    /// <summary>Gibt es ein eingebettetes oder selbst abgelegtes Foto?</summary>
    public static bool Has(string name) => File.Exists(Path.Combine(Folder, name + ".png")) || typeof(Pictures).Assembly.GetManifestResourceInfo(name + ".png") != null;

    public static Image Load(string name)
    {
        var file = Path.Combine(Folder, name + ".png");
        try { if (File.Exists(file)) return Image.FromStream(new MemoryStream(File.ReadAllBytes(file))); }
        catch { }
        var res = typeof(Pictures).Assembly.GetManifestResourceStream(name + ".png");
        return res != null ? Image.FromStream(res) : Draw(name);
    }

    /// <summary>Eingebettete Bilder ablegen, damit sie ein Update aus dem öffentlichen Release überstehen.</summary>
    public static void Export()
    {
        foreach (var n in Names)
        {
            using var res = typeof(Pictures).Assembly.GetManifestResourceStream(n + ".png");
            if (res == null) continue;
            Directory.CreateDirectory(Folder);
            using var f = File.Create(Path.Combine(Folder, n + ".png"));
            res.CopyTo(f);
        }
    }

    static Image Draw(string name)
    {
        bool mouse = name.StartsWith("mouse");
        var bmp = new Bitmap(mouse ? 804 : 640, mouse ? 660 : 640);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var body = new SolidBrush(Color.FromArgb(22, 30, 27));
        using var dark = new SolidBrush(Color.FromArgb(10, 14, 12));
        using var edge = new Pen(Color.FromArgb(0, 150, 90), 4) { LineJoin = LineJoin.Round };
        using var thin = new Pen(Color.FromArgb(60, 90, 75), 3);
        void Shape(GraphicsPath p) { g.FillPath(body, p); g.DrawPath(edge, p); p.Dispose(); }
        if (mouse)
        {
            float w = bmp.Width, h = bmp.Height;
            var p = new GraphicsPath();
            p.AddClosedCurve(new PointF[] { new(w*.55f, h*.04f), new(w*.93f, h*.18f), new(w*.91f, h*.66f), new(w*.64f, h*.97f), new(w*.36f, h*.90f), new(w*.12f, h*.74f), new(w*.27f, h*.34f) }, .45f);
            Shape(p);
            g.DrawBezier(thin, w*.73f, h*.11f, w*.74f, h*.3f, w*.72f, h*.5f, w*.64f, h*.62f);
            g.FillEllipse(dark, w*.71f, h*.18f, w*.09f, h*.14f); g.DrawEllipse(thin, w*.71f, h*.18f, w*.09f, h*.14f);
        }
        else if (name == "headset")
        {
            g.DrawArc(edge, 130, 80, 380, 420, 180, 180);
            g.DrawArc(thin, 165, 118, 310, 350, 180, 180);
            foreach (var x in new[] { 90, 430 }) Shape(Round(new Rectangle(x, 270, 120, 230), 55));
            g.DrawBezier(edge, 150, 470, 170, 560, 240, 590, 320, 560);
            g.FillEllipse(dark, 305, 540, 46, 34); g.DrawEllipse(edge, 305, 540, 46, 34);
        }
        else
        {
            g.DrawEllipse(edge, 110, 90, 420, 420);
            g.DrawEllipse(thin, 160, 140, 320, 320);
            Shape(Round(new Rectangle(250, 250, 140, 100), 30));
            foreach (var a in new[] { 0f, 180f, 90f })
            {
                var r = a * MathF.PI / 180;
                g.DrawLine(edge, 320 + MathF.Cos(r) * 70, 300 + MathF.Sin(r) * 50, 320 + MathF.Cos(r) * 160, 300 + MathF.Sin(r) * 160);
            }
            Shape(Round(new Rectangle(230, 500, 180, 80), 20));
        }
        return bmp;
    }

    static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
