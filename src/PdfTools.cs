using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Degisim;

static class PdfTools
{
    /// <summary>Panelde Şifrele mi Şifre kaldır mı gösterileceğini belirleyen hızlı bakış.</summary>
    public static bool LooksEncrypted(string path)
    {
        try
        {
            const int recall = 0x00400000 | 0x00001000; // OneDrive'da yalnız bulutta: indirtme
            if (((int)File.GetAttributes(path) & recall) != 0) return false;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length > 200_000_000) return false;
            var needle = "/Encrypt"u8;
            var buf = new byte[1 << 20];
            int keep = 0, n;
            while ((n = fs.Read(buf, keep, buf.Length - keep)) > 0)
            {
                var span = buf.AsSpan(0, keep + n);
                if (span.IndexOf(needle) >= 0) return true;
                keep = Math.Min(needle.Length - 1, span.Length);
                span[^keep..].CopyTo(buf);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return false;
    }

    static PdfDocument Open(string path, PdfDocumentOpenMode mode, string? password = null)
    {
        try { return password == null ? PdfReader.Open(path, mode) : PdfReader.Open(path, password, mode); }
        catch (Exception e) when (e is PdfReaderException or InvalidOperationException or NotImplementedException or NotSupportedException
                                    or ArgumentException or FormatException or IndexOutOfRangeException or NullReferenceException or InvalidCastException)
        {
            if (password != null) throw new ConvertException("Şifre yanlış ya da bu PDF açılamıyor.");
            throw new ConvertException(LooksEncrypted(path)
                ? $"{Path.GetFileName(path)} şifreli, önce şifresini kaldır."
                : $"{Path.GetFileName(path)} açılamadı, dosya bozuk olabilir.");
        }
    }

    public static void Merge(IReadOnlyList<string> files, string output, Action<double> progress, CancellationToken ct)
    {
        using var tmp = new TempDir();
        using var result = new PdfDocument();
        for (int i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var path = files[i];
            if (Formats.KindOf(path) != Kind.Pdf)
            {
                var pdf = Path.Combine(tmp.Path, i + ".pdf");
                Images.ToPdf([path], pdf, _ => { }, ct);
                path = pdf;
            }
            using var doc = Open(path, PdfDocumentOpenMode.Import);
            foreach (var page in doc.Pages) result.AddPage(page);
            progress((i + 1.0) / files.Count);
        }
        result.Save(output);
    }

    public static void Split(string file, string dir, Action<double> progress, CancellationToken ct)
    {
        using var doc = Open(file, PdfDocumentOpenMode.Import);
        if (doc.PageCount < 2) throw new ConvertException("Bu PDF zaten tek sayfa.");
        Directory.CreateDirectory(dir);
        var name = Path.GetFileNameWithoutExtension(file);
        int digits = Math.Max(2, doc.PageCount.ToString().Length);
        for (int i = 0; i < doc.PageCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            using var single = new PdfDocument();
            single.AddPage(doc.Pages[i]);
            single.Save(Path.Combine(dir, $"{name} - {(i + 1).ToString("D" + digits)}.pdf"));
            progress((i + 1.0) / doc.PageCount);
        }
    }

    public static void Lock(string file, string output, string password)
    {
        using var doc = Open(file, PdfDocumentOpenMode.Modify);
        doc.SecuritySettings.UserPassword = password;
        doc.SecuritySettings.OwnerPassword = password;
        doc.SecurityHandler.SetEncryptionToV5(true); // AES-256
        doc.Save(output);
    }

    public static void Unlock(string file, string output, string password)
    {
        using var doc = Open(file, PdfDocumentOpenMode.Import, password);
        using var clean = new PdfDocument();
        foreach (var page in doc.Pages) clean.AddPage(page);
        clean.Save(output);
    }

    /// <summary>İçindeki görselleri küçültüp yeniden sıkıştırır; yazılar yazı olarak kalır.</summary>
    public static void Shrink(string file, string output, Action<double> progress, CancellationToken ct)
    {
        using (var doc = Open(file, PdfDocumentOpenMode.Modify))
        {
            var images = doc.Internals.GetAllObjects().OfType<PdfDictionary>()
                .Where(d => d.Stream != null && d.Elements.GetName("/Subtype") == "/Image").ToList();
            for (int i = 0; i < images.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                Recompress(images[i]);
                progress((i + 1.0) / images.Count);
            }
            doc.Options.CompressContentStreams = true;
            doc.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
            doc.Save(output);
        }
        Ops.RequireSmaller(file, output);
    }

    static void Recompress(PdfDictionary image)
    {
        var e = image.Elements;
        // Maske, renk anahtarı ve özel renk eşlemeli görsellere dokunma: bozulabilirler.
        if (e.GetBoolean("/ImageMask") || e.ContainsKey("/Decode") || e.GetObject("/Mask") is PdfArray) return;
        int w = e.GetInteger("/Width"), h = e.GetInteger("/Height");
        if (w < 200 || h < 200 || e.GetInteger("/BitsPerComponent") != 8) return;

        int channels = Channels(e.GetObject("/ColorSpace") ?? e["/ColorSpace"]);
        if (channels == 0) return;

        var filterItem = e["/Filter"];
        var filter = filterItem is PdfArray { Elements.Count: 1 } a ? a.Elements[0].ToString() : filterItem?.ToString();
        var old = image.Stream!.Value;
        BitmapSource source;
        try
        {
            if (filter == "/DCTDecode")
            {
                using var ms = new MemoryStream(old);
                source = BitmapFrame.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            }
            else if (filter is "/FlateDecode" or null)
            {
                var raw = filter == null ? old : image.Stream.UnfilteredValue;
                if (raw.Length != w * h * channels) return;
                source = BitmapSource.Create(w, h, 96, 96, channels == 3 ? PixelFormats.Rgb24 : PixelFormats.Gray8, null, raw, w * channels);
            }
            else return;
        }
        catch (Exception x) when (x is NotSupportedException or FileFormatException or ArgumentException
                                    or InvalidOperationException or System.Runtime.InteropServices.COMException) { return; }

        var small = Images.Encode(Images.Fit(source, 1600), 72);
        if (small.Data.Length >= old.Length * 0.9) return;
        image.Stream.Value = small.Data;
        e.Remove("/DecodeParms");
        e.SetName("/Filter", "/DCTDecode");
        e.SetName("/ColorSpace", "/DeviceRGB");
        e.SetInteger("/Width", small.Width);
        e.SetInteger("/Height", small.Height);
        e.SetInteger("/Length", small.Data.Length);
    }

    static int Channels(PdfItem? cs)
    {
        if (cs is PdfArray arr && arr.Elements.Count >= 2 && arr.Elements[0].ToString() == "/ICCBased")
            return arr.Elements.GetDictionary(1)?.Elements.GetInteger("/N") is (1 or 3) and var n ? n : 0;
        return cs?.ToString() switch { "/DeviceRGB" => 3, "/DeviceGray" => 1, _ => 0 };
    }
}
