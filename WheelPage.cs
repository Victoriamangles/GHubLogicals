namespace GHubLogicals;

sealed partial class MainForm
{
    readonly System.Windows.Forms.Timer _wheel = new() { Interval = 100 }, _wheelKeys = new() { Interval = 15 };
    Txt _wheelState, _wheelLive;
    G29.Mode _wheelMode;
    long _wheelMask;

    // Nummern wie Windows sie im PS3-Modus meldet (0 = Taste 1), 32–35 = Steuerkreuz; zugleich die Taste im 3D-Modell
    static readonly (int Input, string Name, string Label)[] WheelSpots =
    {
        (32, "Steuerkreuz hoch", null), (33, "Steuerkreuz rechts", null), (34, "Steuerkreuz runter", null), (35, "Steuerkreuz links", null),
        (3, "Dreieck", null), (2, "Kreis", null), (0, "Kreuz", null), (1, "Quadrat", null),
        (5, "Schaltwippe links", null), (4, "Schaltwippe rechts", null), (7, "L2", null), (6, "R2", null), (11, "L3", null), (10, "R3", null),
        (19, "Plus", null), (20, "Minus", null), (23, "Enter (Drehrad drücken)", null), (21, "Drehrad nach rechts", null), (22, "Drehrad nach links", null),
        (8, "Share", null), (9, "Options", null), (24, "PS-Taste", null),
        (12, "Schalthebel Gang 1", "1"), (13, "Schalthebel Gang 2", "2"), (14, "Schalthebel Gang 3", "3"),
        (15, "Schalthebel Gang 4", "4"), (16, "Schalthebel Gang 5", "5"), (17, "Schalthebel Gang 6", "6"), (18, "Schalthebel Rückwärts", "R"),
    };

    void BuildWheel(Surface p)
    {
        _wheelState = new Txt { ForeColor = Dim, TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true, Bounds = new Rectangle(250, 24, 400, 28) };
        var swap = Flat("Lenkrad-Einstellungen", new Rectangle(660, 22, 216, 32));
        var view = new DeviceView(Model3D.Wheel()) { Bounds = new Rectangle(14, 62, 862, 378) };
        foreach (var w in WheelSpots) view.Spots.Add(new Spot { Key = w.Name, Label = w.Label, Part = w.Input });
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
                "Taste anklicken (oder am Lenkrad drücken und auf den Umriss achten), Art wählen, Aktion anklicken.");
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
            // Nur abfragen, wenn etwas belegt ist oder die Seite offen ist
            bool shown = Visible && p.Visible;
            if (!shown && _wheelMask == 0 && _s.WheelButtons.All(b => b.Type == BindTypes.None)) return;
            long mask = G29.Buttons(), changed = mask ^ _wheelMask;
            if (changed == 0) return;
            _wheelMask = mask;
            for (int i = 0; i < Settings.WheelInputs; i++)
                if ((changed & (1L << i)) != 0) _engine.WheelInput(i, (mask & (1L << i)) != 0);
            for (int i = 0; i < WheelSpots.Length; i++) view.Spots[i].Lit = (mask & (1L << WheelSpots[i].Input)) != 0;
            view.Redraw();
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
