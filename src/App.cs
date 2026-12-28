using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Degisim;

static class Program
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", AppName = "Degisim";
    static readonly ToastWindow Toasts = new();
    static RadialWindow? _panel;

    [STAThread]
    static int Main(string[] args)
    {
        // Komut satırı: Degisim.exe --cevir pdf dosya1 [dosya2 ...]
        if (args is ["--cevir", var id, _, ..]) return Convert(id, args[2..]);

        // Test: Degisim.exe --islem op-kucult[:mb|:baş-son] dosya... (şifre DEGISIM_SIFRE ortam değişkeninden)
        if (args is ["--islem", var op, _, ..]) return RunOp(op, args[2..]);

        using var mutex = new Mutex(true, "Degisim.TekKopya", out bool first);
        bool demo = args is ["--panel", _, ..] or ["--ayarlar"] or ["--hakkinda"]; // paneli verilen dosyalarla doğrudan aç
        bool test = Environment.GetEnvironmentVariable("DEGISIM_TEST") == "1"; // çalışan kopyanın yanında deneme
        if (first) DeletePrevious();
        if (!first && !demo && !test)
        {
            MessageBox.Show("Değişim zaten çalışıyor.\n\nBir dosya seç: " + Settings.ShortcutName, "Değişim");
            return 0;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) =>
        {
            Toasts.Add("Beklenmeyen hata", "", "#F2554D").Finish(e.Exception.Message, false, 12);
            e.Handled = true;
        };

        using var tray = Tray(app);
        var hotkey = new HotkeyWatcher();
        hotkey.Pressed += OnHotkey;
        if (!demo) hotkey.Start();

        app.Startup += (_, _) =>
        {
            if (args.Contains("--ayarlar")) SettingsWindow.Show(() => { });
            else if (args.Contains("--hakkinda")) Signature.ShowAbout();
            else if (demo) OpenPanel(args[1..].Select(Path.GetFullPath).ToList());
            else if (!args.Contains("--sessiz"))
                Toasts.Add("Değişim hazır", "", "#4C8DF6").Finish("Dosya seç: " + Settings.ShortcutName, true, 6);
        };
        return app.Run();
    }

    /// <summary>Güncellemede yeniden adlandırılmış eski sürümü temizler.</summary>
    static void DeletePrevious()
    {
        try { File.Delete(Path.Combine(AppContext.BaseDirectory, "Degisim.eski.exe")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static int RunOp(string op, string[] files)
    {
        var parts = op.Split(':');
        var range = parts.Length > 1 ? parts[1].Split('-') : [];
        double Num(int i) => double.Parse(range[i], System.Globalization.CultureInfo.InvariantCulture);
        var args = new OpArgs(Environment.GetEnvironmentVariable("DEGISIM_SIFRE") ?? "",
            range.Length == 1 ? (int)Num(0) : 0, range.Length == 2 ? Num(0) : 0, range.Length == 2 ? Num(1) : 0);
        return Cli(() => Ops.RunAsync(files.Select(Path.GetFullPath).ToList(), parts[0], args, _ => { }, CancellationToken.None));
    }

    static int Convert(string id, string[] files) => Cli(() =>
    {
        var full = files.Select(Path.GetFullPath).ToList();
        if (Formats.TargetsFor(full).All(t => t.Id != id)) throw new ConvertException("Bu dönüşüm desteklenmiyor.");
        return Converter.RunAsync(full, id, _ => { }, CancellationToken.None);
    });

    static int Cli(Func<Task<List<string>>> work)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (IOException) { }
        try
        {
            var results = Task.Run(work).GetAwaiter().GetResult();
            foreach (var r in results) Console.WriteLine(r);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(Converter.Explain(e));
            return 1;
        }
    }

    static void OnHotkey()
    {
        if (_panel != null) { _panel.Dismiss(); return; }
        var files = ExplorerSelection.Get();
        if (files.Count == 0)
            Toasts.Add("Dosya seçili değil", "", "#F2A93B").Finish("Önce bir dosyaya tıkla, sonra " + Settings.ShortcutName + ".", false, 3);
        else OpenPanel(files);
    }

    static string TitleOf(List<string> files) => files.Count == 1 ? Path.GetFileName(files[0]) : files.Count + " dosya";

    static void OpenPanel(List<string> files)
    {
        var targets = Formats.TargetsFor(files);
        var ops = Ops.For(files);
        if (targets.Count + ops.Count == 0)
        {
            Toasts.Add(TitleOf(files), "", "#F2A93B")
                  .Finish(files.Count == 1 ? "Bu dosya için yapılabilecek bir şey yok." : "Bu dosyaların ortak bir hedefi yok.", false, 4);
            return;
        }
        ShowPanel(files, targets, ops, t => Pick(files, t));
    }

    static void ShowPanel(List<string> files, List<Target> targets, List<Target> ops, Action<Target> pick)
    {
        var panel = _panel = new RadialWindow(files, targets, ops, pick);
        panel.Closed += (_, _) => { if (_panel == panel) _panel = null; };
        panel.Show();
    }

    static async void Pick(List<string> files, Target t)
    {
        if (!t.Id.StartsWith("op-"))
        {
            Start(files, t, (p, ct) => Converter.RunAsync(files, t.Id, p, ct));
            return;
        }
        void Go(OpArgs args) => Start(files, t, (p, ct) => Ops.RunAsync(files, t.Id, args, p, ct));
        try
        {
            switch (t.Id)
            {
                case Ops.Shrink when Formats.KindOf(files[0]) == Kind.Video:
                    ShowPanel(files, [.. Ops.VideoSizes], [], size => Go(new OpArgs(LimitMb: int.Parse(size.Id))));
                    break;
                case Ops.Lock or Ops.Unlock:
                    if (Ui.AskPassword(TitleOf(files), t.Id == Ops.Lock) is { } password) Go(new OpArgs(password));
                    break;
                case Ops.Trim:
                    if (await TrimWindow.AskAsync(files[0]) is var (start, end)) Go(new OpArgs(Start: start, End: end));
                    break;
                case Ops.Cutout when !Background.Ready:
                    if (!Ui.Confirm("Arka plan silme", "Bu özellik için bir kez 43 MB'lık yapay zekâ modeli inecek (silueta.onnx, kaynak: github.com/danielgatis/rembg).\n\nSonrasında internet gerekmez, fotoğrafların bilgisayarından çıkmaz.", "İndir ve devam et")) break;
                    Start(files, t, async (p, ct) =>
                    {
                        await Background.DownloadAsync(p, ct);
                        return await Ops.RunAsync(files, t.Id, new OpArgs(), p, ct);
                    });
                    break;
                default: Go(new OpArgs()); break;
            }
        }
        catch (Exception e) { Toasts.Add(TitleOf(files), "", t.Color).Finish(Converter.Explain(e), false, 8); }
    }

    static async void Start(List<string> files, Target target, Func<Action<double>, CancellationToken, Task<List<string>>> work)
    {
        using var cts = new CancellationTokenSource();
        var card = Toasts.Add(TitleOf(files), target.Label + "…", target.Color, cts.Cancel);
        var progress = new Progress<double>(card.Progress);
        try
        {
            var results = await Task.Run(() => work(((IProgress<double>)progress).Report, cts.Token));
            Action copy = target.Id == Ops.Text && results.Count == 1
                ? () => Clipboard.SetText(File.ReadAllText(results[0]))
                : () => { var list = new System.Collections.Specialized.StringCollection(); list.AddRange([.. results]); Clipboard.SetFileDropList(list); };
            card.Finish(results.Count == 1 ? "Hazır: " + Path.GetFileName(results[0]) : results.Count + " dosya hazır.",
                true, 10, results[0], copy);
        }
        catch (OperationCanceledException) { card.Finish("İptal edildi.", false, 2); }
        catch (Exception e) { card.Finish(Converter.Explain(e), false, 12); }
    }

    static Forms.NotifyIcon Tray(Application app)
    {
        var menu = new Forms.ContextMenuStrip();
        var hint = new Forms.ToolStripMenuItem { Enabled = false };
        menu.Items.Add(hint);
        menu.Items.Add(new Forms.ToolStripSeparator());
        var startup = new Forms.ToolStripMenuItem("Windows ile başlat") { CheckOnClick = true };
        startup.Click += (_, _) =>
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (startup.Checked) key.SetValue(AppName, $"\"{Environment.ProcessPath}\" --sessiz");
            else key.DeleteValue(AppName, false);
        };
        menu.Opening += (_, _) =>
        {
            hint.Text = "Dosya seç → " + Settings.ShortcutName;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            startup.Checked = key?.GetValue(AppName) != null;
        };
        menu.Items.Add("Ayarlar…", null, (_, _) => SettingsWindow.Show(() =>
            Toasts.Add("Ayarlar kaydedildi", "", "#4C8DF6").Finish("Kısayol: " + Settings.ShortcutName, true, 4)));
        menu.Items.Add(startup);
        menu.Items.Add("Hakkında", null, (_, _) => Signature.ShowAbout());
        menu.Items.Add("Çıkış", null, (_, _) => app.Shutdown());

        return new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "Değişim",
            ContextMenuStrip = menu, Visible = true,
        };
    }
}
