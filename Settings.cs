using System.Text.Json;

namespace GHubLogicals;

sealed class Zone
{
    public int Effect { get; set; } = 0;
    public string Color { get; set; } = "#00B6FF";
    public int Brightness { get; set; } = 100;
    public int PeriodMs { get; set; } = 4000;
}

sealed class Settings
{
    // Neutrale Startwerte für neue Nutzer; gespeicherte Einstellungen bleiben unberührt
    public int[] Eq { get; set; } = { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
    public string EqPreset { get; set; } = "Flach";
    public int Sidetone { get; set; } = 50;
    public Zone Logo { get; set; } = new();
    public Zone Strips { get; set; } = new();
    public string[] GKeys { get; set; } = { GKeyActions.PlayPause, GKeyActions.Next, GKeyActions.MicMute };
    public string[] GKeyPrograms { get; set; } = { "", "", "" };
    // Headset G1–G3 (GKeys/GKeyPrograms oben stammen aus alten Versionen und werden übernommen)
    public Binding[] GKeyBindings { get; set; }
    // Lenkrad: 32 Tasten und 4 Richtungen des Steuerkreuzes
    public const int WheelInputs = 36;
    public Binding[] WheelButtons { get; set; }
    public int LowBatteryPercent { get; set; } = 15;
    public bool LockWanted { get; set; }

    // Maus
    public bool MouseControl { get; set; }
    public Binding[] Buttons { get; set; } = DefaultButtons();
    public Binding[] ShiftButtons { get; set; } = Enumerable.Range(0, Mouse.ButtonCount).Select(_ => new Binding()).ToArray();
    public int[] DpiLevels { get; set; } = { 800, 1600 };
    public int DpiIndex { get; set; } = 0;
    public int DpiShift { get; set; } = 400;
    public int RateMs { get; set; } = 1;
    public bool MouseLight { get; set; } = false;
    public string MouseColor { get; set; } = "#00E664";

    // Jede Maus (auch andere Hersteller): Mitte, Daumen hinten, Daumen vorn, Rad links, Rad rechts
    public bool UniversalMouse { get; set; }
    public Binding[] UniversalButtons { get; set; } = Enumerable.Range(0, 5).Select(_ => new Binding()).ToArray();

    // Profile (je Programm automatisch umschaltbar)
    public List<Profile> Profiles { get; set; } = new();
    public bool ProfileAuto { get; set; } = true;
    public Profile BaseProfile { get; set; } // Stand vor dem automatischen Umschalten
    public string ActiveProfile { get; set; } = "";

    // Programm
    public string UpdateMode { get; set; } = "auto"; // auto, notify, off
    public int UpdateHours { get; set; } = 6;
    public bool CloseToTray { get; set; } = true;
    public bool Rain { get; set; } = true;              // bewegter Hintergrund
    public string Design { get; set; } = "matrix";
    public string AccentColor { get; set; } = "#00E664";

    // Lenkrad G29
    public int WheelRange { get; set; } = 900;
    public int WheelCenter { get; set; } = 30;

    static Binding[] DefaultButtons() => Enumerable.Range(0, Mouse.ButtonCount).Select(_ => new Binding { Type = BindTypes.Default }).ToArray();

    static string File_ => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GHubLogicals", "einstellungen.json");

    public static string Folder => Path.GetDirectoryName(File_);

    public static Settings Load() => Read(File_) ?? new Settings().Complete();

    /// <summary>Liest eine Einstellungsdatei; null = fehlt oder unbrauchbar.</summary>
    public static Settings Read(string file)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(file));
            if (s?.Eq?.Length != 10 || s.GKeys?.Length != 3 || s.GKeyPrograms?.Length != 3 || s.Buttons == null || s.ShiftButtons == null || !(s.DpiLevels?.Length > 0)) return null;
            s.Buttons = Pad(s.Buttons, Mouse.ButtonCount); // ältere Dateien hatten 11 Tasten
            s.ShiftButtons = Pad(s.ShiftButtons, Mouse.ButtonCount);
            s.UniversalButtons = Pad(s.UniversalButtons ?? Array.Empty<Binding>(), 5);
            s.Profiles ??= new();
            if (s.EqPreset == "Kopie von Ausgeglichen 1") s.EqPreset = "Ausgeglichen"; // alter Name der Vorlage
            return s.Complete();
        }
        catch { return null; }
    }

    /// <summary>Fehlende Belegungen ergänzen (auch aus älteren Einstellungen).</summary>
    public Settings Complete()
    {
        GKeyBindings = Pad(GKeyBindings ?? GKeys.Select((a, i) => FromAction(a, GKeyPrograms[i])).ToArray(), 3);
        WheelButtons = Pad(WheelButtons ?? Array.Empty<Binding>(), WheelInputs);
        return this;
    }

    static Binding FromAction(string action, string program)
    {
        int media = Array.IndexOf(new[] { GKeyActions.PlayPause, GKeyActions.Next, GKeyActions.Prev }, action);
        if (media >= 0) return new Binding { Type = BindTypes.Media, Value = BindTypes.MediaValues[media] };
        if (BindTypes.FunctionValues.Contains(action)) return new Binding { Type = BindTypes.Function, Value = action };
        return action == GKeyActions.Program ? new Binding { Type = BindTypes.Program, Value = program } : new Binding();
    }

    static Binding[] Pad(Binding[] a, int n) => Enumerable.Range(0, n).Select(i => i < a.Length && a[i] != null ? a[i] : new Binding()).ToArray();

    public void Save() => Write(File_);

    public void Write(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
        System.IO.File.WriteAllText(file, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

sealed class Profile
{
    public string Name { get; set; } = "";
    public string Program { get; set; } = ""; // Prozessname ohne .exe
    public int[] Eq { get; set; }
    public string EqPreset { get; set; }
    public Binding[] Buttons { get; set; }
    public Binding[] ShiftButtons { get; set; }
    public int[] DpiLevels { get; set; }
    public int DpiIndex { get; set; }
    public bool MouseLight { get; set; }
    public string MouseColor { get; set; }

    static T Copy<T>(T v) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v));

    public static Profile Capture(Settings s, string name) => new()
    {
        Name = name, Eq = Copy(s.Eq), EqPreset = s.EqPreset, Buttons = Copy(s.Buttons), ShiftButtons = Copy(s.ShiftButtons),
        DpiLevels = Copy(s.DpiLevels), DpiIndex = s.DpiIndex, MouseLight = s.MouseLight, MouseColor = s.MouseColor
    };

    public void Apply(Settings s)
    {
        s.Eq = Copy(Eq); s.EqPreset = EqPreset; s.Buttons = Copy(Buttons); s.ShiftButtons = Copy(ShiftButtons);
        s.DpiLevels = Copy(DpiLevels); s.DpiIndex = DpiIndex; s.MouseLight = MouseLight; s.MouseColor = MouseColor;
    }
}

