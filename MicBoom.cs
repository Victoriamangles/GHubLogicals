namespace GHubLogicals;

/// <summary>Meldet das Hoch- und Runterklappen des Mikrofonarms (Telefonie-Schnittstelle des Headsets).</summary>
static class MicBoom
{
    /// <summary>true = hochgeklappt (stumm), false = runtergeklappt. Kommt aus einem Hintergrund-Thread.</summary>
    public static void Watch(Action<bool> moved) => new Thread(() =>
    {
        while (true)
        {
            try
            {
                var dev = Hid.Devices().FirstOrDefault(d => d.UsagePage == 0x0B);
                if (dev != null)
                {
                    using var fs = new FileStream(Hid.CreateFile(dev.Path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero), FileAccess.Read, 0, true);
                    var buf = new byte[64];
                    while (true)
                    {
                        int n = fs.Read(buf, 0, buf.Length);
                        if (n < 2 || buf[0] != 0x08) continue;
                        if (buf[1] == 0x10) moved(true);
                        else if (buf[1] == 0x20) moved(false);
                    }
                }
            }
            catch { } // Empfänger abgezogen: erneut suchen
            Thread.Sleep(3000);
        }
    }) { IsBackground = true }.Start();
}
