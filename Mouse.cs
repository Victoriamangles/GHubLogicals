namespace GHubLogicals;

/// <summary>Logitech-Mäuse per HID++ 2.0 (Kabel, Empfänger oder Bluetooth), ohne G HUB.</summary>
sealed class Mouse : IDisposable
{
    public const int ButtonCount = 16; // Höchstzahl (G1 … G16)
    public static byte SwId = 0x7;
    public string Name { get; private set; } = "Maus";
    public int Count { get; private set; }           // Tasten dieser Maus, 0 = nicht umbelegbar
    public bool HasDpi => _iDpi != 0;
    public bool HasRate => _iRate != 0;
    public bool HasLight => _iRgb != 0 && _iKeys != 0;
    public bool IsG502X => Name.Contains("G502 X", StringComparison.OrdinalIgnoreCase);
    FileStream _fs;
    byte _dev;
    readonly object _callLock = new();
    readonly AutoResetEvent _answered = new(false);
    volatile byte _waitIdx, _waitFn;
    volatile byte[] _answer;
    byte _iWireless, _iSpy, _iBoard, _iDpi, _iRate, _iBattery, _iRgb, _iKeys;
    byte _iOldBattery;
    int _state, _timeout = 800;

    public event Action<int, bool> Button;  // Index 0 = G1, gedrückt
    public event Action Woke;               // Maus hat sich neu gemeldet
    public bool IsOpen => _fs != null;
    public bool Wireless { get; private set; }

    public bool Open()
    {
        Close();
        var devices = Hid.Devices().Where(x => x.UsagePage == 0xFF00 && x.OutputLength == 20 && !x.Path.Contains("pid_0a87", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var d in devices)
        {
            bool receiver = d.Path.Contains("pid_c5", StringComparison.OrdinalIgnoreCase);
            foreach (byte dev in receiver ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 0xFF })
            {
                var h = Hid.CreateFile(d.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) break;
                _dev = dev; _state = 0; _iSpy = _iWireless = 0;
                var fs = _fs = new FileStream(h, FileAccess.ReadWrite, 0, true);
                new Thread(() => ReadLoop(fs)) { IsBackground = true }.Start();
                _timeout = 250;
                byte iName = Index(0x0005);
                _timeout = 800;
                var type = iName == 0 ? null : Call(iName, 2);
                _iDpi = iName == 0 ? (byte)0 : Index(0x2201);
                if (type == null || (type[0] != 3 && _iDpi == 0)) { Close(); continue; }
                Name = ReadName(iName);
                _iSpy = Index(0x8110); _iBoard = Index(0x8100); _iRate = Index(0x8060);
                _iBattery = Index(0x1004); _iOldBattery = _iBattery == 0 ? Index(0x1000) : (byte)0;
                _iRgb = Index(0x8071); _iKeys = Index(0x8081); _iWireless = Index(0x1D4B);
                Count = _iSpy == 0 ? 0 : Math.Clamp((int)(Call(_iSpy, 0)?[0] ?? 0), 0, ButtonCount);
                Wireless = receiver;
                return true;
            }
        }
        return false;
    }

