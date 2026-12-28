using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Degisim;

/// <summary>Koyu pencerelerin ortak parçaları.</summary>
static class Ui
{
    public static Brush B(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
    public static readonly Brush Text = B("#F3F5F8"), Dim = B("#A3ACBA"), Panel = B("#202329"), Field = B("#2C3038"), Accent = B("#4C8DF6"), Bad = B("#FF9A92");

    public static Window Window(string title, double width, UIElement content) => new()
    {
        Title = title, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
        WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Panel, Foreground = Text,
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13,
        Topmost = true, Content = new Border { Padding = new Thickness(20, 16, 20, 18), Child = content },
    };

    public static TextBlock Label(string text, bool head = false) => new()
    {
        Text = text, Foreground = head ? Text : Dim, FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal,
        Margin = new Thickness(0, head ? 14 : 0, 0, 6), TextWrapping = TextWrapping.Wrap,
    };

    public static Button Button(string text, bool primary, Action click)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        border.SetValue(Border.BackgroundProperty, primary ? Accent : Field);
        border.SetValue(Border.PaddingProperty, new Thickness(16, 7, 16, 8));
        var inner = new FrameworkElementFactory(typeof(ContentPresenter));
        inner.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        border.AppendChild(inner);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        foreach (var (prop, opacity) in new[] { (UIElement.IsMouseOverProperty, 0.88), (UIElement.IsKeyboardFocusedProperty, 0.88) })
        {
            var t = new Trigger { Property = prop, Value = true };
            t.Setters.Add(new Setter(UIElement.OpacityProperty, opacity));
            template.Triggers.Add(t);
        }
        var b = new Button
        {
            Content = text, Template = template, Foreground = Text, Cursor = Cursors.Hand, IsDefault = primary,
            IsCancel = !primary, Margin = new Thickness(8, 0, 0, 0), MinWidth = 90,
        };
        b.Click += (_, _) => click();
        return b;
    }

    public static StackPanel Buttons(params Button[] buttons)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        foreach (var b in buttons) p.Children.Add(b);
        return p;
    }

    public static string? AskPassword(string file, bool confirm)
    {
        PasswordBox Box() => new() { Background = Field, Foreground = Text, CaretBrush = Text, BorderThickness = new Thickness(0), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 10) };
        PasswordBox first = Box(), second = Box();
        var error = new TextBlock { Foreground = Bad };
        var stack = new StackPanel();
        Window w = null!;
        string? result = null;
        stack.Children.Add(new TextBlock { Text = file, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 10) });
        stack.Children.Add(Label(confirm ? "Yeni şifre" : "PDF'in şifresi"));
        stack.Children.Add(first);
        if (confirm)
        {
            stack.Children.Add(Label("Şifre (tekrar)"));
            stack.Children.Add(second);
            stack.Children.Add(Label("Şifreyi unutursan bu kopya açılamaz. Orijinal dosyan şifresiz kalır."));
        }
        stack.Children.Add(error);
        stack.Children.Add(Buttons(Button("Vazgeç", false, () => w.Close()), Button(confirm ? "Şifrele" : "Şifreyi kaldır", true, () =>
        {
            if (first.Password.Length == 0) error.Text = "Şifre boş olamaz.";
            else if (confirm && first.Password != second.Password) error.Text = "İki şifre aynı değil.";
            else { result = first.Password; w.Close(); }
        })));
        w = Window(confirm ? "PDF'i şifrele" : "PDF şifresini kaldır", 380, stack);
        w.Loaded += (_, _) => { w.Activate(); first.Focus(); };
        w.ShowDialog();
        return result;
    }

    public static bool Confirm(string title, string message, string yes)
    {
        Window w = null!;
        bool ok = false;
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        stack.Children.Add(Buttons(Button("Vazgeç", false, () => w.Close()), Button(yes, true, () => { ok = true; w.Close(); })));
        w = Window(title, 420, stack);
        w.Loaded += (_, _) => w.Activate();
        w.ShowDialog();
        return ok;
    }
}
