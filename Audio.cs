using System.Runtime.InteropServices;

namespace GHubLogicals;

/// <summary>Windows Core Audio: Lautstärke, Stummschaltung, Standardgerät des Headsets.</summary>
static class Audio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int state, out ICollection c);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { int GetCount(out int n); int Item(int i, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        int OpenPropertyStore(int access, out IStore s);
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Fmt; public int Id; }
    [StructLayout(LayoutKind.Sequential)] struct Variant { public short Vt, R1, R2, R3; public IntPtr P; public IntPtr P2; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStore { int GetCount(out int n); int GetAt(int i, out Key k); int GetValue(ref Key k, out Variant v); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        int RegisterControlChangeNotify(IntPtr n); int UnregisterControlChangeNotify(IntPtr n); int GetChannelCount(out int c);
        int SetMasterVolumeLevel(float db, IntPtr ctx); int SetMasterVolumeLevelScalar(float level, IntPtr ctx);
        int GetMasterVolumeLevel(out float db); int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(int ch, float db, IntPtr ctx); int SetChannelVolumeLevelScalar(int ch, float l, IntPtr ctx);
        int GetChannelVolumeLevel(int ch, out float db); int GetChannelVolumeLevelScalar(int ch, out float l);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr ctx); int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyClient { }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicy
    {
        void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    /// <summary>flow: 0 = Wiedergabe, 1 = Aufnahme</summary>
    static IDevice Headset(int flow)
    {
        var en = (IEnumerator)new Enumerator();
        if (en.EnumAudioEndpoints(flow, 1, out var col) != 0) return null;
        col.GetCount(out int n);
        for (int i = 0; i < n; i++)
        {
            col.Item(i, out var dev);
            dev.OpenPropertyStore(0, out var st);
            st.GetCount(out int pc);
            for (int p = 0; p < pc; p++)
            {
                st.GetAt(p, out var key);
                st.GetValue(ref key, out var v);
                if (v.Vt == 31 && (Marshal.PtrToStringUni(v.P) ?? "").Contains("VID_046D&PID_0A87", StringComparison.OrdinalIgnoreCase))
                    return dev;
            }
        }
        return null;
    }

    public static string HeadsetId(int flow)
    {
        var d = Headset(flow);
        if (d == null) return null;
        d.GetId(out var id); return id;
    }

    public static string DefaultId(int flow)
    {
        var en = (IEnumerator)new Enumerator();
        if (en.GetDefaultAudioEndpoint(flow, 0, out var d) != 0) return null;
        d.GetId(out var id); return id;
    }

    public static void SetDefault(string id)
    {
        var p = (IPolicy)new PolicyClient();
        for (int role = 0; role < 3; role++) p.SetDefaultEndpoint(id, role);
    }

    static IVolume Volume(int flow)
    {
        var d = Headset(flow);
        if (d == null) return null;
        var iid = typeof(IVolume).GUID;
        d.Activate(ref iid, 23, IntPtr.Zero, out var o);
        return (IVolume)o;
    }

    public static int GetVolume(int flow)
    {
        var v = Volume(flow);
        if (v == null) return -1;
        v.GetMasterVolumeLevelScalar(out float f); return (int)Math.Round(f * 100);
    }
    public static void SetVolume(int flow, int percent) => Volume(flow)?.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, IntPtr.Zero);
    public static bool GetMute(int flow) { var v = Volume(flow); if (v == null) return false; v.GetMute(out bool m); return m; }
    public static void SetMute(int flow, bool m) => Volume(flow)?.SetMute(m, IntPtr.Zero);

    static IVolume _boomMic; // vorab geöffnet, damit beim Klappen keine Gerätesuche Zeit kostet

    /// <summary>Mikrofonarm: hoch = stumm. Runter = kurz stumm und sofort wieder frei, erst dieser Wechsel weckt das Headset.</summary>
    public static void Boom(bool up)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                _boomMic ??= Volume(1);
                if (_boomMic == null) return;
                _boomMic.SetMute(true, IntPtr.Zero);
                if (up) return;
                Thread.Sleep(20);
                _boomMic.SetMute(false, IntPtr.Zero);
                return;
            }
            catch (COMException) { _boomMic = null; } // Gerät wurde neu angemeldet
        }
    }
}
