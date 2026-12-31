using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHubLogicals;

/// <summary>Belegung einer Taste (Maus, Headset oder Lenkrad).</summary>
sealed class Binding
{
    public string Type { get; set; } = BindTypes.None;
    public string Value { get; set; } = "";
    public string Mode { get; set; } = BindTypes.Hold;
    public List<string> Steps { get; set; } = new();
    public int Gap { get; set; } = 50;

    public override string ToString() => Type switch
    {
        BindTypes.None => "Keine Aktion",
        BindTypes.Default => "Standard",
        BindTypes.Macro => $"Makro ({Mode}): {string.Join(" ", Steps)}",
        BindTypes.GShift => "G-Shift (zweite Ebene, solange gehalten)",
        _ => $"{Type}: {Value}"
    };
}

static class BindTypes
{
    public const string None = "Keine", Default = "Standard", Mouse = "Maus", Key = "Tastenkombination", Macro = "Makro", Text = "Text tippen",
        Media = "Medien", Dpi = "DPI", Program = "Programm/Webseite", GShift = "G-Shift",
        Function = "Funktion";
    public static readonly string[] All = { None, Default, Mouse, Key, Macro, Text, Media, Dpi, Program, GShift };
    public const string Once = "einmal", Hold = "wiederholen solange gehalten", Toggle = "an/aus umschalten";
    public static readonly string[] Modes = { Once, Hold, Toggle };
    public static readonly string[] MouseValues = { "Linksklick", "Rechtsklick", "Mittelklick", "Zurück", "Vor", "Doppelklick", "Scrollen hoch", "Scrollen runter", "Scrollen links", "Scrollen rechts" };
    public static readonly string[] MediaValues = { "Wiedergabe/Pause", "Nächster Titel", "Vorheriger Titel", "Stopp", "Lauter", "Leiser", "Ton stumm", "Mikrofon stumm" };
    public static readonly string[] DpiValues = { "DPI hoch", "DPI runter", "DPI durchschalten", "DPI-Shift (solange gehalten)" };
    public static readonly string[] FunctionValues = { GKeyActions.MicMute, GKeyActions.SoundMute, GKeyActions.EqNext, GKeyActions.Light };
}

