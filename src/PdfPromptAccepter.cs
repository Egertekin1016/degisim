using System.Diagnostics;
using System.Windows.Automation;

namespace Degisim;

/// <summary>
/// Word, PDF açarken DisplayAlerts kapalı olsa bile PDFREFLOW işleminde "PDF dönüştürülecek" bilgisini
/// gösterip Tamam bekler. Yalnızca biz başladıktan sonra açılan PDFREFLOW'un penceresini onaylar.
/// </summary>
sealed class PdfPromptAccepter : IDisposable
{
    readonly HashSet<int> _existing = [.. Pids()];
    readonly CancellationTokenSource _stop = new();

    public PdfPromptAccepter()
    {
        var token = _stop.Token;
        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try { Accept(); }
                catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException
                                            or System.Runtime.InteropServices.COMException) { }
                await Task.Delay(100);
            }
        });
    }

    static IEnumerable<int> Pids() => Process.GetProcessesByName("PDFREFLOW").Select(p => p.Id);

    void Accept()
    {
        var ours = Pids().Where(p => !_existing.Contains(p)).ToHashSet();
        if (ours.Count == 0) return;
        for (var h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, "NUIDialog", null)) != IntPtr.Zero;)
        {
            Native.GetWindowThreadProcessId(h, out var pid);
            if (!ours.Contains((int)pid) || !Native.IsWindowVisible(h)) continue;
            // İlk düğme her dilde olumlu olandır (Tamam / Evet).
            var button = AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            if (button?.GetCurrentPattern(InvokePattern.Pattern) is InvokePattern invoke) invoke.Invoke();
        }
    }

    public void Dispose() => _stop.Cancel();
}
