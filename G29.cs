using System.Runtime.InteropServices;

namespace GHubLogicals;

/// <summary>Logitech G29: Befehle wie im freien Linux-Treiber „lg4ff“ (noch nicht am Gerät erprobt).</summary>
static class G29
{
    public enum Mode { Missing, Native, Compat, Ps4 }

    static HidDevice Find(string pid) =>
        Hid.Devices().FirstOrDefault(d => d.Path.Contains("pid_" + pid, StringComparison.OrdinalIgnoreCase) && d.OutputLength >= 8);

    public static Mode Detect() =>
        Find("c24f") != null ? Mode.Native : Find("c294") != null ? Mode.Compat : Find("c260") != null ? Mode.Ps4 : Mode.Missing;

    static bool Send(string pid, params byte[] cmd)
    {
        var d = Find(pid);
        if (d == null) return false;
        var h = Hid.CreateFile(d.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (h.IsInvalid) return false;
        try
        {
            using var fs = new FileStream(h, FileAccess.ReadWrite, 0, true);
            var buf = new byte[d.OutputLength];
            Array.Copy(cmd, 0, buf, 1, cmd.Length);
            return fs.WriteAsync(buf, 0, buf.Length).Wait(1000);
        }
        catch { return false; }
    }

    /// <summary>Aus dem Kompatibilitätsmodus in den vollen G29-Modus (das Lenkrad meldet sich neu an).</summary>
    public static bool SwitchToNative() => Send("c294", 0xf8, 0x0a) && Send("c294", 0xf8, 0x09, 0x05, 0x01, 0x01);

    public static bool SetRange(int degrees)
    {
        int r = Math.Clamp(degrees, 40, 900);
        return Send("c24f", 0xf8, 0x81, (byte)r, (byte)(r >> 8));
    }

    public static bool SetCenter(int percent)
    {
        if (percent <= 0) return Send("c24f", 0xf5);
        long m = Math.Clamp(percent, 0, 100) * 0xFFFFL / 100, a, b;
        if (m <= 0xAAAA) { a = 0x0c * m; b = 0x80 * m; }
        else { a = 0x0c * 0xAAAA + 0x06 * (m - 0xAAAA); b = 0x80 * 0xAAAA + 0xff * (m - 0xAAAA); }
        byte k = (byte)((a >> 1) / 0xAAAA);
        return Send("c24f", 0xfe, 0x0d, k, k, (byte)(b / 0xAAAA)) && Send("c24f", 0x14);
    }

    /// <summary>Die fünf Drehzahl-Lämpchen (Bit 0–4).</summary>
    public static bool SetLeds(int mask) => Send("c24f", 0xf8, 0x12, (byte)(mask & 0x1F));

    [StructLayout(LayoutKind.Sequential)]
    struct JOYINFOEX { public int Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, R1, R2; }
    [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JOYINFOEX info);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int joyGetDevCapsW(IntPtr id, byte[] caps, int size);

    static int _joy = -1;
    static DateTime _scan;

    /// <summary>Gedrückte Tasten: Bit 0–31 Tasten, 32–35 Steuerkreuz hoch/rechts/runter/links. 0, wenn kein Lenkrad da ist.</summary>
    public static long Buttons()
    {
        var i = new JOYINFOEX { Size = Marshal.SizeOf<JOYINFOEX>(), Flags = 0xFF };
        if (_joy < 0 || joyGetPosEx(_joy, ref i) != 0)
        {
            _joy = -1;
            // Die Suche ist teuer, deshalb nur alle zwei Sekunden
            if (DateTime.UtcNow < _scan) return 0;
            _scan = DateTime.UtcNow.AddSeconds(2);
            var caps = new byte[728];
            for (int id = 0; id < 16 && _joy < 0; id++)
                if (joyGetDevCapsW(id, caps, caps.Length) == 0 && BitConverter.ToUInt16(caps, 0) == 0x046D && joyGetPosEx(id, ref i) == 0) _joy = id;
            if (_joy < 0) return 0;
        }
        long mask = (uint)i.Buttons;
        if (i.Pov != 0xFFFF && i.Pov >= 0)
            for (int d = 0; d < 4; d++)
                if (Math.Abs((i.Pov - d * 9000 + 54000) % 36000 - 18000) < 6000) mask |= 1L << (32 + d);
        return mask;
    }

    /// <summary>Live-Werte über Windows.</summary>
    public static string Read()
    {
        var caps = new byte[728];
        for (int id = 0; id < 16; id++)
        {
            if (joyGetDevCapsW(id, caps, caps.Length) != 0 || BitConverter.ToUInt16(caps, 0) != 0x046D) continue;
            var i = new JOYINFOEX { Size = Marshal.SizeOf<JOYINFOEX>(), Flags = 0xFF };
            if (joyGetPosEx(id, ref i) != 0) continue;
            var pressed = string.Join(" ", Enumerable.Range(0, 32).Where(b => (i.Buttons & (1 << b)) != 0).Select(b => b + 1));
            return $"Lenkung {i.X}\nAchse 2: {i.Y}   Achse 3: {i.Z}   Achse 4: {i.R}\nSteuerkreuz: {(i.Pov == 0xFFFF ? "–" : i.Pov / 100 + "°")}\nTasten: {pressed}";
        }
        return "Keine Live-Werte.";
    }
}
