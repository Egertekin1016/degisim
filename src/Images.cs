using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Degisim;

static class Images
{
    public static void Convert(string input, string output, string target, CancellationToken ct)
    {
        var image = Load(input, false, ct)[0];
        if (target == "webp")
        {
            using var tmp = new TempDir();
            var png = Path.Combine(tmp.Path, "ara.png");
            Save(image, png, "png");
            Media.RunAsync(["-i", png, "-c:v", "libwebp", "-quality", Settings.Pick("94", "88", "72"), output], null, ct).GetAwaiter().GetResult();
        }
        else if (target == "ico") SaveIco(image, output);
        else Save(image, output, target);
    }

    public static List<BitmapSource> Load(string path, bool allPages, CancellationToken ct)
    {
        try { return Decode(path, allPages); }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException
                                    or OverflowException or System.Runtime.InteropServices.COMException)
        {
            // Windows'ta kodlayıcısı yoksa (ör. webp/avif) ffmpeg ile dene.
            using var tmp = new TempDir();
            var png = Path.Combine(tmp.Path, "ara.png");
            try { Media.RunAsync(["-i", path, "-frames:v", "1", png], null, ct).GetAwaiter().GetResult(); }
            catch (ConvertException) { throw new ConvertException("Görsel açılamadı, dosya bozuk ya da desteklenmiyor."); }
            return Decode(png, false);
        }
    }

    static List<BitmapSource> Decode(string path, bool allPages)
    {
        using var fs = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        // Ico içinde birden çok boy bulunur: en büyüğü al.
        IEnumerable<BitmapFrame> frames = decoder is IconBitmapDecoder
            ? decoder.Frames.OrderByDescending(f => f.PixelWidth).Take(1)
            : allPages && decoder is TiffBitmapDecoder ? decoder.Frames : decoder.Frames.Take(1);
        return frames.Select(f => Upright(f, decoder)).ToList();
    }

    /// <summary>Telefon fotoğraflarının EXIF yön bilgisini uygular.</summary>
    static BitmapSource Upright(BitmapFrame frame, BitmapDecoder decoder)
    {
        BitmapSource result = frame;
        if (decoder is JpegBitmapDecoder or TiffBitmapDecoder)
        {
            int o = 1;
            try { if ((frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") is ushort v) o = v; }
            catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException) { }
            var m = o switch
            {
                2 => new Matrix(-1, 0, 0, 1, 0, 0),
                3 => new Matrix(-1, 0, 0, -1, 0, 0),
                4 => new Matrix(1, 0, 0, -1, 0, 0),
                5 => new Matrix(0, 1, 1, 0, 0, 0),
                6 => new Matrix(0, 1, -1, 0, 0, 0),
                7 => new Matrix(0, -1, -1, 0, 0, 0),
                8 => new Matrix(0, -1, 1, 0, 0, 0),
                _ => Matrix.Identity,
            };
            if (!m.IsIdentity) result = new TransformedBitmap(frame, new MatrixTransform(m));
        }
        result.Freeze();
        return result;
    }

    public static BitmapSource Scale(BitmapSource src, double k) =>
        Resize(src, Math.Max(1, (int)Math.Round(src.PixelWidth * k)), Math.Max(1, (int)Math.Round(src.PixelHeight * k)));

    /// <summary>Fant süzgeciyle kaliteli yeniden boyutlandırma.</summary>
    public static BitmapSource Resize(BitmapSource src, int w, int h)
    {
        // Pbgra32: saydam piksellerin rengi kenarlara sızmasın.
        var group = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.Fant);
        group.Children.Add(new ImageDrawing(src, new Rect(0, 0, w, h)));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) dc.DrawDrawing(group);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    public static BitmapSource Fit(BitmapSource src, int edge)
    {
        int max = Math.Max(src.PixelWidth, src.PixelHeight);
        return max <= edge ? src : Scale(src, (double)edge / max);
    }

    public static (byte[] Data, int Width, int Height) Encode(BitmapSource src, int quality)
    {
        var enc = new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(Flatten(src)));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return (ms.ToArray(), src.PixelWidth, src.PixelHeight);
    }

    public static bool HasAlpha(BitmapSource src)
    {
        var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var row = new byte[bgra.PixelWidth * 4];
        for (int y = 0; y < bgra.PixelHeight; y++)
        {
            bgra.CopyPixels(new Int32Rect(0, y, bgra.PixelWidth, 1), row, row.Length, 0);
            for (int i = 3; i < row.Length; i += 4) if (row[i] != 255) return true;
        }
        return false;
    }

    /// <summary>Saydamlığı beyaz zemine oturtur (JPG ve PDF saydamlık taşımaz).</summary>
    public static BitmapSource Flatten(BitmapSource src)
    {
        var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
        var row = new byte[stride];
        var result = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr24, null);
        var line = new byte[w * 3];
        for (int y = 0; y < h; y++)
        {
            bgra.CopyPixels(new Int32Rect(0, y, w, 1), row, stride, 0);
            for (int x = 0, s = 0, d = 0; x < w; x++, s += 4)
            {
                int a = row[s + 3];
                for (int c = 0; c < 3; c++) line[d++] = (byte)((row[s + c] * a + 255 * (255 - a) + 127) / 255);
            }
            result.WritePixels(new Int32Rect(0, y, w, 1), line, w * 3, 0);
        }
        result.Freeze();
        return result;
    }

    public static void Save(BitmapSource image, string output, string target)
    {
        BitmapEncoder encoder = target switch
        {
            "jpg" => new JpegBitmapEncoder { QualityLevel = Settings.Pick(96, 92, 75) },
            "bmp" => new BmpBitmapEncoder(),
            "tiff" => new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw },
            _ => new PngBitmapEncoder(),
        };
        encoder.Frames.Add(BitmapFrame.Create(target is "jpg" or "bmp" ? Flatten(image) : image, null, null, null));
        using var fs = File.Create(output);
        encoder.Save(fs);
    }

    static void SaveIco(BitmapSource image, string output)
    {
        int[] sizes = [256, 128, 64, 48, 32, 16];
        var blobs = sizes.Select(s =>
        {
            double k = Math.Min((double)s / image.PixelWidth, (double)s / image.PixelHeight);
            double w = Math.Max(1, image.PixelWidth * k), h = Math.Max(1, image.PixelHeight * k);
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen()) dc.DrawImage(image, new Rect((s - w) / 2, (s - h) / 2, w, h));
            var rtb = new RenderTargetBitmap(s, s, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }).ToList();

        using var bw = new BinaryWriter(File.Create(output));
        bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            bw.Write((byte)(sizes[i] % 256)); bw.Write((byte)(sizes[i] % 256));
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)32);
            bw.Write(blobs[i].Length); bw.Write(offset);
            offset += blobs[i].Length;
        }
        foreach (var b in blobs) bw.Write(b);
    }

    /// <summary>Her görsel, kendi oranında (uzun kenarı A4 boyu) bir PDF sayfası olur.</summary>
    public static void ToPdf(IReadOnlyList<string> files, string output, Action<double> progress, CancellationToken ct)
    {
        using var fs = File.Create(output);
        var offsets = new SortedDictionary<int, long>();
        var pages = new List<int>();
        int next = 3; // 1: katalog, 2: sayfa listesi

        void Text(string s) => fs.Write(Encoding.ASCII.GetBytes(s));
        void Begin(int id) { offsets[id] = fs.Position; Text($"{id} 0 obj\n"); }
        static string N(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

        Text("%PDF-1.4\n%");
        fs.Write([0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);

        for (int i = 0; i < files.Count; i++)
        {
            foreach (var image in Load(files[i], true, ct))
            {
                ct.ThrowIfCancellationRequested();
                var enc = new JpegBitmapEncoder { QualityLevel = Settings.Pick(96, 93, 78) };
                enc.Frames.Add(BitmapFrame.Create(Flatten(image)));
                using var ms = new MemoryStream();
                enc.Save(ms);

                double k = 842.0 / Math.Max(image.PixelWidth, image.PixelHeight);
                string w = N(image.PixelWidth * k), h = N(image.PixelHeight * k);
                int img = next++, content = next++, page = next++;

                Begin(img);
                Text($"<</Type/XObject/Subtype/Image/Width {image.PixelWidth}/Height {image.PixelHeight}" +
                     $"/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/DCTDecode/Length {ms.Length}>>\nstream\n");
                ms.Position = 0; ms.CopyTo(fs);
                Text("\nendstream\nendobj\n");

                var draw = $"q {w} 0 0 {h} 0 0 cm /I Do Q";
                Begin(content);
                Text($"<</Length {draw.Length}>>\nstream\n{draw}\nendstream\nendobj\n");

                Begin(page);
                Text($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {w} {h}]/Contents {content} 0 R" +
                     $"/Resources<</XObject<</I {img} 0 R>>>>>>\nendobj\n");
                pages.Add(page);
            }
            progress((i + 1.0) / files.Count);
        }

        Begin(1); Text("<</Type/Catalog/Pages 2 0 R>>\nendobj\n");
        Begin(2); Text($"<</Type/Pages/Count {pages.Count}/Kids[{string.Join(" ", pages.Select(p => $"{p} 0 R"))}]>>\nendobj\n");
        long xref = fs.Position;
        Text($"xref\n0 {next}\n0000000000 65535 f \n");
        foreach (var o in offsets.Values) Text($"{o:D10} 00000 n \n");
        Text($"trailer\n<</Size {next}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");
    }
}
