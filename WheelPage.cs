namespace GHubLogicals;

sealed partial class MainForm
{
    readonly System.Windows.Forms.Timer _wheel = new() { Interval = 100 };
    Txt _wheelState, _wheelLive;
    G29.Mode _wheelMode;

    void BuildWheel(Surface p)
    {
        _wheelState = new Txt { Bounds = new Rectangle(30, 78, 630, 44) };
        var native = Flat("In den G29-Modus umschalten", new Rectangle(30, 126, 300, 34));
        native.Click += (_, _) => { G29.SwitchToNative(); };
        p.Controls.Add(_wheelState); p.Controls.Add(native);
        p.Controls.Add(Caption("Lenkwinkel", 28, 176));
        Slider(p, 28, 202, 40, 900, _s.WheelRange, "°", v => { _s.WheelRange = v; _s.Save(); G29.SetRange(v); });
        p.Controls.Add(Caption("Rückstellkraft zur Mitte (0 = aus)", 28, 248));
        Slider(p, 28, 274, 0, 100, _s.WheelCenter, " %", v => { _s.WheelCenter = v; _s.Save(); G29.SetCenter(v); });
        p.Controls.Add(Caption("Drehzahl-Lämpchen testen", 28, 322));
        for (int i = 0; i <= 5; i++)
        {
            int n = i;
            var b = Flat(i == 0 ? "Aus" : i.ToString(), new Rectangle(30 + i * 74, 350, 66, 30));
            b.Click += (_, _) => G29.SetLeds((1 << n) - 1);
            p.Controls.Add(b);
        }
        p.Controls.Add(Caption("Live-Eingaben", 28, 396));
        _wheelLive = new Txt { ForeColor = Dim, Bounds = new Rectangle(30, 424, 630, 100) };
        p.Controls.Add(_wheelLive);
        p.Controls.Add(Note("Noch nicht am Lenkrad erprobt. Force Feedback in Spielen braucht Logitechs Treiber; ohne G HUB kann er fehlen.", 30, 536, 630, 50));
        _wheel.Tick += (_, _) => { if (p.Visible && Visible) _wheelLive.Text = G29.Read(); };
        _wheel.Start();
    }

    void PollWheel()
    {
        var m = Offscreen ? G29.Mode.Missing : G29.Detect();
        if (m != _wheelMode && m == G29.Mode.Native) { G29.SetRange(_s.WheelRange); G29.SetCenter(_s.WheelCenter); }
        _wheelMode = m;
        _wheelState.Text = m switch
        {
            G29.Mode.Native => "G29 verbunden.",
            G29.Mode.Compat => "Lenkrad im Kompatibilitätsmodus: bitte umschalten.",
            G29.Mode.Ps4 => "Lenkrad steht auf PS4: den Schalter am Lenkrad auf PS3 stellen.",
            _ => "Kein G29 angeschlossen. Schalter am Lenkrad auf PS3, dann USB einstecken."
        };
    }
}
