using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace Degisim;

/// <summary>Başlangıç ve bitişi görerek seçme penceresi.</summary>
sealed class TrimWindow
{
    const double W = 600, TrackH = 56;
    readonly string _file;
    readonly double _duration;
    readonly bool _video;
    readonly TempDir _tmp = new();
    readonly CancellationTokenSource _closed = new();
    readonly TextBox _from = Box(), _to = Box();
    readonly TextBlock _length = new() { Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Image _first = new() { Stretch = Stretch.Uniform }, _last = new() { Stretch = Stretch.Uniform };
    readonly Rectangle _range = new() { Fill = Ui.B("#554C8DF6"), Height = TrackH, IsHitTestVisible = false };
    readonly Thumb _left = Handle(), _right = Handle();
    CancellationTokenSource? _frameFirst, _frameLast;
    double _start, _end;
    int _shot;

    static TextBox Box() => new() { Width = 100, Background = Ui.Field, Foreground = Ui.Text, CaretBrush = Ui.Text, BorderThickness = new Thickness(0), Padding = new Thickness(8, 5, 8, 6), TextAlignment = TextAlignment.Center };
    static Thumb Handle()
    {
        var f = new FrameworkElementFactory(typeof(Border));
        f.SetValue(Border.BackgroundProperty, Ui.Accent);
        f.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        return new Thumb { Width = 12, Height = TrackH + 8, Cursor = Cursors.SizeWE, Template = new ControlTemplate(typeof(Thumb)) { VisualTree = f } };
    }

    /// <returns>Seçilen aralık; vazgeçilirse null.</returns>
    public static async Task<(double Start, double End)?> AskAsync(string file)
    {
        double duration = await Task.Run(() => Media.DurationAsync(file, CancellationToken.None));
        if (duration < 0.2) throw new ConvertException("Süre okunamadı ya da dosya çok kısa.");
        return new TrimWindow(file, duration).Run();
    }

    TrimWindow(string file, double duration)
    {
        _file = file; _duration = duration; _end = duration;
        _video = Formats.KindOf(file) == Kind.Video;
    }

    (double, double)? Run()
    {
        (double, double)? result = null;
        Window w = null!;
        var stack = new StackPanel { Width = W };
        stack.Children.Add(new TextBlock { Text = Path.GetFileName(_file), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 12) });

        if (_video)
        {
            var frames = new UniformGrid { Columns = 2, Height = 180, Margin = new Thickness(0, 0, 0, 12) };
            foreach (var (img, side) in new[] { (_first, new Thickness(0, 0, 5, 0)), (_last, new Thickness(5, 0, 0, 0)) })
                frames.Children.Add(new Border { Background = Ui.B("#14161A"), Margin = side, Child = img });
            stack.Children.Add(frames);
        }

        var track = new Canvas { Width = W, Height = TrackH + 8 };
        var back = new Border { Width = W, Height = TrackH, Background = Ui.Field, CornerRadius = new CornerRadius(6) };
        var wave = new Image { Width = W, Height = TrackH, Stretch = Stretch.Fill, IsHitTestVisible = false };
        foreach (UIElement e in new UIElement[] { back, wave, _range, _left, _right }) track.Children.Add(e);
        foreach (UIElement e in new UIElement[] { back, wave, _range }) Canvas.SetTop(e, 4);
        _left.DragDelta += (_, e) => { _start = Math.Clamp(_start + e.HorizontalChange / W * _duration, 0, _end - 0.1); Update(true, false); };
        _right.DragDelta += (_, e) => { _end = Math.Clamp(_end + e.HorizontalChange / W * _duration, _start + 0.1, _duration); Update(false, true); };
        stack.Children.Add(track);

        var times = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(_from, Dock.Left); DockPanel.SetDock(_to, Dock.Right);
        times.Children.Add(_from); times.Children.Add(_to); times.Children.Add(_length);
        stack.Children.Add(times);
        foreach (var box in new[] { _from, _to })
        {
            box.LostKeyboardFocus += (_, _) => ReadBoxes();
            box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { ReadBoxes(); e.Handled = true; } };
        }

        stack.Children.Add(Ui.Buttons(Ui.Button("Vazgeç", false, () => w.Close()), Ui.Button("Kırp", true, () =>
        {
            ReadBoxes();
            result = (_start, _end);
            w.Close();
        })));
        w = Ui.Window("Kırp", W + 58, stack);
        w.Loaded += async (_, _) =>
        {
            w.Activate();
            Update(true, true);
            if (_video) return;
            var png = Path.Combine(_tmp.Path, "dalga.png");
            try { await Task.Run(() => Media.WaveAsync(_file, png, _closed.Token)); wave.Source = Read(png); }
            catch (Exception e) when (e is ConvertException or OperationCanceledException or IOException) { }
        };
        w.ShowDialog();
        _closed.Cancel();
        _tmp.Dispose();
        return result;
    }

    void ReadBoxes()
    {
        double a = Parse(_from.Text) ?? _start, b = Parse(_to.Text) ?? _end;
        if (Math.Abs(a - _start) < 0.06) a = _start; // yuvarlanmış yazı, tutamaçla seçileni bozmasın
        if (Math.Abs(b - _end) < 0.06) b = _end;
        a = Math.Clamp(a, 0, _duration - 0.1);
        b = Math.Clamp(b, a + 0.1, _duration);
        bool first = a != _start, last = b != _end;
        (_start, _end) = (a, b);
        Update(first, last);
    }

    static double? Parse(string s)
    {
        double total = 0;
        foreach (var part in s.Trim().Replace(',', '.').Split(':'))
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return null;
            total = total * 60 + v;
        }
        return total;
    }

    static string Show(double t)
    {
        long tenths = (long)Math.Round(t * 10);
        long h = tenths / 36000, m = tenths / 600 % 60;
        var sec = $"{tenths / 10 % 60:00},{tenths % 10}";
        return h > 0 ? $"{h}:{m:00}:{sec}" : $"{m}:{sec}";
    }

    void Update(bool first, bool last)
    {
        double x0 = _start / _duration * W, x1 = _end / _duration * W;
        Canvas.SetLeft(_left, x0 - 6); Canvas.SetLeft(_right, x1 - 6);
        Canvas.SetLeft(_range, x0); _range.Width = Math.Max(0, x1 - x0);
        _from.Text = Show(_start); _to.Text = Show(_end);
        _length.Text = "Seçilen: " + Show(_end - _start);
        if (!_video) return;
        if (first) Frame(ref _frameFirst, _first, _start);
        if (last) Frame(ref _frameLast, _last, Math.Max(0, _end - 0.15));
    }

    void Frame(ref CancellationTokenSource? current, Image target, double at)
    {
        current?.Cancel();
        var cts = current = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        var png = Path.Combine(_tmp.Path, ++_shot + ".png");
        _ = Load();
        async Task Load()
        {
            try
            {
                await Task.Delay(120, cts.Token); // sürüklerken her piksel için ffmpeg açma
                await Task.Run(() => Media.FrameAsync(_file, at, png, cts.Token));
                if (!cts.IsCancellationRequested) target.Source = Read(png);
            }
            catch (Exception e) when (e is ConvertException or OperationCanceledException or IOException) { }
        }
    }

    static BitmapSource Read(string png)
    {
        using var fs = File.OpenRead(png);
        return BitmapFrame.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }
}
