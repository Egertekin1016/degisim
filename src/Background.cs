using System.Net.Http;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.AI.MachineLearning;

namespace Degisim;

/// <summary>Arka plan silme: silueta (U²-Net) modeli, Windows'un kendi ML motoruyla bilgisayarda çalışır.</summary>
static class Background
{
    const string Url = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/silueta.onnx";
    const string Md5 = "55E59E0D8062D2F5D013F4725EE84782";
    const int N = 320;

    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Degisim");

    static string? ModelPath => new[]
    {
        Environment.GetEnvironmentVariable("DEGISIM_MODEL"), // test için
        Path.Combine(AppContext.BaseDirectory, "silueta.onnx"),
        Path.Combine(Dir, "silueta.onnx"),
    }.FirstOrDefault(File.Exists);

    public static bool Ready => ModelPath != null;

    public static async Task DownloadAsync(Action<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Dir);
        var part = Path.Combine(Dir, "silueta.onnx.part");
        try
        {
            using var http = new HttpClient();
            using var res = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct);
            res.EnsureSuccessStatusCode();
            double total = res.Content.Headers.ContentLength ?? 0;
            await using (var from = await res.Content.ReadAsStreamAsync(ct))
            await using (var to = File.Create(part))
            {
                var buf = new byte[1 << 16];
                long done = 0;
                int n;
                while ((n = await from.ReadAsync(buf, ct)) > 0)
                {
                    await to.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    progress(total > 0 ? done / total : -1);
                }
            }
            string hash;
            await using (var fs = File.OpenRead(part)) hash = System.Convert.ToHexString(await MD5.HashDataAsync(fs, ct));
            if (hash != Md5) throw new ConvertException("İnen model dosyası beklenenle eşleşmedi, silindi.");
            File.Move(part, Path.Combine(Dir, "silueta.onnx"), true);
        }
        catch (HttpRequestException) { throw new ConvertException("Model indirilemedi, internetini kontrol et."); }
        finally { File.Delete(part); }
    }

    /// <summary>Modelin kararsız kaldığı iç bölgeler yarı saydam kalmasın; kenar yumuşaklığı korunur.</summary>
    static float Firm(float a)
    {
        float t = Math.Clamp((a - 0.1f) / 0.5f, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static void Remove(string file, string output, CancellationToken ct)
    {
        var image = new FormatConvertedBitmap(Images.Load(file, false, ct)[0], PixelFormats.Bgra32, null, 0);
        int w = image.PixelWidth, h = image.PixelHeight, stride = w * 4;

        var small = new FormatConvertedBitmap(Images.Resize(Images.Flatten(image), N, N), PixelFormats.Bgr24, null, 0);
        var px = new byte[N * N * 3];
        small.CopyPixels(px, N * 3, 0);
        float max = Math.Max(1f, px.Max());
        float[] mean = [0.485f, 0.456f, 0.406f], std = [0.229f, 0.224f, 0.225f];
        var input = new float[3 * N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                for (int c = 0; c < 3; c++) // piksel BGR, model RGB
                    input[(c * N + y) * N + x] = (px[(y * N + x) * 3 + 2 - c] / max - mean[c]) / std[c];

        float[] mask;
        using (var model = LearningModel.LoadFromFilePath(ModelPath ?? throw new ConvertException("Model dosyası yok.")))
        using (var session = new LearningModelSession(model, new LearningModelDevice(LearningModelDeviceKind.Cpu)))
        {
            var binding = new LearningModelBinding(session);
            binding.Bind(model.InputFeatures[0].Name, TensorFloat.CreateFromArray([1, 3, N, N], input));
            var result = session.Evaluate(binding, "");
            mask = ((TensorFloat)result.Outputs[model.OutputFeatures[0].Name]).GetAsVectorView().Take(N * N).ToArray();
        }
        ct.ThrowIfCancellationRequested();

        float lo = mask.Min(), range = Math.Max(mask.Max() - lo, 1e-6f);
        var cut = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        var row = new byte[stride];
        for (int y = 0; y < h; y++)
        {
            image.CopyPixels(new System.Windows.Int32Rect(0, y, w, 1), row, stride, 0);
            float fy = Math.Clamp((y + 0.5f) * N / h - 0.5f, 0, N - 1);
            int y0 = (int)fy, y1 = Math.Min(y0 + 1, N - 1);
            for (int x = 0; x < w; x++)
            {
                float fx = Math.Clamp((x + 0.5f) * N / w - 0.5f, 0, N - 1);
                int x0 = (int)fx, x1 = Math.Min(x0 + 1, N - 1);
                float tx = fx - x0, ty = fy - y0;
                float a = (mask[y0 * N + x0] * (1 - tx) + mask[y0 * N + x1] * tx) * (1 - ty)
                        + (mask[y1 * N + x0] * (1 - tx) + mask[y1 * N + x1] * tx) * ty;
                row[x * 4 + 3] = (byte)(row[x * 4 + 3] * Firm((a - lo) / range));
            }
            cut.WritePixels(new System.Windows.Int32Rect(0, y, w, 1), row, stride, 0);
        }
        cut.Freeze();
        Images.Save(cut, output, "png");
    }
}