/// <summary>Tastatur- und Mauseingaben an Windows senden (Scancodes, damit auch Spiele sie annehmen).</summary>
static class Input
{
    [StructLayout(LayoutKind.Sequential)] struct MI { public int Dx, Dy, Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct KI { public ushort Vk, Scan; public int Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MI Mouse; [FieldOffset(0)] public KI Key; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public int Type; public U U; }
    [DllImport("user32.dll")] static extern int SendInput(int n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern int MapVirtualKey(int code, int type);

    static void Send(INPUT i) => SendInput(1, new[] { i }, Marshal.SizeOf<INPUT>());

    public static void Key(Keys k, bool down)
    {
        int vk = (int)(k & Keys.KeyCode), sc = MapVirtualKey(vk, 4), flags = down ? 0 : 2;
        bool ext = (sc & 0xFF00) != 0 || k is Keys.Insert or Keys.Delete or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown
            or Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.RControlKey or Keys.RMenu or Keys.Divide;
        bool media = vk >= 0xA6 && vk <= 0xB7;
        if (ext || media) flags |= 1;
        if (sc != 0 && !media) flags |= 8;
        Send(new INPUT { Type = 1, U = new U { Key = new KI { Vk = (ushort)((flags & 8) != 0 ? 0 : vk), Scan = (ushort)(sc & 0xFF), Flags = flags } } });
    }

    public static void Text(string s)
    {
        foreach (var c in s)
        {
            if (c == '\n') { Key(Keys.Return, true); Key(Keys.Return, false); continue; }
            Send(new INPUT { Type = 1, U = new U { Key = new KI { Scan = c, Flags = 4 } } });
            Send(new INPUT { Type = 1, U = new U { Key = new KI { Scan = c, Flags = 6 } } });
        }
    }

    /// <summary>1 links, 2 rechts, 3 Mitte, 4 zurück, 5 vor.</summary>
    public static void Button(int b, bool down)
    {
        var (flags, data) = b switch
        {
            1 => (down ? 0x02 : 0x04, 0), 2 => (down ? 0x08 : 0x10, 0), 3 => (down ? 0x20 : 0x40, 0),
            4 => (down ? 0x80 : 0x100, 1), _ => (down ? 0x80 : 0x100, 2)
        };
        Send(new INPUT { Type = 0, U = new U { Mouse = new MI { Flags = flags, Data = data } } });
    }

    public static void Wheel(int delta, bool horizontal) =>
        Send(new INPUT { Type = 0, U = new U { Mouse = new MI { Flags = horizontal ? 0x1000 : 0x800, Data = delta } } });

    static readonly Dictionary<string, Keys> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Strg"] = Keys.LControlKey, ["Umschalt"] = Keys.LShiftKey, ["Alt"] = Keys.LMenu, ["AltGr"] = Keys.RMenu, ["Win"] = Keys.LWin,
        ["Enter"] = Keys.Return, ["Leertaste"] = Keys.Space, ["Esc"] = Keys.Escape, ["Entf"] = Keys.Delete, ["Einfg"] = Keys.Insert,
        ["Pos1"] = Keys.Home, ["Ende"] = Keys.End, ["BildAuf"] = Keys.PageUp, ["BildAb"] = Keys.PageDown, ["Rücktaste"] = Keys.Back,
        ["Hoch"] = Keys.Up, ["Runter"] = Keys.Down, ["Links"] = Keys.Left, ["Rechts"] = Keys.Right, ["Tab"] = Keys.Tab,
    };

    public static string Name(Keys k)
    {
        k = k switch { Keys.ControlKey => Keys.LControlKey, Keys.ShiftKey => Keys.LShiftKey, Keys.Menu => Keys.LMenu, _ => k };
        var hit = Names.FirstOrDefault(x => x.Value == k);
        if (hit.Key != null) return hit.Key;
        return k is >= Keys.D0 and <= Keys.D9 ? ((int)(k - Keys.D0)).ToString() : k.ToString();
    }

    public static Keys? Parse(string s)
    {
        s = s.Trim();
        if (Names.TryGetValue(s, out var k)) return k;
        if (s.Length == 1 && char.IsDigit(s[0])) return Keys.D0 + (s[0] - '0');
        return !int.TryParse(s, out _) && Enum.TryParse(s, true, out Keys r) ? r : null;
    }
}

/// <summary>Führt die Belegungen aus. Alles läuft in einem eigenen Thread, die Maus-Meldungen werden nie aufgehalten.</summary>
sealed class MouseEngine
{
    readonly Settings _s;
    readonly Mouse _m;
    readonly BlockingCollection<(int, bool)> _queue = new();
    // Nummern: 0–15 Logitech-Maus, danach jede Maus, Headset (G1–G3) und Lenkrad
    const int HeadsetBase = Mouse.ButtonCount + 5, WheelBase = HeadsetBase + 3;
    readonly Binding[] _active = new Binding[WheelBase + Settings.WheelInputs];
    readonly Dictionary<int, CancellationTokenSource> _running = new();
    bool _shift;
    public event Action<int, bool> Pressed;
    public event Action<string> Info;
    public Action<string> Function;

    public MouseEngine(Settings s, Mouse m)
    {
        _s = s; _m = m;
        m.Button += (i, down) => _queue.Add((i, down));
        new Thread(() => { foreach (var (i, down) in _queue.GetConsumingEnumerable()) { try { Handle(i, down); } catch (Exception e) { Debug.WriteLine(e); } } }) { IsBackground = true }.Start();
    }

