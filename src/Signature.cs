using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Degisim;

/// <summary>Bu uygulamayı Ege Ertekin yaptı.</summary>
static class Signature
{
    public const string Author = "Ege Ertekin";

    public static string Version => typeof(Signature).Assembly.GetName().Version?.ToString(3) ?? "";

    public static void ShowAbout()
    {
        Window w = null!;
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!)
        {
            var image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            stack.Children.Add(new Image { Source = image, Width = 48, Height = 48, Margin = new Thickness(0, 4, 0, 10) });
        }
        void Line(string text, double size, bool bold, double gap) => stack.Children.Add(new TextBlock
        {
            Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = bold ? Ui.Text : Ui.Dim, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, gap),
        });
        Line("Değişim", 20, true, 2);
        Line("Sürüm " + Version, 12, false, 12);
        Line(Author + " tarafından yapıldı", 14, true, 12);
        Line("© 2026 " + Author + " · MIT lisansı", 12, false, 0);
        stack.Children.Add(Ui.Buttons(Ui.Button("Kapat", true, () => w.Close())));
        w = Ui.Window("Değişim hakkında", 340, stack);
        w.Loaded += (_, _) => w.Activate();
        w.Show();
    }
}
