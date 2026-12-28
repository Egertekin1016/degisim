using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Degisim;

/// <summary>Sağ altta biriken ilerleme / sonuç kartları.</summary>
sealed class ToastWindow : Window
{
    readonly StackPanel _stack = new();

    public ToastWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = 340;
        SizeToContent = SizeToContent.Height;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Title = "Değişim bildirimi";
        Content = _stack;
        SourceInitialized += (_, _) => Native.MakePassive(new WindowInteropHelper(this).Handle);
        SizeChanged += (_, _) => Dock();
    }

    void Dock()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 8;
        Top = area.Bottom - ActualHeight - 8;
    }

    public Card Add(string title, string status, string color, Action? cancel = null)
    {
        var card = new Card(title, status, color, cancel);
        card.Finished += () =>
        {
            _stack.Children.Remove(card);
            if (_stack.Children.Count == 0) Hide();
        };
        _stack.Children.Add(card);
        if (!IsVisible) Show();
        Dock();
        return card;
    }

    public sealed class Card : Border
    {
        static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
        readonly TextBlock _status;
        readonly ProgressBar _bar;
        readonly TextBlock _action, _copy, _close;
        readonly DispatcherTimer _hide = new();
        Action? _onAction, _onCopy;
        bool _done;

        public event Action? Finished;

        public Card(string title, string status, string color, Action? cancel)
        {
            Margin = new Thickness(6);
            Padding = new Thickness(14, 11, 14, 12);
            CornerRadius = new CornerRadius(10);
            Background = B("#F7202329");
            BorderBrush = B("#30FFFFFF");
            BorderThickness = new Thickness(1);

            var name = new TextBlock { Text = title, Foreground = B("#F3F5F8"), FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _close = new TextBlock { Text = "✕", Foreground = B("#A3ACBA"), Cursor = Cursors.Hand, Padding = new Thickness(10, 0, 0, 0), Background = Brushes.Transparent };
            _close.MouseLeftButtonUp += (_, _) =>
            {
                if (_done || cancel == null) End();
                else { _status!.Text = "İptal ediliyor…"; cancel(); }
            };
            var top = new DockPanel();
            DockPanel.SetDock(_close, System.Windows.Controls.Dock.Right);
            top.Children.Add(_close); top.Children.Add(name);

            _status = new TextBlock { Text = status, Foreground = B("#A3ACBA"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
            _action = new TextBlock { Text = "Göster", Foreground = B("#7FB0FF"), FontSize = 12, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, Padding = new Thickness(10, 0, 0, 0), Background = Brushes.Transparent };
            _action.MouseLeftButtonUp += (_, _) => { _onAction?.Invoke(); End(); };
            var mid = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            DockPanel.SetDock(_action, System.Windows.Controls.Dock.Right);
            _copy = new TextBlock { Text = "Kopyala", Foreground = B("#7FB0FF"), FontSize = 12, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, Padding = new Thickness(10, 0, 0, 0), Background = Brushes.Transparent };
            _copy.MouseLeftButtonUp += (_, _) =>
            {
                try { _onCopy?.Invoke(); _copy.Text = "Kopyalandı ✓"; }
                catch (System.Runtime.InteropServices.ExternalException) { _copy.Text = "Tekrar dene"; } // pano başka uygulamada meşgul
            };
            DockPanel.SetDock(_copy, System.Windows.Controls.Dock.Right);
            mid.Children.Add(_action); mid.Children.Add(_copy); mid.Children.Add(_status);

            _bar = new ProgressBar { Height = 4, Margin = new Thickness(0, 9, 0, 0), IsIndeterminate = true, Foreground = B(color), Background = B("#22FFFFFF"), BorderThickness = new Thickness(0), Maximum = 1 };

            var all = new StackPanel();
            all.Children.Add(top); all.Children.Add(mid); all.Children.Add(_bar);
            Child = all;
            _hide.Tick += (_, _) => { if (!IsMouseOver) End(); };
        }

        public void Progress(double p)
        {
            if (_done) return;
            _bar.IsIndeterminate = p < 0;
            if (p >= 0) _bar.Value = p;
        }

        public void Finish(string status, bool ok, int seconds, string? reveal = null, Action? copy = null)
        {
            _done = true;
            _bar.IsIndeterminate = false;
            _bar.Visibility = Visibility.Collapsed;
            _status.Text = status;
            _status.Foreground = B(ok ? "#7FD6A0" : "#FF9A92");
            if (reveal != null)
            {
                _onAction = () => Process.Start("explorer.exe", $"/select,\"{reveal}\"");
                _action.Visibility = Visibility.Visible;
            }
            if (copy != null) { _onCopy = copy; _copy.Visibility = Visibility.Visible; }
            _hide.Interval = TimeSpan.FromSeconds(seconds);
            _hide.Start();
        }

        void End() { _hide.Stop(); Finished?.Invoke(); }
    }
}