    /// <summary>Tabelle für die Maus: diese Tasten meldet sie selbst an Windows (0 = nur an dieses Programm).</summary>
    public byte[] Map()
    {
        var map = new byte[16];
        map[0] = 1; // Linksklick bleibt immer in der Maus
        for (int i = 1; i < _m.Count; i++)
        {
            // Reine Maustaste ohne G-Shift-Belegung übernimmt die Maus selbst (ohne Verzögerung)
            var b = _s.Buttons[i];
            bool shiftUsed = _s.Buttons.Any(x => x.Type == BindTypes.GShift) && _s.ShiftButtons[i].Type != BindTypes.None;
            if (b.Type == BindTypes.Default && (!shiftUsed || i >= 5)) { map[i] = (byte)(i + 1); continue; }
            if (b.Type != BindTypes.Mouse || shiftUsed) continue;
            int n = Array.IndexOf(BindTypes.MouseValues, b.Value);
            if (n >= 0 && n < 5) map[i] = (byte)(n + 1);
        }
        return map;
    }

    void Handle(int i, bool down)
    {
        bool mouse = i < Mouse.ButtonCount;
        if (mouse) Pressed?.Invoke(i, down);
        if (i == 0) return;
        if (down)
        {
            var b = !mouse ? Other(i)
                : _shift && _s.ShiftButtons[i].Type != BindTypes.None ? _s.ShiftButtons[i] : _s.Buttons[i];
            if (mouse && Map()[i] != 0 && b == _s.Buttons[i]) return;
            _active[i] = b;
            Down(i, b);
        }
        else if (_active[i] is { } b)
        {
            _active[i] = null;
            Up(i, b);
        }
    }

    /// <summary>Taste von irgendeiner Maus (über den Windows-Haken).</summary>
    public void Universal(int slot, bool down) => _queue.Add((Mouse.ButtonCount + slot, down));
    public void HeadsetKey(int key, bool down) => _queue.Add((HeadsetBase + key, down));
    public void WheelInput(int input, bool down) => _queue.Add((WheelBase + input, down));

    Binding Other(int i) => i < HeadsetBase ? _s.UniversalButtons[i - Mouse.ButtonCount]
        : i < WheelBase ? _s.GKeyBindings[i - HeadsetBase] : _s.WheelButtons[i - WheelBase];

    /// <summary>Gehaltene Tasten und laufende Makros beenden: nur die der Maus oder wirklich alle.</summary>
    public void StopAll(bool everything = false)
    {
        int end = everything ? _active.Length : HeadsetBase;
        for (int i = 0; i < end; i++) if (_active[i] is { } b) { _active[i] = null; Up(i, b); }
        foreach (var id in _running.Keys.Where(id => id < end).ToArray()) { _running[id].Cancel(); _running.Remove(id); }
        _shift = false;
    }

    static List<Keys> Combo(string v) => v.Split('+').Select(Input.Parse).Where(k => k != null).Select(k => k.Value).ToList();

    void Down(int i, Binding b)
    {
        switch (b.Type)
        {
            case BindTypes.GShift: _shift = true; break;
            case BindTypes.Default when i < 5: MouseDown(BindTypes.MouseValues[i]); break; // Maus meldet sie wegen G-Shift nur an uns
            case BindTypes.Mouse: MouseDown(b.Value); break;
            case BindTypes.Key: foreach (var k in Combo(b.Value)) Input.Key(k, true); break;
            case BindTypes.Text: Input.Text(b.Value); break;
            case BindTypes.Media: Media(b.Value); break;
            case BindTypes.Dpi: Dpi(b.Value); break;
            case BindTypes.Function: Function?.Invoke(b.Value); break;
            case BindTypes.Program:
                // Über den Explorer, damit nichts mit Administratorrechten startet
                if (b.Value.Length > 0) Process.Start("explorer.exe", "\"" + b.Value + "\"");
                break;
            case BindTypes.Macro: Macro(i, b); break;
        }
    }

    void Up(int i, Binding b)
    {
        switch (b.Type)
        {
            case BindTypes.GShift: _shift = false; break;
            case BindTypes.Default when i < 5: MouseUp(BindTypes.MouseValues[i]); break;
            case BindTypes.Mouse: MouseUp(b.Value); break;
            case BindTypes.Key: foreach (var k in Enumerable.Reverse(Combo(b.Value))) Input.Key(k, false); break;
            case BindTypes.Dpi: if (b.Value == BindTypes.DpiValues[3]) ApplyDpi(); break;
            case BindTypes.Macro:
                if (b.Mode == BindTypes.Hold && _running.Remove(i, out var c)) c.Cancel();
                break;
        }
    }