    string ReadName(byte idx)
    {
        int len = Call(idx, 0)?[0] ?? 0;
        var bytes = new List<byte>();
        while (bytes.Count < len)
        {
            var part = Call(idx, 1, (byte)bytes.Count);
            if (part == null) break;
            bytes.AddRange(part.Take(len - bytes.Count));
        }
        var n = System.Text.Encoding.ASCII.GetString(bytes.ToArray()).Trim('\0', ' ');
        return n.Length == 0 ? "Logitech-Maus" : n;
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
                if (n < 6 || buf[0] != 0x11 || buf[1] != _dev) continue;
                if ((buf[2] == _waitIdx && buf[3] == _waitFn) || (buf[2] == 0xFF && buf[3] == _waitIdx && buf[4] == _waitFn))
                {
                    _answer = (byte[])buf.Clone(); _answered.Set();
                }
                else if (_iSpy != 0 && buf[2] == _iSpy && buf[3] == 0x00)
                {
                    int now = (buf[4] << 8) | buf[5], changed = now ^ _state;
                    _state = now;
                    for (int i = 0; i < ButtonCount; i++)
                        if ((changed & (1 << i)) != 0) Button?.Invoke(i, (now & (1 << i)) != 0);
                }
                else if (_iWireless != 0 && buf[2] == _iWireless && buf[3] == 0x00) Woke?.Invoke(); // neu verbunden
            }
        }
        catch { if (_fs == fs) Close(); }
    }

    byte[] Call(byte idx, int func, params byte[] args)
    {
        lock (_callLock)
        {
            var fs = _fs;
            if (fs == null || (idx == 0 && func != 0)) return null; // Funktion fehlt an dieser Maus
            var req = new byte[20];
            req[0] = 0x11; req[1] = _dev; req[2] = idx; req[3] = (byte)((func << 4) | SwId);
            Array.Copy(args, 0, req, 4, args.Length);
            _waitIdx = idx; _waitFn = req[3]; _answer = null; _answered.Reset();
            try { fs.WriteAsync(req, 0, req.Length).GetAwaiter().GetResult(); }
            catch { Close(); return null; }
            bool ok = _answered.WaitOne(_timeout);
            var a = _answer;
            _waitIdx = 0; _waitFn = 0;
            return ok && a != null && a[2] == idx ? a[4..] : null;
        }
    }

    byte Index(int id) => Call(0, 0, (byte)(id >> 8), (byte)id)?[0] ?? 0;

    /// <summary>Maus übernehmen: Host-Modus, Tasten melden, software-belegte Tasten in der Maus abschalten.</summary>
    public bool Take(byte[] map)
    {
        if (_iSpy == 0) return false;
        Call(_iBoard, 1, 2);
        Call(_iSpy, 1);
        return Call(_iSpy, 4, map) != null;
    }

    /// <summary>Stimmt die Übernahme noch? (nach Standby/Aus-Ein setzt die Maus alles zurück)</summary>
    public bool? IsTaken(byte[] map)
    {
        if (_iSpy == 0) return true;
        var m = Call(_iSpy, 3);
        var mode = _iBoard == 0 ? null : Call(_iBoard, 2);
        if (m == null || (_iBoard != 0 && mode == null)) return null;
        return (mode == null || mode[0] == 2) && m.Take(Count).SequenceEqual(map.Take(Count));
    }

    /// <summary>Maus zurückgeben: eigenes Onboard-Profil, keine Meldungen mehr.</summary>
    public void Release()
    {
        if (_iSpy != 0)
        {
            Call(_iSpy, 4, Enumerable.Range(1, ButtonCount).Select(i => (byte)(i <= Count ? i : 0)).ToArray());
            Call(_iSpy, 2);
        }
        Call(_iBoard, 1, 1);
        if (_iRgb != 0) Call(_iRgb, 5, 1, 0, 0);
    }

    public bool SetDpi(int dpi)
    {
        dpi = Math.Clamp(dpi / 50 * 50, 100, 25600);
        return Call(_iDpi, 3, 0, (byte)(dpi >> 8), (byte)dpi) != null;
    }
    public int Dpi() { var r = Call(_iDpi, 2, 0); return r == null ? -1 : (r[1] << 8) | r[2]; }
    public int[] Mapping() => _iSpy == 0 ? null : Call(_iSpy, 3)?.Take(Count).Select(x => (int)x).ToArray();
    public int Mode() => Call(_iBoard, 2)?[0] ?? -1;
    public bool SetRate(int ms) => Call(_iRate, 2, (byte)ms) != null;

    public (int Percent, bool Charging)? Battery()
    {
        if (_iBattery == 0)
        {
            var o = _iOldBattery == 0 ? null : Call(_iOldBattery, 0);
            return o == null || o[0] == 0 ? null : (o[0], o[2] is 1 or 2 or 3 or 4);
        }
        var r = Call(_iBattery, 1);
        return r == null ? null : (r[0], r[2] is 1 or 2 or 3);
    }

    /// <summary>Alle 8 LED-Zonen auf eine Farbe (Schwarz = aus).</summary>
    public bool SetColor(Color c)
    {
        if (_iRgb == 0 || _iKeys == 0) return false;
        bool ok = Call(_iRgb, 5, 1, 3, 5) != null;
        ok &= Call(_iKeys, 5, 1, 8, c.R, c.G, c.B) != null;
        return ok & (Call(_iKeys, 7, 0) != null);
    }
}
