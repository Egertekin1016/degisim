namespace Degisim;

public record OpArgs(string Password = "", int LimitMb = 0, double Start = 0, double End = 0);

/// <summary>Dış halkadaki işlemler.</summary>
static class Ops
{
    public const string Merge = "op-birlestir", Split = "op-ayir", Shrink = "op-kucult", Lock = "op-sifrele",
        Unlock = "op-sifrekaldir", Text = "op-metin", Cutout = "op-arkaplan", Trim = "op-kirp";

    public static readonly Target[] All =
    [
        new(Merge,  "Birleştir",    "Tek PDF yap",          "#F2554D"),
        new(Split,  "Ayır",         "Sayfa sayfa böl",      "#F0803C"),
        new(Shrink, "Küçült",       "Dosya boyutunu azalt", "#35B871"),
        new(Lock,   "Şifrele",      "Parola koy",           "#A77BF3"),
        new(Unlock, "Şifre kaldır", "Parolayı kaldır",      "#A77BF3"),
        new(Text,   "Metni al",     "Yazıyı tanı (OCR)",    "#4C8DF6"),
        new(Cutout, "Arkayı sil",   "Saydam PNG yap",       "#E56BB0"),
        new(Trim,   "Kırp",         "Bir bölümünü kes",     "#F2A93B"),
    ];

    public static readonly Target[] VideoSizes =
    [
        new("16", "16 MB",  "WhatsApp videosu", "#35B871"),
        new("25", "25 MB",  "E-posta eki",      "#4C8DF6"),
        new("50", "50 MB",  "Daha net",         "#A77BF3"),
        new("100", "100 MB", "En net",          "#F2A93B"),
    ];

    public static List<Target> For(IReadOnlyList<string> files)
    {
        var kinds = files.Select(Formats.KindOf).ToList();
        bool pdf = kinds.All(k => k == Kind.Pdf), image = kinds.All(k => k == Kind.Image);
        bool encrypted = pdf && files.Any(PdfTools.LooksEncrypted);
        var ids = new List<string>();
        if (files.Count > 1 && !encrypted && kinds.Contains(Kind.Pdf) && kinds.All(k => k is Kind.Pdf or Kind.Image)) ids.Add(Merge);
        if (pdf && encrypted) ids.Add(Unlock);
        if (pdf && !encrypted)
        {
            if (files.Count == 1) ids.Add(Split);
            ids.AddRange([Shrink, Text, Lock]);
        }
        if (image) ids.AddRange([Shrink, Text, Cutout]);
        if (kinds.All(k => k == Kind.Video)) ids.Add(Shrink);
        if (files.Count == 1 && kinds[0] is Kind.Video or Kind.Audio && files.Count == 1) ids.Add(Trim);
        return ids.Where(i => !Settings.Current.Hidden.Contains(i)).Select(i => All.First(t => t.Id == i)).ToList();
    }

    public static async Task<List<string>> RunAsync(IReadOnlyList<string> files, string op, OpArgs args,
        Action<double> progress, CancellationToken ct)
    {
        if (op == Merge)
        {
            var sorted = files.Order(Native.NaturalOrder).ToList();
            return [await Converter.Produce(sorted[0], Name(sorted[0]) + " (birleşik)", ".pdf",
                o => Task.Run(() => PdfTools.Merge(sorted, o, progress, ct), ct))];
        }
        var results = new List<string>();
        for (int i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            int index = i;
            void Report(double p) => progress(files.Count == 1 ? p : (index + Math.Max(p, 0)) / files.Count);
            Report(-1);
            results.Add(await OneAsync(files[i], op, args, Report, ct));
        }
        return results;
    }

    static string Name(string f) => Path.GetFileNameWithoutExtension(f);

    static Task<string> OneAsync(string f, string op, OpArgs args, Action<double> progress, CancellationToken ct)
    {
        Task<string> Do(string suffix, string ext, Action<string> work) =>
            Converter.Produce(f, Name(f) + suffix, ext, o => Task.Run(() => work(o), ct));

        switch (op)
        {
            case Split: return Do(" (sayfalar)", "", o => PdfTools.Split(f, o, progress, ct));
            case Lock: return Do(" (şifreli)", ".pdf", o => PdfTools.Lock(f, o, args.Password));
            case Unlock: return Do(" (şifresiz)", ".pdf", o => PdfTools.Unlock(f, o, args.Password));
            case Text: return Converter.Produce(f, Name(f) + " (metin)", ".txt", o => Ocr.RunAsync(f, o, progress, ct));
            case Cutout: return Do(" (arka plansız)", ".png", o => Background.Remove(f, o, ct));
            case Trim: return Converter.Produce(f, Name(f) + " (kırpılmış)", "." + Media.TrimExt(f),
                o => Media.TrimAsync(f, o, args.Start, args.End, progress, ct));
            case Shrink when Formats.KindOf(f) == Kind.Pdf:
                return Do(" (küçük)", ".pdf", o => PdfTools.Shrink(f, o, progress, ct));
            case Shrink when Formats.KindOf(f) == Kind.Video:
                return Converter.Produce(f, $"{Name(f)} ({args.LimitMb} MB)", ".mp4",
                    o => Media.ShrinkAsync(f, o, args.LimitMb, progress, ct));
            case Shrink:
                var image = Images.Load(f, false, ct)[0];
                bool alpha = Images.HasAlpha(image);
                return Do(" (küçük)", alpha ? ".png" : ".jpg", o =>
                {
                    var small = Images.Fit(image, 1920);
                    if (alpha) Images.Save(small, o, "png");
                    else File.WriteAllBytes(o, Images.Encode(small, 78).Data);
                    RequireSmaller(f, o);
                });
            default: throw new ConvertException("Bilinmeyen işlem.");
        }
    }

    public static void RequireSmaller(string before, string after)
    {
        if (new FileInfo(after).Length > new FileInfo(before).Length * 0.97)
            throw new ConvertException("Bu dosya zaten yeterince küçük.");
    }
}
