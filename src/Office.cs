using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Degisim;

/// <summary>Word / Excel / PowerPoint'i arka planda kullanır. STA iş parçacığında çağrılmalı.</summary>
static class Office
{
    // Şifresiz dosyada yok sayılır; şifreli dosyada görünmez bir parola penceresi yerine hata verdirir.
    const string NoPassword = "\u00A7degisim";
    const int DisableMacros = 3; // msoAutomationSecurityForceDisable

    static dynamic Start(string progId, string name)
    {
        var type = Type.GetTypeFromProgID(progId)
            ?? throw new ConvertException($"Bu dönüşüm için {name} kurulu olmalı.");
        return Activator.CreateInstance(type)!;
    }

    static void Close(dynamic app, Action quit)
    {
        try { quit(); } catch (COMException) { } // iptalde zaten kapatılmış olabilir
        Marshal.FinalReleaseComObject(app);
    }

    public static void Word(string input, string output, string target, CancellationToken ct)
    {
        dynamic app = Start("Word.Application", "Microsoft Word");
        OfficeWatchdog? dog = null;
        try
        {
            // Pencereyi benzersiz başlıkla bul: kullanıcının açık Word'üyle karışmasın.
            var mark = "Degisim-" + Guid.NewGuid().ToString("N");
            app.Caption = mark;
            dog = new OfficeWatchdog(WordWindow(mark), ct);
            using var prompts = Formats.KindOf(input) == Kind.Pdf ? new PdfPromptAccepter() : null;
            app.Visible = false;
            app.DisplayAlerts = 0;
            app.AutomationSecurity = DisableMacros;

            dynamic doc;
            if (Formats.KindOf(input) == Kind.Text)
            {
                // Word'ün kodlama tahmini Türkçe karakterleri bozabiliyor: UTF-16 ara dosya ver.
                using var tmp = new TempDir();
                var txt = Path.Combine(tmp.Path, "metin.txt");
                File.WriteAllText(txt, ReadText(input), Encoding.Unicode);
                doc = app.Documents.Open(FileName: txt, ConfirmConversions: false, ReadOnly: true,
                    AddToRecentFiles: false, Format: 5, Encoding: 1200, Visible: false);
                Finish(app, doc, output, target);
                return;
            }
            doc = app.Documents.Open(FileName: input, ConfirmConversions: false, ReadOnly: true,
                AddToRecentFiles: false, PasswordDocument: NoPassword, Visible: false);
            Finish(app, doc, output, target);
        }
        catch (Exception) when (dog is { Stalled: true }) { throw new OfficeStalledException(); }
        finally
        {
            Close(app, (Action)(() => app.Quit(SaveChanges: 0)));
            dog?.Dispose();
        }
    }

