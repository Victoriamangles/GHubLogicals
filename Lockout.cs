using System.Runtime.InteropServices;

namespace GHubLogicals;

/// <summary>Sperrt G HUB vom Headset aus. Braucht Administratorrechte.
/// 1) Die Hersteller-HID-Schnittstellen dürfen nur noch SYSTEM und (erhöhte) Administratoren öffnen.
/// 2) Die Audio-Schnittstelle bekommt den Windows-Standardtreiber statt Logitechs Treiber.</summary>
static class Lockout
{
    const string Sddl = "D:P(A;;GA;;;SY)(A;;GA;;;BA)";
    // Vom G935 verwendete Herstellersammlungen: COL03 (0xFF43, Steuerung) und COL04 (0xFF00, Firmware)
    static readonly string[] VendorCols = { "PID_0A87&MI_03&COL03", "PID_0A87&MI_03&COL04" };
    const string AudioIf = "VID_046D&PID_0A87&MI_00";
    const int SpdrpSecuritySds = 0x18;

    public static bool HidLocked()
    {
        int n = 0;
        foreach (var col in VendorCols)
            foreach (var d in Setup.Find(col))
            {
                n++;
                var s = Setup.Property(d.Set, d.Info, SpdrpSecuritySds);
                if (!s.Contains(";;;BA)") || s.Contains(";;;WD)") || s.Contains(";;;BU)")) return false;
            }
        return n > 0;
    }

    /// <summary>true = ein vorhandenes Headset ist (wieder) offen, z. B. nach Wechsel des USB-Anschlusses.</summary>
    public static bool NeedsRelock()
    {
        foreach (var col in VendorCols)
            foreach (var d in Setup.Find(col))
                return !HidLocked() || LogitechAudioActive();
        return false;
    }

    public static void SetHid(bool locked, Action<string> log)
    {
        foreach (var col in VendorCols)
            foreach (var dev in Setup.Find(col))
            {
                Setup.SetSecurity(dev.Set, dev.Info, locked ? Sddl : null);
                Setup.Restart(dev.Set, dev.Info);
                log((locked ? "Gesperrt: " : "Freigegeben: ") + dev.Id);
            }
    }

    /// <summary>true = Logitechs Audiotreiber (oemXX.inf) ist noch aktiv.</summary>
    public static bool LogitechAudioActive()
    {
        foreach (var d in Setup.Find(AudioIf))
        {
            var drvKey = Setup.Property(d.Set, d.Info, 0x09 /* DRIVER */);
            using var c = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + drvKey);
            var inf = c?.GetValue("InfPath") as string ?? "";
            if (inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static void SetAudioDriver(bool logitech, Action<string> log)
    {
        var defRender = Audio.DefaultId(0);
        var defCapture = Audio.DefaultId(1);
        bool headsetWasRender = defRender != null && defRender == Audio.HeadsetId(0);
        bool headsetWasCapture = defCapture != null && defCapture == Audio.HeadsetId(1);

        foreach (var d in Setup.Find(AudioIf))
        {
            var di = d.Info;
            if (!Setup.SetupDiBuildDriverInfoList(d.Set, ref di, 2)) throw new System.ComponentModel.Win32Exception();
            var drv = new Setup.DrvInfo { Size = Marshal.SizeOf<Setup.DrvInfo>() };
            bool done = false;
            for (int i = 0; Setup.SetupDiEnumDriverInfoW(d.Set, ref di, 2, i, ref drv); i++)
            {
                var inf = Path.GetFileName(Setup.InfPath(d.Set, di, drv)).ToLowerInvariant();
                log($"Treiberkandidat: {inf} ({drv.Provider}: {drv.Description})");
                bool match = logitech ? inf.StartsWith("oem") || inf.StartsWith("logi") : inf == "wdma_usb.inf";
                if (!match) continue;
                if (!Setup.DiInstallDevice(IntPtr.Zero, d.Set, ref di, ref drv, 0, out bool reboot))
                    throw new System.ComponentModel.Win32Exception();
                log("Audiotreiber gesetzt: " + inf + (reboot ? " (Neustart nötig)" : ""));
                done = true;
                break;
            }
            if (!done) log("Kein passender Audiotreiber gefunden");
        }

        // Windows-Standardgerät wiederherstellen, falls es durch den Treiberwechsel gesprungen ist
        for (int t = 0; t < 20 && Audio.HeadsetId(0) == null; t++) Thread.Sleep(500);
        Thread.Sleep(1500);
        if (headsetWasRender && Audio.HeadsetId(0) is string r) Audio.SetDefault(r);
        else if (!headsetWasRender && defRender != null) Audio.SetDefault(defRender);
        if (headsetWasCapture && Audio.HeadsetId(1) is string c) Audio.SetDefault(c);
        else if (!headsetWasCapture && defCapture != null) Audio.SetDefault(defCapture);
    }
}
