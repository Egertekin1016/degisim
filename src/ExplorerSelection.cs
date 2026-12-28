using System.Runtime.InteropServices;

namespace Degisim;

/// <summary>Öndeki Dosya Gezgini penceresinde (etkin sekme) ya da masaüstünde seçili dosyalar.</summary>
static class ExplorerSelection
{
    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IShellWindows
    {
        int Count { get; }
        [return: MarshalAs(UnmanagedType.IDispatch)] object? Item([MarshalAs(UnmanagedType.Struct)] object index);
        [return: MarshalAs(UnmanagedType.IUnknown)] object NewEnum();
        void Register([MarshalAs(UnmanagedType.IDispatch)] object pid, int hwnd, int swClass, out int cookie);
        void RegisterPending(int thread, ref object loc, ref object root, int swClass, out int cookie);
        void Revoke(int cookie);
        void OnNavigate(int cookie, ref object loc);
        void OnActivated(int cookie, [MarshalAs(UnmanagedType.VariantBool)] bool active);
        [return: MarshalAs(UnmanagedType.IDispatch)] object? FindWindowSW(ref object loc, ref object root, int swClass, out int hwnd, int options);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider
    {
        [return: MarshalAs(UnmanagedType.IUnknown)] object QueryService(ref Guid service, ref Guid riid);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser { IntPtr GetWindow(); }

    static readonly Guid ShellWindowsClsid = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");

    public static bool IsExplorerInFront() =>
        Native.ClassOf(Native.GetForegroundWindow()) is "CabinetWClass" or "Progman" or "WorkerW";

    public static List<string> Get()
    {
        try
        {
            var hwnd = Native.GetForegroundWindow();
            var windows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(ShellWindowsClsid)!)!;
            return Native.ClassOf(hwnd) == "CabinetWClass" ? FromWindow(windows, hwnd) : FromDesktop(windows);
        }
        catch (Exception e) when (e is COMException or InvalidCastException
                                    or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return []; // Pencere o sırada kapanmış ya da özel bir görünüm (Bu Bilgisayar vb.)
        }
    }

    static List<string> FromDesktop(IShellWindows windows)
    {
        object loc = 0, root = 0;
        return Selected(windows.FindWindowSW(ref loc, ref root, 8 /* SWC_DESKTOP */, out _, 1 /* NEEDDISPATCH */));
    }

    static List<string> FromWindow(IShellWindows windows, IntPtr hwnd)
    {
        // Windows 11 sekmelerinin hepsi aynı HWND'yi paylaşır; etkin sekme en üstteki ShellTabWindowClass.
        var activeTab = Native.FindWindowEx(hwnd, IntPtr.Zero, "ShellTabWindowClass", null);
        for (int i = 0; i < windows.Count; i++)
        {
            if (windows.Item(i) is not { } w || (long)((dynamic)w).HWND != hwnd.ToInt64()) continue;
            if (activeTab == IntPtr.Zero || TabOf(w) == activeTab) return Selected(w);
        }
        return [];
    }

    static IntPtr TabOf(object window)
    {
        var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); // SID_STopLevelBrowser
        var iid = typeof(IShellBrowser).GUID;
        return ((IShellBrowser)((IServiceProvider)window).QueryService(ref service, ref iid)).GetWindow();
    }

    static List<string> Selected(object? window)
    {
        var files = new List<string>();
        if (window == null) return files;
        dynamic items = ((dynamic)window).Document.SelectedItems();
        int count = items.Count;
        for (int i = 0; i < count; i++)
        {
            string path = items.Item(i).Path;
            if (File.Exists(path)) files.Add(path);
        }
        return files;
    }
}