    static IntPtr WordWindow(string mark)
    {
        for (var h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, "OpusApp", null)) != IntPtr.Zero;)
            if (Native.TextOf(h).Contains(mark)) return h;
        return IntPtr.Zero;
    }

    static void Finish(dynamic app, dynamic doc, string output, string target)
    {
        try
        {
            if (target == "pdf") { doc.ExportAsFixedFormat(output, 17); return; }
            if (target == "txt")
            {
                string text = doc.Content.Text;
                if (string.IsNullOrWhiteSpace(text.Trim('\f', '\r', '/', '\u0001')))
                    throw new ConvertException("Metin bulunamadı, belge taranmış görsel olabilir.");
                text = text.Replace("\r\a", "\t").Replace("\a", "").Replace('\v', '\r').Replace('\f', '\r').Replace("\r", "\r\n");
                File.WriteAllText(output, text, new UTF8Encoding(true));
                return;
            }
            int format = target switch { "docx" => 16, "rtf" => 6, "odt" => 23, _ => throw new ConvertException("Desteklenmiyor.") };
            doc.SaveAs2(FileName: output, FileFormat: format, AddToRecentFiles: false);
        }
        finally { doc.Close(SaveChanges: 0); }
    }

    public static void Excel(string input, string output, string target, CancellationToken ct)
    {
        using var tmp = new TempDir();
        dynamic app = Start("Excel.Application", "Microsoft Excel");
        OfficeWatchdog? dog = null;
        try
        {
            app.Visible = false;
            app.DisplayAlerts = false;
            app.AutomationSecurity = DisableMacros;

            dog = new OfficeWatchdog(new IntPtr((int)app.Hwnd), ct);

            dynamic book = Formats.Ext(input) == "csv" ? OpenCsv(app, input, tmp.Path) : app.Workbooks.Open(Filename: input, UpdateLinks: 0, ReadOnly: true,
                Password: NoPassword, IgnoreReadOnlyRecommended: true, AddToMru: false);
            try
            {
                switch (target)
                {
                    case "pdf": book.ExportAsFixedFormat(0, output); break;
                    case "xlsx": book.SaveAs(Filename: output, FileFormat: 51); break;
                    case "csv": book.SaveAs(Filename: output, FileFormat: 62, Local: true); break; // UTF-8, etkin sayfa
                }
            }
            finally { book.Close(false); }
        }
        catch (Exception) when (dog is { Stalled: true }) { throw new OfficeStalledException(); }
        finally
        {
            Close(app, (Action)(() => app.Quit()));
            dog?.Dispose();
        }
    }

    /// <summary>CSV'yi ayracını ve ondalık işaretini açıkça söyleyerek açar;
    /// Excel'in bölge ayarına göre tahmini yanlış sütun ve sayı üretebiliyor.</summary>
    static dynamic OpenCsv(dynamic app, string input, string dir)
    {
        var text = ReadText(input);
        var first = text.Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "";
        char delim = new[] { ',', ';', '\t' }.MaxBy(c => first.Count(x => x == c));
        bool commaDecimal = delim != ',' && Regex.IsMatch(text, @"(^|[;\t""])-?[\d.]*\d,\d+(?=[;\t""\r\n]|$)", RegexOptions.Multiline);

        // OpenText ayraç seçeneklerini .csv uzantısında yok sayar, .txt'de uygular.
        var path = Path.Combine(dir, Path.GetFileNameWithoutExtension(input) + ".txt");
        File.WriteAllText(path, text, new UTF8Encoding(true));
        app.Workbooks.OpenText(Filename: path, Origin: 65001, StartRow: 1, DataType: 1, TextQualifier: 1,
            ConsecutiveDelimiter: false, Tab: delim == '\t', Semicolon: delim == ';', Comma: delim == ',',
            Space: false, Other: false,
            DecimalSeparator: commaDecimal ? "," : ".", ThousandsSeparator: commaDecimal ? "." : ",");
        return app.ActiveWorkbook;
    }

    public static void PowerPoint(string input, string output, string target)
    {
        // PowerPoint tek kopya çalışır: kullanıcı açık tutuyorsa kapatmamalıyız.
        bool wasRunning = Process.GetProcessesByName("POWERPNT").Length > 0;
        dynamic app = Start("PowerPoint.Application", "Microsoft PowerPoint");
        int oldSecurity = app.AutomationSecurity;
        try
        {
            app.AutomationSecurity = DisableMacros;
            dynamic deck = app.Presentations.Open(input, -1, 0, 0);
            try { deck.SaveAs(output, target == "pdf" ? 32 : 24); }
            finally { deck.Close(); }
        }
        finally
        {
            app.AutomationSecurity = oldSecurity;
            if (!wasRunning && app.Presentations.Count == 0) app.Quit();
            Marshal.FinalReleaseComObject(app);
        }
    }

    static string ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && (bytes[0], bytes[1]) is (0xFF, 0xFE) or (0xFE, 0xFF))
            return File.ReadAllText(path); // BOM'dan UTF-16
        try { return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1254).GetString(bytes);
        }
    }
}
