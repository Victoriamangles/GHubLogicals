namespace GHubLogicals;

sealed partial class MainForm
{
    readonly System.Windows.Forms.Timer _wheel = new() { Interval = 100 }, _wheelKeys = new() { Interval = 15 };
    Txt _wheelState, _wheelLive;
    G29.Mode _wheelMode;
    long _wheelMask;

    // Tasten auf dem Lenkrad-Foto (500 × 500)
    static PointF[] Wp(params float[] xy) => Spot.Px(500, 500, xy);
    static PointF[] Wo(float x, float y, float rx, float ry) => Spot.Oval(500, 500, x, y, rx, ry);

    /// <summary>Halber Ring um das Drehrad (side: 1 = rechte Hälfte, -1 = linke).</summary>
    static PointF[] Dial(int side) => Wp(Enumerable.Range(0, 18).SelectMany(n =>
    {
        float r = n < 9 ? 33 : 20, a = (-80 + (n < 9 ? n : 17 - n) * 20) * MathF.PI / 180;
        return new[] { 317 + side * r * MathF.Cos(a), 312 + r * MathF.Sin(a) };
    }).ToArray());

    /// <summary>Feld für den Schalthebel, der nicht auf dem Foto ist.</summary>
    static PointF[] Gear(int n)
    {
        float x = 1.08f + n % 2 * .19f, y = .22f + n / 2 * .15f;
        return new PointF[] { new(x, y), new(x + .17f, y), new(x + .17f, y + .12f), new(x, y + .12f) };
    }

    // Schaltwippen: je ein Teil über der Speiche und einer darunter neben L3/R3
    static readonly PointF[][] PaddleLeft =
    {
        Spot.Smooth(.016f, Wp(119,140, 126,141.5f, 131,144, 133.5f,148, 132.5f,152.5f, 128,162, 122,175.5f, 118,181, 115.5f,187, 113.5f,200, 111,211, 111,216,
            102,216, 91,218, 82,217, 74,214.5f, 76,206, 80,194, 86,181, 93,168, 101,156, 109,146, 114,141.5f)),
        Spot.Smooth(.016f, Wp(121,286, 123.5f,290, 121.5f,296, 120,303, 117,310, 111,316, 103,321, 95,325.5f, 90,326.5f, 86,325, 83.5f,321, 80,312, 76,301,
            83,297, 90,294.5f, 98,293, 108,286.5f)),
    };
    static readonly PointF[][] PaddleRight =
    {
        Spot.Smooth(.016f, Wp(377,139.5f, 370,141, 365.5f,144, 363.5f,148, 364.5f,151.5f, 370,163, 375.5f,175, 381,181, 383.5f,187, 386,200, 389,211, 389,215,
            398,215.5f, 407,217, 414,218, 424.5f,215, 423.5f,208, 419,196, 412,181, 404,167, 395,154, 386,144, 381.5f,140)),
        Spot.Smooth(.016f, Wp(380,286, 376.5f,290, 378.5f,295, 379,301, 382,308, 387,314, 395,320, 404,325, 409,326.5f, 413,325, 416,320, 420,310, 424,299,
            418,297, 409,294, 401,292, 392,286.5f)),
    };

    // Nummern wie Windows sie im PS3-Modus meldet (0 = Taste 1), 32–35 = Steuerkreuz; zugleich die Taste im Ersatzmodell
    static readonly (int Input, string Name, string Label, PointF[] Poly)[] WheelSpots =
    {
        (32, "Steuerkreuz hoch", null, Wo(154, 180, 8, 9)), (33, "Steuerkreuz rechts", null, Wo(166, 192, 9, 8)),
        (34, "Steuerkreuz runter", null, Wo(154, 204, 8, 9)), (35, "Steuerkreuz links", null, Wo(142, 192, 9, 8)),
        (3, "Dreieck", null, Wo(345.5f, 175, 8.5f, 8.5f)), (2, "Kreis", null, Wo(364, 192, 8.5f, 8.5f)),
        (0, "Kreuz", null, Wo(345.5f, 210.5f, 8.5f, 8.5f)), (1, "Quadrat", null, Wo(328, 194.5f, 8.5f, 8.5f)),
        (5, "Schaltwippe links", null, PaddleLeft[0]),
        (4, "Schaltwippe rechts", null, PaddleRight[0]),
        (7, "L2", null, Wp(157,242, 168,237, 172,240, 172,257, 158,258)), (6, "R2", null, Wp(328,238, 340,242, 342,258, 328,257)),
        (11, "L3", null, Wp(122,277, 142,277, 146,289, 128,294)), (10, "R3", null, Wp(358,277, 378,277, 372,294, 354,289)),
        (19, "Plus", null, Wp(162,305, 166,297, 174,292, 190,292, 198,297, 202,305, 201,312, 163,312)),
        (20, "Minus", null, Wp(163,314, 201,314, 202,321, 198,329, 190,334, 174,334, 166,329, 162,321)),
        (23, "Enter (Drehrad drücken)", null, Wo(317, 312, 18, 18)),
        (21, "Drehrad nach rechts", null, Dial(1)), (22, "Drehrad nach links", null, Dial(-1)),
        (8, "Share", null, Wp(241,320, 261,320, 261,332, 241,332)), (9, "Options", null, Wp(241,335, 261,335, 261,348, 241,348)),
        (24, "PS-Taste", null, Wp(241,351, 261,351, 261,366, 241,366)),
        (12, "Schalthebel Gang 1", "1", Gear(0)), (13, "Schalthebel Gang 2", "2", Gear(1)), (14, "Schalthebel Gang 3", "3", Gear(2)),
        (15, "Schalthebel Gang 4", "4", Gear(3)), (16, "Schalthebel Gang 5", "5", Gear(4)), (17, "Schalthebel Gang 6", "6", Gear(5)),
        (18, "Schalthebel Rückwärts", "R", Gear(6)),
    };