static class GKeyActions
{
    public const string None = "Keine", PlayPause = "Wiedergabe/Pause", Next = "Nächster Titel", Prev = "Vorheriger Titel",
        MicMute = "Mikrofon stumm", SoundMute = "Ton stumm", EqNext = "Nächste EQ-Vorlage", Light = "Licht an/aus", Program = "Programm starten";
    public static readonly string[] All = { None, PlayPause, Next, Prev, MicMute, SoundMute, EqNext, Light, Program };
}

static class Presets
{
    public static readonly (string Name, int[] Gains)[] All =
    {
        ("Ausgeglichen",  new[] { 2, 1, 0, 1, 1, 0, 1, 1, 2, 2 }),
        ("Flach",        new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
        ("Bass-Boost",   new[] { 4, 3, 2, 1, 1, 0, 0, 0, 0, 0 }),
        ("FPS",          new[] { 0, 0, -1, -1, 4, 5, 3, 3, 2, 0 }),
        ("MOBA",         new[] { 0, -2, -2, 0, 4, 2, 4, 8, 4, 0 }),
        ("Kino",         new[] { 3, 3, 2, 1, 1, 2, 1, 0, 0, 0 }),
        ("Kommunikation",new[] { 0, -1, -1, 2, 4, 4, 4, 4, 2, 1 }),
    };
}
