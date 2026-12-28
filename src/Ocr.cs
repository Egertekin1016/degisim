using System.Text;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Degisim;

/// <summary>Windows'un çevrimdışı yazı tanıması.</summary>
static class Ocr
{
    public static async Task RunAsync(string file, string output, Action<double> progress, CancellationToken ct)
    {
        var engine = OcrEngine.TryCreateFromLanguage(new Language("tr")) ?? OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new ConvertException("Windows'ta yazı tanıma dili kurulu değil (Ayarlar > Dil > Türkçe).");
        var text = new StringBuilder();
        if (Formats.KindOf(file) == Kind.Pdf)
        {
            var doc = await PdfRender.OpenAsync(file);
            using var tmp = new TempDir();
            for (uint i = 0; i < doc.PageCount; i++)
            {
                ct.ThrowIfCancellationRequested();
                var png = Path.Combine(tmp.Path, i + ".png");
                await PdfRender.PageAsync(doc, i, png, "png", ct, 200);
                if (i > 0) text.AppendLine().AppendLine();
                await ReadAsync(engine, Images.Load(png, false, ct)[0], text);
                progress((i + 1.0) / doc.PageCount);
            }
        }
        else await ReadAsync(engine, await Task.Run(() => Images.Load(file, false, ct)[0], ct), text);

        if (string.IsNullOrWhiteSpace(text.ToString())) throw new ConvertException("Okunabilir yazı bulunamadı.");
        await File.WriteAllTextAsync(output, text.ToString().Trim() + Environment.NewLine, new UTF8Encoding(true), ct);
    }

    static async Task ReadAsync(OcrEngine engine, BitmapSource image, StringBuilder text)
    {
        int edge = Math.Max(image.PixelWidth, image.PixelHeight);
        // Küçük ekran görüntülerinde büyütmek tanımayı belirgin iyileştirir.
        double k = edge < 1500 ? 2 : Math.Min(1, 6000.0 / edge);
        var scaled = k == 1 ? image : Images.Scale(image, k);
        using var ms = new MemoryStream();
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(Images.Flatten(scaled)));
        enc.Save(ms);
        ms.Position = 0;
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ms.AsRandomAccessStream());
        using var bmp = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        foreach (var line in (await engine.RecognizeAsync(bmp)).Lines) text.AppendLine(line.Text);
    }
}