    void BuildWheel(Surface p)
    {
        _wheelState = new Txt { ForeColor = Dim, TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true, Bounds = new Rectangle(250, 24, 400, 28) };
        var swap = Flat("Lenkrad-Einstellungen", new Rectangle(660, 22, 216, 32));
        var view = new DeviceView("g29", Model3D.Wheel) { Bounds = new Rectangle(14, 62, 862, 378) };
        foreach (var w in WheelSpots) view.Spots.Add(new Spot { Key = w.Name, Label = w.Label, Part = w.Input, Polys = w.Input == 5 ? PaddleLeft : w.Input == 4 ? PaddleRight : new[] { w.Poly } });
        var panel = new AssignPanel { Bounds = new Rectangle(14, 446, 862, 262) };
        var setup = new Surface { Bounds = new Rectangle(100, 90, 690, 560), Visible = false };
        setup.Cards.Add(new Rectangle(14, 0, 662, 540));
        p.Controls.AddRange(new Control[] { _wheelState, swap, setup, view, panel });
        swap.Click += (_, _) =>
        {
            setup.Visible = !setup.Visible;
            view.Visible = panel.Visible = !setup.Visible;
            swap.Text = setup.Visible ? "Tasten belegen" : "Lenkrad-Einstellungen";
            swap.Invalidate();
        };

        var native = Flat("In den G29-Modus umschalten", new Rectangle(30, 16, 300, 34));
        native.Click += (_, _) => G29.SwitchToNative();
        setup.Controls.Add(native);
        setup.Controls.Add(Caption("Lenkwinkel", 28, 66));
        Slider(setup, 28, 92, 40, 900, _s.WheelRange, "°", v => { _s.WheelRange = v; _s.Save(); G29.SetRange(v); });
        setup.Controls.Add(Caption("Rückstellkraft zur Mitte (0 = aus)", 28, 138));
        Slider(setup, 28, 164, 0, 100, _s.WheelCenter, " %", v => { _s.WheelCenter = v; _s.Save(); G29.SetCenter(v); });
        setup.Controls.Add(Caption("Drehzahl-Lämpchen testen", 28, 212));
        for (int i = 0; i <= 5; i++)
        {
            int n = i;
            var b = Flat(i == 0 ? "Aus" : i.ToString(), new Rectangle(30 + i * 74, 240, 66, 30));
            b.Click += (_, _) => G29.SetLeds((1 << n) - 1);
            setup.Controls.Add(b);
        }
        setup.Controls.Add(Caption("Live-Eingaben", 28, 286));
        _wheelLive = new Txt { ForeColor = Dim, Bounds = new Rectangle(30, 314, 630, 110) };
        setup.Controls.Add(_wheelLive);
        setup.Controls.Add(Note("Noch nicht am Lenkrad erprobt. Spiele sehen die Lenkrad-Tasten weiterhin; die Belegung kommt zusätzlich. Force Feedback braucht Logitechs Treiber.", 30, 440, 630, 80));

        int key = 0;
        void Show()
        {
            for (int i = 0; i < WheelSpots.Length; i++)
            {
                view.Spots[i].Text = _s.WheelButtons[WheelSpots[i].Input].ToString();
                view.Spots[i].Selected = i == key;
            }
            panel.Show(WheelSpots[key].Name, _s.WheelButtons[WheelSpots[key].Input], DeviceCats,
                "Taste am Lenkrad anklicken, Art wählen, Aktion anklicken. Gespeichert wird sofort.");
            view.Redraw();
        }
        view.SpotClicked += i => { key = i; Show(); };
        panel.Changed += () => { _engine.StopAll(true); _s.Save(); Show(); };
        _refresh.Add(Show);
        Show();

        _wheel.Tick += (_, _) => { if (setup.Visible && p.Visible && Visible) _wheelLive.Text = G29.Read(); };
        _wheel.Start();
        _wheelKeys.Tick += (_, _) =>
        {
            // Nur abfragen, wenn etwas belegt ist
            if (_wheelMask == 0 && _s.WheelButtons.All(b => b.Type == BindTypes.None)) return;
            long mask = G29.Buttons(), changed = mask ^ _wheelMask;
            if (changed == 0) return;
            _wheelMask = mask;
            for (int i = 0; i < Settings.WheelInputs; i++)
                if ((changed & (1L << i)) != 0) _engine.WheelInput(i, (mask & (1L << i)) != 0);
        };
        if (!Offscreen) _wheelKeys.Start();
    }

    void PollWheel()
    {
        var m = Offscreen ? G29.Mode.Missing : G29.Detect();
        if (m != _wheelMode && m == G29.Mode.Native) { G29.SetRange(_s.WheelRange); G29.SetCenter(_s.WheelCenter); }
        _wheelMode = m;
        _wheelState.Text = m switch
        {
            G29.Mode.Native => "G29 verbunden",
            G29.Mode.Compat => "Kompatibilitätsmodus: bitte umschalten",
            G29.Mode.Ps4 => "Auf PS4 gestellt: Schalter auf PS3",
            _ => "Kein G29 angeschlossen"
        };
    }
}
