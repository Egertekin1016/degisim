using System.Runtime.InteropServices;

namespace Degisim;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Monitor, Work; public int Flags; }

    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, [Out] char[] s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, [Out] char[] s, int max);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, int flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
    /// <summary>Gezgin'deki ad sırası: sayfa2, sayfa10'dan önce gelir.</summary>
    public static readonly IComparer<string> NaturalOrder = Comparer<string>.Create(StrCmpLogicalW);

    public static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public static string ClassOf(IntPtr h)
    {
        var buf = new char[256];
        return new string(buf, 0, GetClassName(h, buf, buf.Length));
    }

    public static string TextOf(IntPtr h)
    {
        var buf = new char[512];
        return new string(buf, 0, GetWindowText(h, buf, buf.Length));
    }

    /// <summary>Pencereyi odak çalmayan, Alt+Tab'da görünmeyen hale getirir.</summary>
    public static void MakePassive(IntPtr h) =>
        SetWindowLongPtr(h, -20, GetWindowLongPtr(h, -20) | 0x08000000 | 0x00000080); // NOACTIVATE | TOOLWINDOW

    public static (RECT Work, double Scale) MonitorAt(POINT p)
    {
        var mon = MonitorFromPoint(p, 2);
        var mi = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(mon, ref mi);
        return (mi.Work, GetDpiForMonitor(mon, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1);
    }
}
