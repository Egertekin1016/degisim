using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Degisim;

/// <summary>Windows'un kendi PDF motoruyla sayfa -> görsel.</summary>
static class PdfRender
{
    public static async Task<PdfDocument> OpenAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            return await PdfDocument.LoadFromFileAsync(file);
        }
        catch (Exception e)
        {
            throw new ConvertException((uint)e.HResult is 0x8007052B or 0x80048040
                ? "PDF şifreli, önce şifresini kaldır." : "PDF açılamadı, dosya bozuk olabilir.");
        }
    }

    public static async Task PageAsync(PdfDocument doc, uint index, string output, string target, CancellationToken ct, int dpi = 0)
    {
        if (dpi == 0) dpi = Settings.Pick(300, 200, 120);
        using var page = doc.GetPage(index);
        using var ras = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(ras, new PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Clamp(page.Size.Width * dpi / 96, 1, 8000)
        });
        ras.Seek(0);
        using var stream = ras.AsStreamForRead();
        await Task.Run(() =>
        {
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Images.Save(frame, output, target);
        }, ct);
    }
}
