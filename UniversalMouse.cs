using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHubLogicals;

/// <summary>Belegt die Zusatztasten jeder Maus (jeder Hersteller) über den Windows-Eingabehaken.
/// Kein Treiber nötig; selbst erzeugte Eingaben werden durchgelassen.</summary>
sealed class UniversalMouse : IDisposable
{
    public static readonly string[] Names = { "Mittlere Taste", "Daumen hinten", "Daumen vorn", "Rad nach links kippen", "Rad nach rechts kippen" };

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct MouseData { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);

    readonly HookProc _proc; // Feld, damit der Speicherbereiniger den Zeiger nicht wegräumt
    readonly Func<int, bool> _used;
    readonly Action<int, bool> _press;
    readonly bool[] _held = new bool[5];
    IntPtr _hook;

    public UniversalMouse(Func<int, bool> used, Action<int, bool> press) { _used = used; _press = press; _proc = Hook; }

    public bool Active
    {
        get => _hook != IntPtr.Zero;
        set
        {
            if (value == Active) return;
            if (value)
            {
                using var m = Process.GetCurrentProcess().MainModule;
                _hook = SetWindowsHookEx(14, _proc, GetModuleHandle(m.ModuleName), 0);
            }
            else
            {
                UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero;
                for (int i = 0; i < 5; i++) if (_held[i]) { _held[i] = false; _press(i, false); }
            }
        }
    }

    IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            int msg = (int)wParam;
            if (msg is 0x207 or 0x208 or 0x20B or 0x20C or 0x20E)
            {
                var d = Marshal.PtrToStructure<MouseData>(lParam);
                short high = (short)(d.Data >> 16);
                if ((d.Flags & 1) == 0) // nicht von Software erzeugt
                {
                    int slot = msg switch { 0x207 or 0x208 => 0, 0x20E => high < 0 ? 3 : 4, _ => high == 1 ? 1 : 2 };
                    if (msg == 0x20E)
                    {
                        // Kippen kommt nur als Impuls: drücken und gleich loslassen
                        if (_used(slot)) { _press(slot, true); _press(slot, false); return 1; }
                    }
                    else if (msg is 0x207 or 0x20B)
                    {
                        if (_used(slot)) { _held[slot] = true; _press(slot, true); return 1; }
                    }
                    else if (_held[slot]) { _held[slot] = false; _press(slot, false); return 1; }
                }
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose() => Active = false;
}
