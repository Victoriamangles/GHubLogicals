using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GHubLogicals;

/// <summary>HID++ 2.0 Zugriff auf das G935/G933 (046D:0A87), Herstellerschnittstelle 0xFF43.</summary>
sealed class Headset : IDisposable
{
    const byte SwId = 0xA;
    FileStream _fs;
    readonly object _callLock = new();
    readonly AutoResetEvent _answered = new(false);
    volatile byte _waitIdx, _waitFn;
    volatile byte[] _answer;
    byte _iBattery, _iSidetone, _iEq, _iLed, _iGkey;
    int _lastKeys;

    public event Action<int, bool> GKey; // 0 = G1, gedrückt oder losgelassen
    public bool IsOpen => _fs != null;
    public string LastError { get; private set; } = "";

    public bool Open()
    {
        Close();
        var dev = Hid.Devices().FirstOrDefault(d => d.UsagePage == 0xFF43 && d.OutputLength == 20 && d.Path.Contains("pid_0a87", StringComparison.OrdinalIgnoreCase));
        if (dev == null) { LastError = "Headset-Empfänger nicht gefunden"; return false; }
        var h = Hid.CreateFile(dev.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (h.IsInvalid) { LastError = "Zugriff verweigert (Fehler " + Marshal.GetLastWin32Error() + ")"; return false; }
        _fs = new FileStream(h, FileAccess.ReadWrite, 0, true);
        new Thread(() => ReadLoop(_fs)) { IsBackground = true }.Start();

        _iBattery = FeatureIndex(0x1F20);
        _iSidetone = FeatureIndex(0x8300);
        _iEq = FeatureIndex(0x8310);
        _iLed = FeatureIndex(0x8070);
        _iGkey = FeatureIndex(0x8010);
        if (_iBattery == 0) { LastError = "Headset antwortet nicht"; Close(); return false; }
        return true;
    }

    public void Close()
    {
        var f = _fs; _fs = null;
        try { f?.Dispose(); } catch { }
    }
    public void Dispose() => Close();

    void ReadLoop(FileStream fs)
    {
        var buf = new byte[20];
        try
        {
            while (true)
            {
                int n = fs.ReadAsync(buf, 0, buf.Length).GetAwaiter().GetResult();
                if (n < 7 || buf[0] != 0x11) continue;
                if ((buf[2] == _waitIdx && buf[3] == _waitFn) ||
                    ((buf[2] == 0xFF || buf[2] == 0x8F) && buf[3] == _waitIdx && buf[4] == _waitFn))
                {
                    _answer = (byte[])buf.Clone(); _answered.Set();
                }
                else if (_iGkey != 0 && buf[2] == _iGkey && buf[3] == 0x00)
                {
                    int keys = buf[4];
                    for (int i = 0; i < 3; i++)
                        if (((keys ^ _lastKeys) & (1 << i)) != 0) GKey?.Invoke(i, (keys & (1 << i)) != 0);
                    _lastKeys = keys;
                }
            }
        }
        catch { if (_fs == fs) Close(); }
    }

    /// <summary>Liefert die 16 Nutzbytes oder null (nicht erreichbar / Fehler).</summary>
    byte[] Call(byte idx, int func, params byte[] args)
    {
        lock (_callLock)
        {
            var fs = _fs;
            if (fs == null) return null;
            var req = new byte[20];
            req[0] = 0x11; req[1] = 0xFF; req[2] = idx; req[3] = (byte)((func << 4) | SwId);
            Array.Copy(args, 0, req, 4, args.Length);
            _waitIdx = idx; _waitFn = req[3]; _answer = null; _answered.Reset();
            try { fs.WriteAsync(req, 0, req.Length).GetAwaiter().GetResult(); }
            catch { Close(); return null; }
            if (!_answered.WaitOne(800)) return null;
            var a = _answer;
            _waitIdx = 0; _waitFn = 0;
            if (a == null || a[2] != idx) return null;
            return a[4..];
        }
    }

    byte FeatureIndex(int id) => Call(0, 0, (byte)(id >> 8), (byte)id)?[0] ?? 0;

    public record Battery(int Millivolts, int Percent, bool Charging);
    static readonly int[] Pct = { 100, 80, 60, 40, 20, 10, 5, 0 };
    static readonly int[] Mv = { 4100, 3950, 3850, 3750, 3650, 3500, 3300, 3150 };

    public Battery ReadBattery()
    {
        var r = Call(_iBattery, 0);
        if (r == null) return null;
        int mv = (r[0] << 8) | r[1];
        if (mv < 3150) return null;
        int pct = 0;
        for (int i = 0; i < Mv.Length; i++)
        {
            if (mv >= Mv[i]) { pct = Pct[i]; break; }
            if (i + 1 < Mv.Length && mv >= Mv[i + 1])
            {
                pct = Pct[i + 1] + (int)((float)(mv - Mv[i + 1]) / (Mv[i] - Mv[i + 1]) * (Pct[i] - Pct[i + 1]));
                break;
            }
        }
        return new Battery(mv, pct, r[2] == 0x03);
    }

    public int ReadSidetone() => Call(_iSidetone, 0)?[0] ?? -1;
    public bool SetSidetone(int level) => Call(_iSidetone, 1, (byte)Math.Clamp(level, 0, 100)) != null;

    public int[] ReadEq()
    {
        var r = Call(_iEq, 2, 0);
        return r?.Take(10).Select(b => (int)(sbyte)b).ToArray();
    }

    public bool SetEq(int[] gains)
    {
        var a = new byte[11];
        a[0] = 0x02; // dauerhaft im Headset speichern
        for (int i = 0; i < 10; i++) a[i + 1] = unchecked((byte)(sbyte)Math.Clamp(gains[i], -12, 12));
        return Call(_iEq, 3, a) != null;
    }

    /// <summary>Effekt: 0 Aus, 1 Fest, 2 Atmen, 3 Farbwechsel. Zone: 0 Logo, 1 Streifen.</summary>
    public bool SetLight(int zone, int effect, Color c, int brightness, int periodMs, bool store)
    {
        brightness = Math.Clamp(brightness, 1, 100);
        var a = new byte[13];
        a[0] = (byte)zone; a[1] = (byte)effect;
        if (effect == 1)
        {
            a[2] = (byte)(c.R * brightness / 100); a[3] = (byte)(c.G * brightness / 100); a[4] = (byte)(c.B * brightness / 100);
        }
        else if (effect == 2)
        {
            a[2] = c.R; a[3] = c.G; a[4] = c.B;
            a[5] = (byte)(periodMs >> 8); a[6] = (byte)periodMs; a[8] = (byte)brightness;
        }
        else if (effect == 3)
        {
            a[7] = (byte)(periodMs >> 8); a[8] = (byte)periodMs; a[9] = (byte)brightness;
        }
        a[12] = (byte)(store ? 1 : 0); // 1 = zusätzlich dauerhaft im Headset speichern
        return Call(_iLed, 3, a) != null;
    }

    /// <summary>G-Tasten an diese Software melden.</summary>
    public bool CaptureGKeys(bool on) => _iGkey != 0 && Call(_iGkey, 2, (byte)(on ? 1 : 0)) != null;
}
