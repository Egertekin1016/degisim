using System.Windows;
using System.Windows.Controls;

namespace Degisim;

static class SettingsWindow
{
    static Window? _open;

    public static void Show(Action saved)
    {
        if (_open != null) { _open.Activate(); return; }
        var now = Settings.Current;
        var stack = new StackPanel();

        List<RadioButton> Choices(string title, string group, int selected, params string[] options)
        {
            stack.Children.Add(Ui.Label(title, true));
            var list = options.Select((o, i) => new RadioButton
            {
                Content = o, GroupName = group, IsChecked = i == selected, Foreground = Ui.Text, Margin = new Thickness(0, 3, 0, 3),
            }).ToList();
            foreach (var r in list) stack.Children.Add(r);
            return list;
        }
        List<(string Id, CheckBox Box)> Checks(string title, IEnumerable<Target> targets)
        {
            stack.Children.Add(Ui.Label(title, true));
            var wrap = new WrapPanel();
            var list = targets.Select(t => (t.Id, new CheckBox
            {
                Content = t.Label, IsChecked = !now.Hidden.Contains(t.Id), Foreground = Ui.Text, Width = 100, Margin = new Thickness(0, 3, 0, 3),
            })).ToList();
            foreach (var (_, box) in list) wrap.Children.Add(box);
            stack.Children.Add(wrap);
            return list;
        }

        var keys = Choices("Kısayol", "kisayol", (int)now.Shortcut, "Ctrl + sol Alt", "Ctrl + Shift (bırakınca açılır)", "Ctrl'ye art arda iki kez bas");
        var quality = Choices("Kalite", "kalite", (int)now.Quality, "Yüksek (büyük dosya)", "Dengeli", "Küçük dosya");
        var checks = Checks("Görünecek dönüşümler", Formats.Everything);
        checks.AddRange(Checks("Görünecek işlemler", Ops.All));

        stack.Children.Add(Ui.Buttons(Ui.Button("Vazgeç", false, () => _open!.Close()), Ui.Button("Kaydet", true, () =>
        {
            new Settings
            {
                Shortcut = (Shortcut)keys.FindIndex(r => r.IsChecked == true),
                Quality = (Quality)quality.FindIndex(r => r.IsChecked == true),
                Hidden = checks.Where(c => c.Box.IsChecked != true).Select(c => c.Id).ToHashSet(),
            }.Save();
            _open!.Close();
            saved();
        })));
        _open = Ui.Window("Değişim ayarları", 460, stack);
        _open.Topmost = false;
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }
}
