using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GHubLogicals;

static class Setup
{
    [StructLayout(LayoutKind.Sequential)]
    public struct DevInfo { public int Size; public Guid Class; public int DevInst; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    public struct IfData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DrvInfo
    {
        public int Size; public int Type; public IntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Mfg;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
        public long Date; public ulong Version;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PropChange { public int HeaderSize; public int Function; public int State; public int Scope; public int Profile; }

    const string D = "setupapi.dll";
    [DllImport(D, SetLastError = true)] public static extern IntPtr SetupDiGetClassDevsW(ref Guid g, IntPtr e, IntPtr w, int flags);
    [DllImport(D, SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr SetupDiGetClassDevsW(IntPtr g, string e, IntPtr w, int flags);
    [DllImport(D)] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);
    [DllImport(D, SetLastError = true)] public static extern bool SetupDiEnumDeviceInfo(IntPtr h, int i, ref DevInfo d);
    [DllImport(D, SetLastError = true)] public static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr d, ref Guid g, int i, ref IfData data);
    [DllImport(D, SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr h, ref IfData data, IntPtr detail, int size, out int req, ref DevInfo d);
    [DllImport(D, SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool SetupDiGetDeviceInstanceIdW(IntPtr h, ref DevInfo d, StringBuilder id, int size, out int req);
    [DllImport(D, SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr h, ref DevInfo d, int prop, byte[] buf, int size);
    [DllImport(D, SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr h, ref DevInfo d, int prop, out int type, byte[] buf, int size, out int req);
    [DllImport(D, SetLastError = true)] static extern bool SetupDiSetClassInstallParamsW(IntPtr h, ref DevInfo d, ref PropChange p, int size);
    [DllImport(D, SetLastError = true)] static extern bool SetupDiCallClassInstaller(int func, IntPtr h, ref DevInfo d);
    [DllImport(D, SetLastError = true)] public static extern bool SetupDiBuildDriverInfoList(IntPtr h, ref DevInfo d, int type);
    [DllImport(D, SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool SetupDiEnumDriverInfoW(IntPtr h, ref DevInfo d, int type, int i, ref DrvInfo drv);
    [DllImport(D, SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDriverInfoDetailW(IntPtr h, ref DevInfo d, ref DrvInfo drv, IntPtr detail, int size, out int req);
    [DllImport("newdev.dll", SetLastError = true)] public static extern bool DiInstallDevice(IntPtr hwnd, IntPtr h, ref DevInfo d, ref DrvInfo drv, int flags, out bool reboot);

    /// <summary>Alle vorhandenen Geräte, deren Instanz-ID das Muster enthält.</summary>
    public static IEnumerable<(IntPtr Set, DevInfo Info, string Id)> Find(string contains)
    {
        var set = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, 0x2 | 0x4);
        try
        {
            var di = new DevInfo { Size = Marshal.SizeOf<DevInfo>() };
            for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref di); i++)
            {
                var sb = new StringBuilder(512);
                if (SetupDiGetDeviceInstanceIdW(set, ref di, sb, sb.Capacity, out _) &&
                    sb.ToString().Contains(contains, StringComparison.OrdinalIgnoreCase))
                    yield return (set, di, sb.ToString());
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    public static string Property(IntPtr set, DevInfo di, int prop)
    {
        var buf = new byte[2048];
        return SetupDiGetDeviceRegistryPropertyW(set, ref di, prop, out _, buf, buf.Length, out int req)
            ? Encoding.Unicode.GetString(buf, 0, Math.Min(req, buf.Length)).TrimEnd('\0') : "";
    }

    public static void SetSecurity(IntPtr set, DevInfo di, string sddl)
    {
        var buf = sddl == null ? null : Encoding.Unicode.GetBytes(sddl + "\0");
        if (!SetupDiSetDeviceRegistryPropertyW(set, ref di, 0x18 /* SECURITY_SDS */, buf, buf?.Length ?? 0))
            throw new System.ComponentModel.Win32Exception();
    }

    /// <summary>Gerät neu starten, damit offene Verbindungen (G HUB) getrennt werden.</summary>
    public static void Restart(IntPtr set, DevInfo di)
    {
        var p = new PropChange { HeaderSize = 8, Function = 0x12, State = 3 /* PROPCHANGE */, Scope = 1 };
        if (!SetupDiSetClassInstallParamsW(set, ref di, ref p, Marshal.SizeOf<PropChange>()) ||
            !SetupDiCallClassInstaller(0x12, set, ref di))
            throw new System.ComponentModel.Win32Exception();
    }

    public static string InfPath(IntPtr set, DevInfo di, DrvInfo drv)
    {
        const int size = 8192;
        var mem = Marshal.AllocHGlobal(size);
        try
        {
            // SP_DRVINFO_DETAIL_DATA_W (x64): cbSize=1584, InfFileName ab Offset 544
            for (int i = 0; i < size; i++) Marshal.WriteByte(mem, i, 0);
            Marshal.WriteInt32(mem, 1584);
            SetupDiGetDriverInfoDetailW(set, ref di, ref drv, mem, size, out _);
            return Marshal.PtrToStringUni(mem + 544) ?? "";
        }
        finally { Marshal.FreeHGlobal(mem); }
    }
}

sealed record HidDevice(string Path, string InstanceId, int UsagePage, int OutputLength);

static class Hid
{
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, [Out] short[] caps);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
    public static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr sec, int disposition, int flags, IntPtr template);

    public static List<HidDevice> Devices()
    {
        var list = new List<HidDevice>();
        HidD_GetHidGuid(out var g);
        var set = Setup.SetupDiGetClassDevsW(ref g, IntPtr.Zero, IntPtr.Zero, 0x2 | 0x10);
        var mem = Marshal.AllocHGlobal(2048);
        try
        {
            var data = new Setup.IfData { Size = Marshal.SizeOf<Setup.IfData>() };
            for (int i = 0; Setup.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref data); i++)
            {
                var di = new Setup.DevInfo { Size = Marshal.SizeOf<Setup.DevInfo>() };
                Marshal.WriteInt32(mem, 8);
                if (!Setup.SetupDiGetDeviceInterfaceDetailW(set, ref data, mem, 2048, out _, ref di)) continue;
                var path = Marshal.PtrToStringUni(mem + 4);
                if (!path.Contains("vid_046d", StringComparison.OrdinalIgnoreCase)) continue;
                var id = new StringBuilder(512);
                Setup.SetupDiGetDeviceInstanceIdW(set, ref di, id, id.Capacity, out _);
                using var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                int page = 0, outLen = 0;
                if (!h.IsInvalid && HidD_GetPreparsedData(h, out var pp))
                {
                    var caps = new short[32];
                    HidP_GetCaps(pp, caps);
                    page = (ushort)caps[1]; outLen = (ushort)caps[3];
                    HidD_FreePreparsedData(pp);
                }
                list.Add(new HidDevice(path, id.ToString(), page, outLen));
            }
        }
        finally { Marshal.FreeHGlobal(mem); Setup.SetupDiDestroyDeviceInfoList(set); }
        return list;
    }
}
