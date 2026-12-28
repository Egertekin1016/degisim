namespace Degisim;

/// <summary>Kullanıcıya olduğu gibi gösterilecek hata.</summary>
public class ConvertException(string message) : Exception(message);

public static class Converter
{
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase);
    static readonly SemaphoreSlim OfficeLock = new(1, 1);

    /// <summary>Var olan hiçbir dosyanın üstüne yazmayan bir yol ayırır.</summary>
    static string Reserve(string dir, string name, string ext)
    {
        lock (Reserved)
        {
            for (int i = 0; ; i++)
            {
                var p = Path.Combine(dir, name + (i == 0 ? "" : $" ({i})") + ext);
                if (!File.Exists(p) && !Directory.Exists(p) && Reserved.Add(p)) return p;
            }
        }
    }

    /// <summary>Dosyaları dönüştürür, oluşan dosya ya da klasörlerin yolunu döndürür.</summary>
    /// <param name="progress">0-1 arası; süre bilinmiyorsa -1.</param>
    public static async Task<List<string>> RunAsync(IReadOnlyList<string> files, string target,
        Action<double> progress, CancellationToken ct)
    {
        var todo = files.Where(f => Formats.Ext(f) != target).Order(Native.NaturalOrder).ToList();
        var results = new List<string>();

        // Birden fazla görsel -> tek PDF
        if (target == "pdf" && todo.Count > 1 && todo.All(f => Formats.KindOf(f) is Kind.Image or Kind.Gif))
        {
            var name = Path.GetFileNameWithoutExtension(todo[0]) + " (birleşik)";
            results.Add(await Produce(todo[0], name, ".pdf", o =>
                Task.Run(() => Images.ToPdf(todo, o, progress, ct), ct)));
            return results;
        }

        for (int i = 0; i < todo.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            int index = i;
            void Report(double p) => progress(todo.Count == 1 ? p : (index + Math.Max(p, 0)) / todo.Count);
            Report(-1);
            results.Add(await OneAsync(todo[i], target, Report, ct));
        }
        return results;
    }

    public static async Task<string> Produce(string source, string name, string ext, Func<string, Task> work)
    {
        var output = Reserve(Path.GetDirectoryName(source)!, name, ext);
        try
        {
            await work(output);
            if (!File.Exists(output) && !Directory.Exists(output))
                throw new ConvertException("Çıktı dosyası oluşmadı.");
            return output;
        }
        catch
        {
            // Yol bize ayrıldı ve başta yoktu: yalnızca kendi yarım çıktımızı siliyoruz.
            try
            {
                if (File.Exists(output)) File.Delete(output);
                else if (Directory.Exists(output)) Directory.Delete(output, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
        finally { lock (Reserved) Reserved.Remove(output); }
    }

    static Task<string> OneAsync(string file, string target, Action<double> progress, CancellationToken ct)
    {
        if (!File.Exists(file)) throw new ConvertException("Dosya bulunamadı.");
        var name = Path.GetFileNameWithoutExtension(file);
        var kind = Formats.KindOf(file);
        bool raster = target is "png" or "jpg";

        switch (kind)
        {
            case Kind.Pdf when raster:
                return RasterizeAsync(file, file, target, progress, ct);

            case Kind.Word or Kind.Slides when raster:
                return ViaPdfAsync(file, target, progress, ct);

            case Kind.Pdf or Kind.Word or Kind.Text:
                return Produce(file, name, "." + target, async o =>
                {
                    // Şifreli/bozuk PDF'i Word'e vermeden, anlaşılır bir hatayla yakala.
                    if (kind == Kind.Pdf) await PdfRender.OpenAsync(file);
                    await OnOffice(t => Office.Word(file, o, target, t), ct);
                });

            case Kind.Excel:
                return Produce(file, name, "." + target, o => OnOffice(t => Office.Excel(file, o, target, t), ct));

            case Kind.Slides:
                return Produce(file, name, "." + target, o => OnOffice(_ => Office.PowerPoint(file, o, target), ct));

            case Kind.Gif when target == "mp4":
            case Kind.Video or Kind.Audio:
                return Produce(file, name, "." + target, o => Media.ConvertAsync(file, o, target, progress, ct));

            case Kind.Image or Kind.Gif:
                return Produce(file, name, "." + target, o => Task.Run(() =>
                {
                    if (target == "pdf") Images.ToPdf([file], o, progress, ct);
                    else Images.Convert(file, o, target, ct);
                }, ct));

            default: throw new ConvertException("Bu dosya türü desteklenmiyor.");
        }
    }

    static async Task<string> ViaPdfAsync(string file, string target, Action<double> progress, CancellationToken ct)
    {
        using var tmp = new TempDir();
        var pdf = Path.Combine(tmp.Path, "ara.pdf");
        await OnOffice(t =>
        {
            if (Formats.KindOf(file) == Kind.Slides) Office.PowerPoint(file, pdf, "pdf");
            else Office.Word(file, pdf, "pdf", t);
        }, ct);
        return await RasterizeAsync(pdf, file, target, progress, ct);
    }

    /// <summary>Tek sayfa -> tek görsel, çok sayfa -> içinde sayfalar olan klasör.</summary>
    static async Task<string> RasterizeAsync(string pdf, string source, string target,
        Action<double> progress, CancellationToken ct)
    {
        var doc = await PdfRender.OpenAsync(pdf);
        var name = Path.GetFileNameWithoutExtension(source);
        if (doc.PageCount == 1)
            return await Produce(source, name, "." + target, o => PdfRender.PageAsync(doc, 0, o, target, ct));

        return await Produce(source, $"{name} ({target.ToUpperInvariant()})", "", async dir =>
        {
            Directory.CreateDirectory(dir);
            int digits = Math.Max(2, doc.PageCount.ToString().Length);
            for (uint i = 0; i < doc.PageCount; i++)
            {
                ct.ThrowIfCancellationRequested();
                var page = Path.Combine(dir, $"{name} - {(i + 1).ToString("D" + digits)}.{target}");
                await PdfRender.PageAsync(doc, i, page, target, ct);
                progress((i + 1.0) / doc.PageCount);
            }
        });
    }

    /// <summary>Office COM çağrıları STA iş parçacığı ister ve sırayla çalışır.</summary>
    static async Task OnOffice(Action<CancellationToken> action, CancellationToken ct)
    {
        await OfficeLock.WaitAsync(ct);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            try { await OnSta(action, limit.Token); }
            catch (OfficeStalledException) { await OnSta(action, limit.Token); }
        }
        catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch (Exception) when (limit.IsCancellationRequested) { throw new ConvertException("Office yanıt vermedi."); }
        finally
        {
            // Kalan COM başvuruları bırakılmazsa Excel/PowerPoint arka planda açık kalır.
            GC.Collect(); GC.WaitForPendingFinalizers();
            OfficeLock.Release();
        }
    }

    static async Task OnSta(Action<CancellationToken> action, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { action(ct); tcs.SetResult(); }
            catch (Exception e) { tcs.SetException(e); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try { await tcs.Task.WaitAsync(ct); }
        catch (OperationCanceledException)
        {
            // Kapatılan Office'in dosyayı bırakması için kısa bir süre tanı.
            await Task.WhenAny(tcs.Task, Task.Delay(5000, CancellationToken.None));
            throw;
        }
    }

    public static string Explain(Exception e) => e switch
    {
        ConvertException => e.Message,
        OperationCanceledException => "İptal edildi.",
        UnauthorizedAccessException => "Bu klasöre yazma izni yok.",
        System.Runtime.InteropServices.COMException => "Dosya açılamadı: " + e.Message.Trim(),
        _ => e.Message,
    };
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("degisim-").FullName;
    public void Dispose()
    {
        try { Directory.Delete(Path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
