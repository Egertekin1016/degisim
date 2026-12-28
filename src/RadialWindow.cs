using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace Degisim;

/// <summary>İmlecin etrafında açılan pasta dilimli panel.</summary>
sealed class RadialWindow : Window
{
    const double Inner = 66, Outer = 158, OpsInner = 166, OpsOuter = 222, Gap = 5;
    const double OpStep = 50 * Math.PI / 180;

    static readonly Brush SliceBrush = Frozen("#F0262A33"), HubBrush = Frozen("#F51B1E25"),
                          TextBrush = Frozen("#F3F5F8"), DimBrush = Frozen("#A3ACBA");

    readonly double Size, C, _edge;
    readonly Canvas _canvas = new();
    readonly TextBlock _hubTitle = new() { FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = TextBrush };
    readonly TextBlock _hubSub = new() { FontSize = 11, Foreground = DimBrush, Margin = new Thickness(0, 2, 0, 0) };
    readonly string _title, _sub;
    readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(30) };
    readonly Action<Target> _pick;
    Native.POINT _center;
    double _scale = 1;
    bool _closing;

    public RadialWindow(IReadOnlyList<string> files, IReadOnlyList<Target> targets, IReadOnlyList<Target> ops, Action<Target> pick)
    {
        _edge = ops.Count > 0 ? OpsOuter : Outer;
        Size = 2 * _edge + 84;
        C = Size / 2;
        _canvas.Width = _canvas.Height = Size;
        _pick = pick;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = Height = Size;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Title = "Değişim";
        Content = _canvas;

        var exts = files.Select(Formats.Ext).Distinct().ToList();
        _title = exts.Count == 1 ? exts[0].ToUpperInvariant() : files.Count + " dosya";
        _sub = files.Count == 1 ? Shorten(System.IO.Path.GetFileNameWithoutExtension(files[0]))
             : exts.Count == 1 ? files.Count + " dosya" : "seçili";

        Build(targets, ops);
        Reset();

        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) => { Animate(); _watch.Start(); };
        Closed += (_, _) => _watch.Stop();
        MouseRightButtonUp += (_, _) => Dismiss();
        _watch.Tick += (_, _) => CheckDismiss();
    }

    static string Shorten(string s) => s.Length <= 15 ? s : s[..14].TrimEnd() + "…";
    static Brush Frozen(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }

    void Build(IReadOnlyList<Target> targets, IReadOnlyList<Target> ops)
    {
        // Neredeyse görünmez zemin: dilim aralarına tıklama alttaki dosyalara geçmesin.
        var back = new System.Windows.Shapes.Ellipse
        {
            Width = _edge * 2, Height = _edge * 2, Fill = Frozen("#02000000")
        };
        Canvas.SetLeft(back, C - _edge); Canvas.SetTop(back, C - _edge);
        back.MouseLeftButtonUp += (_, e) =>
        {
            var d = e.GetPosition(_canvas) - new Point(C, C);
            if (d.Length > OpsInner) Dismiss(); // dış halkanın boş kısmı
        };
        _canvas.Children.Add(back);

        double step = 2 * Math.PI / targets.Count;
        for (int i = 0; i < targets.Count; i++)
            _canvas.Children.Add(Slice(targets[i], -Math.PI / 2 + step * i, step, Inner, Outer));
        // İşlemler dış halkada, üstte ortalı.
        for (int i = 0; i < ops.Count; i++)
            _canvas.Children.Add(Slice(ops[i], -Math.PI / 2 + OpStep * (i - (ops.Count - 1) / 2.0), OpStep, OpsInner, OpsOuter));

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _hubTitle.HorizontalAlignment = _hubSub.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(_hubTitle);
        stack.Children.Add(_hubSub);
        double r = Inner - Gap;
        var hub = new Border
        {
            Width = r * 2, Height = r * 2, CornerRadius = new CornerRadius(r), Background = HubBrush,
            Child = stack, Cursor = Cursors.Hand, ToolTip = null,
        };
        Canvas.SetLeft(hub, C - r); Canvas.SetTop(hub, C - r);
        // Ortada beş saniye sabırla bekleyen, imzayı bulur.
        var patience = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        patience.Tick += (_, _) => { patience.Stop(); _hubTitle.Text = Signature.Author; _hubSub.Text = "yaptı ♥"; };
        Closed += (_, _) => patience.Stop();
        hub.MouseEnter += (_, _) => { _hubTitle.Text = "✕"; _hubSub.Text = "Vazgeç"; patience.Start(); };
        hub.MouseLeave += (_, _) => { patience.Stop(); Reset(); };
        hub.MouseLeftButtonUp += (_, _) => Dismiss();
        _canvas.Children.Add(hub);
        _canvas.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.35 };
    }

    UIElement Slice(Target t, double mid, double step, double inner, double outer)
    {
        var color = Frozen(t.Color);
        var path = new Path
        {
            Data = Wedge(mid, step, inner, outer), Fill = SliceBrush, Stroke = SliceBrush, StrokeThickness = 0,
        };
        var bar = new Border { Width = 18, Height = 4, CornerRadius = new CornerRadius(2), Background = color, Margin = new Thickness(0, 0, 0, 6) };
        var text = new TextBlock { Text = t.Label, FontSize = inner == Inner ? 15 : 13, FontWeight = FontWeights.SemiBold, Foreground = TextBrush };
        var label = new StackPanel { Width = 110, IsHitTestVisible = false };
        bar.HorizontalAlignment = text.HorizontalAlignment = HorizontalAlignment.Center;
        label.Children.Add(bar); label.Children.Add(text);
        double lr = (inner + outer) / 2;
        Canvas.SetLeft(label, C + Math.Cos(mid) * lr - 55);
        Canvas.SetTop(label, C + Math.Sin(mid) * lr - 16);

        var move = new TranslateTransform();
        var group = new Canvas { Cursor = Cursors.Hand, RenderTransform = move };
        group.Children.Add(path);
        group.Children.Add(label);

        void Slide(double d)
        {
            var time = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 90 : 0);
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(Math.Cos(mid) * d, time));
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Math.Sin(mid) * d, time));
        }
        group.MouseEnter += (_, _) =>
        {
            path.Fill = color; bar.Background = TextBrush;
            _hubTitle.Text = inner == Inner ? "→ " + t.Label : t.Label; _hubSub.Text = t.Description;
            Slide(7);
        };
        group.MouseLeave += (_, _) =>
        {
            path.Fill = SliceBrush; bar.Background = color;
            Reset(); Slide(0);
        };
        group.MouseLeftButtonUp += (_, _) =>
        {
            if (_closing) return;
            Dismiss();
            _pick(t);
        };
        return group;
    }

    /// <summary>Kenarları paralel boşluklu halka dilimi.</summary>
    Geometry Wedge(double mid, double step, double inner, double outer)
    {
        double half = step / 2;
        double ao = half - Math.Asin(Gap / 2 / outer), ai = half - Math.Asin(Gap / 2 / inner);
        Point P(double r, double a) => new(C + Math.Cos(a) * r, C + Math.Sin(a) * r);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(inner, mid - ai), true, true);
            ctx.LineTo(P(outer, mid - ao), true, true);
            // Tek dilimde yay neredeyse tam tur: ikiye bölmek yönü kesinleştirir.
            ctx.ArcTo(P(outer, mid), new Size(outer, outer), 0, false, SweepDirection.Clockwise, true, true);
            ctx.ArcTo(P(outer, mid + ao), new Size(outer, outer), 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(P(inner, mid + ai), true, true);
            ctx.ArcTo(P(inner, mid), new Size(inner, inner), 0, false, SweepDirection.Counterclockwise, true, true);
            ctx.ArcTo(P(inner, mid - ai), new Size(inner, inner), 0, false, SweepDirection.Counterclockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    void Reset() { _hubTitle.Text = _title; _hubSub.Text = _sub; }

    void Place()
    {
        var h = new WindowInteropHelper(this).Handle;
        Native.MakePassive(h);
        // Tıklama Gezgin'in odağını (ve seçimini) bozmasın.
        HwndSource.FromHwnd(h)!.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) =>
        {
            if (msg != 0x0021) return IntPtr.Zero; // WM_MOUSEACTIVATE
            handled = true;
            return 3; // MA_NOACTIVATE
        });

        Native.GetCursorPos(out var p);
        var (work, scale) = Native.MonitorAt(p);
        _scale = scale;
        int px = (int)Math.Round(Size * scale), edge = (int)((_edge + 14) * scale);
        _center.X = Math.Clamp(p.X, work.Left + edge, Math.Max(work.Left + edge, work.Right - edge));
        _center.Y = Math.Clamp(p.Y, work.Top + edge, Math.Max(work.Top + edge, work.Bottom - edge));
        int x = _center.X - px / 2, y = _center.Y - px / 2;
        // İlk çağrı pencereyi doğru monitöre (DPI) taşır, ikincisi boyutu kesinleştirir.
        Native.SetWindowPos(h, -1, x, y, 0, 0, 0x0001 | 0x0010);
        Native.SetWindowPos(h, -1, x, y, px, px, 0x0010);
    }

    void Animate()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var st = new ScaleTransform(1, 1, C, C);
        _canvas.RenderTransform = st;
        var grow = new DoubleAnimation(0.8, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        _canvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
    }

    /// <summary>Pencere odak almadığı için Esc'i ve dışarı tıklamayı kendimiz izliyoruz.</summary>
    void CheckDismiss()
    {
        if (Native.Down(0x1B)) { Dismiss(); return; }
        if (!Native.Down(1) && !Native.Down(2)) return;
        Native.GetCursorPos(out var p);
        double dx = p.X - _center.X, dy = p.Y - _center.Y;
        if (Math.Sqrt(dx * dx + dy * dy) > (_edge + 8) * _scale) Dismiss();
    }

    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }
}
