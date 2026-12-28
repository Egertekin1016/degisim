using System.Diagnostics;

namespace Degisim;

/// <summary>Office arada bir sonsuza dek donabiliyor. Bu durumda iş bir kez yeniden denenir.</summary>
class OfficeStalledException() : ConvertException("Office yanıt vermedi, tekrar dener misin?");

/// <summary>Yalnızca bizim açtığımız Office işlemini izler: iptalde ya da donunca kapatır.</summary>
sealed class OfficeWatchdog : IDisposable
{
    static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(25);

    readonly Process? _process;
    readonly CancellationTokenRegistration _cancel;
    readonly Timer? _timer;
    TimeSpan _lastCpu;
    long _lastActive = Stopwatch.GetTimestamp();

    public bool Stalled { get; private set; }

    public OfficeWatchdog(IntPtr hwnd, CancellationToken ct)
    {
        if (hwnd == IntPtr.Zero) return;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        _process = Process.GetProcessById((int)pid);
        _cancel = ct.Register(Kill);
        _timer = new Timer(_ => Check(), null, 2000, 2000);
    }

    void Check()
    {
        try
        {
            _process!.Refresh();
            var cpu = _process.TotalProcessorTime;
            // PDF açılırken asıl işi ayrı bir işlem yapar, Word boşta bekler.
            foreach (var p in Process.GetProcessesByName("PDFREFLOW")) using (p) cpu += p.TotalProcessorTime;
            if ((cpu - _lastCpu).Duration() > TimeSpan.FromMilliseconds(30))
            {
                _lastCpu = cpu;
                _lastActive = Stopwatch.GetTimestamp();
            }
            else if (Stopwatch.GetElapsedTime(_lastActive) > IdleLimit)
            {
                Stalled = true;
                Kill();
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    void Kill()
    {
        try { _process!.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _cancel.Dispose();
        _process?.Dispose();
    }
}
