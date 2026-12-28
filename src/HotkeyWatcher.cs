using System.Diagnostics;
using System.Windows.Threading;

namespace Degisim;

/// <summary>
/// Yalnız niteleyici tuşlardan oluşan kısayolu (varsayılan Ctrl + sol Alt) yakalar. RegisterHotKey yalnız niteleyici tuşlarla çalışmaz;
/// klavye kancası yerine tuş durumuna bakıyoruz, hiçbir yazı okunmuyor.
/// Türkçe klavyede AltGr = Ctrl + sağ Alt olduğundan sağ Alt özellikle hariç.
/// </summary>
sealed class HotkeyWatcher
{
    const int Shift = 0x10, Ctrl = 0x11, LAlt = 0xA4;
    enum State { Idle, Pending, Done }

    readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
    readonly Stopwatch _held = new(), _lastTap = new();
    State _state;

    public event Action? Pressed;

    public HotkeyWatcher() { _timer.Tick += (_, _) => Tick(); }
    public void Start() => _timer.Start();

    static bool Chord() => Settings.Current.Shortcut switch
    {
        Shortcut.CtrlAlt => Native.Down(Ctrl) && Native.Down(LAlt),
        Shortcut.CtrlShift => Native.Down(Ctrl) && Native.Down(Shift),
        _ => Native.Down(Ctrl),
    };

    static bool Released() => Settings.Current.Shortcut switch
    {
        Shortcut.CtrlAlt => !Native.Down(Ctrl) && !Native.Down(LAlt),
        Shortcut.CtrlShift => !Native.Down(Ctrl) && !Native.Down(Shift),
        _ => !Native.Down(Ctrl),
    };

    void Tick()
    {
        bool chord = Chord();
        switch (_state)
        {
            case State.Idle when chord:
                AnyOtherKey(); // "son sorgudan beri basıldı" bitlerini temizle
                _state = AnyOtherKey() ? State.Done : State.Pending;
                _held.Restart();
                break;

            case State.Pending:
                // Ctrl+Alt+T gibi başka bir kısayolsa karışma.
                if (AnyOtherKey()) { _state = State.Done; _lastTap.Reset(); }
                else if (Settings.Current.Shortcut == Shortcut.CtrlAlt)
                {
                    if (!chord || _held.ElapsedMilliseconds >= 160) Fire();
                }
                else if (!chord) // Ctrl+Shift+tık gibi seçimlere karışmamak için bırakınca
                {
                    if (_held.ElapsedMilliseconds > 400) { _state = State.Done; _lastTap.Reset(); }
                    else if (Settings.Current.Shortcut == Shortcut.CtrlShift) Fire();
                    else if (_lastTap.IsRunning && _lastTap.ElapsedMilliseconds < 450) { _lastTap.Reset(); Fire(); }
                    else { _lastTap.Restart(); _state = State.Done; }
                }
                break;

            case State.Done when Released():
                _state = State.Idle;
                break;
        }
    }

    void Fire()
    {
        _state = State.Done;
        if (ExplorerSelection.IsExplorerInFront()) Pressed?.Invoke();
    }

    static bool AnyOtherKey()
    {
        bool any = false;
        for (int vk = 1; vk < 255; vk++)
        {
            if (vk is Ctrl or 0xA2 or 0xA3) continue;
            if (Settings.Current.Shortcut == Shortcut.CtrlAlt && vk is 0x12 or LAlt) continue;
            if (Settings.Current.Shortcut == Shortcut.CtrlShift && vk is Shift or 0xA0 or 0xA1) continue;
            if (Native.GetAsyncKeyState(vk) != 0) any = true;
        }
        return any;
    }
}