    static void MouseDown(string v)
    {
        switch (Array.IndexOf(BindTypes.MouseValues, v))
        {
            case int n and >= 0 and < 5: Input.Button(n + 1, true); break;
            case 5: for (int c = 0; c < 2; c++) { Input.Button(1, true); Input.Button(1, false); } break;
            case 6: Input.Wheel(120, false); break;
            case 7: Input.Wheel(-120, false); break;
            case 8: Input.Wheel(-120, true); break;
            case 9: Input.Wheel(120, true); break;
        }
    }

    static void MouseUp(string v)
    {
        if (Array.IndexOf(BindTypes.MouseValues, v) is int n and >= 0 and < 5) Input.Button(n + 1, false);
    }

    void Media(string v)
    {
        Keys? k = Array.IndexOf(BindTypes.MediaValues, v) switch
        {
            0 => Keys.MediaPlayPause, 1 => Keys.MediaNextTrack, 2 => Keys.MediaPreviousTrack, 3 => Keys.MediaStop,
            4 => Keys.VolumeUp, 5 => Keys.VolumeDown, 6 => Keys.VolumeMute, _ => null
        };
        if (k == null) { Function?.Invoke(GKeyActions.MicMute); return; }
        Input.Key(k.Value, true); Input.Key(k.Value, false);
    }

    public void ApplyDpi() => _m.SetDpi(_s.DpiLevels[Math.Clamp(_s.DpiIndex, 0, _s.DpiLevels.Length - 1)]);

    void Dpi(string v)
    {
        int n = Array.IndexOf(BindTypes.DpiValues, v), count = _s.DpiLevels.Length;
        if (n == 3) { _m.SetDpi(_s.DpiShift); return; }
        _s.DpiIndex = n switch { 0 => Math.Min(_s.DpiIndex + 1, count - 1), 1 => Math.Max(_s.DpiIndex - 1, 0), _ => (_s.DpiIndex + 1) % count };
        _s.DpiIndex = Math.Clamp(_s.DpiIndex, 0, count - 1);
        ApplyDpi(); _s.Save();
        Info?.Invoke($"{_s.DpiLevels[_s.DpiIndex]} DPI");
    }

    void Macro(int i, Binding b)
    {
        if (_running.Remove(i, out var old)) { old.Cancel(); if (b.Mode == BindTypes.Toggle) return; }
        var c = new CancellationTokenSource();
        _running[i] = c;
        new Thread(() => Play(b, c.Token)) { IsBackground = true }.Start();
    }

    static void Play(Binding b, CancellationToken stop)
    {
        var heldKeys = new HashSet<Keys>();
        var heldButtons = new HashSet<int>();
        try
        {
            do
            {
                foreach (var raw in b.Steps)
                {
                    var step = raw.Trim();
                    if (step.EndsWith("ms") && int.TryParse(step[..^2], out int ms)) { if (stop.WaitHandle.WaitOne(Math.Clamp(ms, 0, 60000))) break; continue; }
                    if (step.Length < 2 || (step[0] != '+' && step[0] != '-')) continue;
                    bool down = step[0] == '+';
                    var name = step[1..];
                    if (name.StartsWith("Maus", StringComparison.OrdinalIgnoreCase) && int.TryParse(name[4..], out int btn) && btn is >= 1 and <= 5)
                    {
                        Input.Button(btn, down);
                        if (down) heldButtons.Add(btn); else heldButtons.Remove(btn);
                    }
                    else if (Input.Parse(name) is Keys k)
                    {
                        Input.Key(k, down);
                        if (down) heldKeys.Add(k); else heldKeys.Remove(k);
                    }
                }
            }
            while (b.Mode != BindTypes.Once && !stop.WaitHandle.WaitOne(Math.Clamp(b.Gap, 5, 60000)));
        }
        finally
        {
            // nie eine Taste hängen lassen
            foreach (var k in heldKeys) Input.Key(k, false);
            foreach (var n in heldButtons) Input.Button(n, false);
        }
    }
}
