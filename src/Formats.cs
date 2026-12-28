namespace Degisim;

/// <summary>Paneldeki bir dilim. Id aynı zamanda çıktı uzantısıdır.</summary>
public record Target(string Id, string Label, string Description, string Color);

public enum Kind { Unknown, Pdf, Word, Text, Excel, Slides, Image, Gif, Video, Audio }

public static class Formats
{
    static readonly Dictionary<string, Target> All = new Target[]
    {
        new("pdf",  "PDF",   "PDF belgesi",        "#F2554D"),
        new("docx", "Word",  "Word belgesi",       "#4C8DF6"),
        new("xlsx", "Excel", "Excel tablosu",      "#35B871"),
        new("pptx", "PPTX",  "PowerPoint sunusu",  "#F0803C"),
        new("txt",  "TXT",   "Düz metin",          "#9AA7B8"),
        new("rtf",  "RTF",   "Zengin metin",       "#7C93C9"),
        new("odt",  "ODT",   "OpenDocument",       "#3FB6D3"),
        new("csv",  "CSV",   "Virgüllü tablo",     "#6CC070"),
        new("png",  "PNG",   "PNG görsel",         "#A77BF3"),
        new("jpg",  "JPG",   "JPG görsel",         "#F2A93B"),
        new("webp", "WEBP",  "WebP görsel",        "#2FBFA5"),
        new("ico",  "ICO",   "Simge dosyası",      "#E56BB0"),
        new("bmp",  "BMP",   "BMP görsel",         "#8796A8"),
        new("tiff", "TIFF",  "TIFF görsel",        "#6F8FE8"),
        new("mp4",  "MP4",   "MP4 video",          "#5B8DF7"),
        new("mkv",  "MKV",   "MKV video",          "#3FB6D3"),
        new("mov",  "MOV",   "QuickTime video",    "#9AA7B8"),
        new("webm", "WEBM",  "WebM video",         "#2FBFA5"),
        new("gif",  "GIF",   "Hareketli GIF",      "#E56BB0"),
        new("mp3",  "MP3",   "MP3 ses",            "#F2A93B"),
        new("wav",  "WAV",   "WAV ses (kayıpsız)", "#A77BF3"),
        new("m4a",  "M4A",   "AAC ses",            "#F0803C"),
        new("flac", "FLAC",  "FLAC (kayıpsız)",    "#35B871"),
        new("ogg",  "OGG",   "Ogg Vorbis ses",     "#6F8FE8"),
    }.ToDictionary(t => t.Id);

    static readonly Dictionary<Kind, string[]> Inputs = new()
    {
        [Kind.Pdf]    = ["pdf"],
        [Kind.Word]   = ["docx", "doc", "docm", "rtf", "odt"],
        [Kind.Text]   = ["txt", "log", "md"],
        [Kind.Excel]  = ["xlsx", "xls", "xlsm", "xlsb", "ods", "csv"],
        [Kind.Slides] = ["pptx", "ppt", "pptm", "ppsx", "odp"],
        [Kind.Image]  = ["png", "jpg", "jpeg", "jfif", "webp", "bmp", "tif", "tiff", "heic", "heif", "avif", "ico"],
        [Kind.Gif]    = ["gif"],
        [Kind.Video]  = ["mp4", "mkv", "mov", "avi", "webm", "wmv", "flv", "m4v", "mpg", "mpeg", "3gp"],
        [Kind.Audio]  = ["mp3", "wav", "m4a", "flac", "ogg", "opus", "aac", "wma"],
    };

    static readonly Dictionary<Kind, string[]> Outputs = new()
    {
        [Kind.Pdf]    = ["docx", "png", "jpg", "txt"],
        [Kind.Word]   = ["pdf", "docx", "png", "txt", "rtf", "odt"],
        [Kind.Text]   = ["pdf", "docx"],
        [Kind.Excel]  = ["pdf", "xlsx", "csv"],
        [Kind.Slides] = ["pdf", "pptx", "png", "jpg"],
        [Kind.Image]  = ["pdf", "png", "jpg", "webp", "ico", "bmp", "tiff"],
        [Kind.Gif]    = ["mp4", "png", "jpg", "webp", "pdf"],
        [Kind.Video]  = ["mp4", "mp3", "gif", "wav", "mkv", "mov", "webm"],
        [Kind.Audio]  = ["mp3", "wav", "m4a", "flac", "ogg"],
    };

    public static string Ext(string path)
    {
        var e = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return e switch { "jpeg" or "jfif" => "jpg", "tif" => "tiff", _ => e };
    }

    public static Kind KindOf(string path)
    {
        var raw = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        foreach (var (kind, exts) in Inputs) if (exts.Contains(raw)) return kind;
        return Kind.Unknown;
    }

    public static IEnumerable<Target> Everything => All.Values;
    public static Target Get(string id) => All[id];
    public static bool Exists(string id) => All.ContainsKey(id);

    /// <summary>Seçili dosyaların hepsinin dönüşebildiği hedefler.</summary>
    public static List<Target> TargetsFor(IReadOnlyList<string> files)
    {
        List<string>? common = null;
        foreach (var kind in files.Select(KindOf).Distinct())
        {
            if (kind == Kind.Unknown) return [];
            common = common == null ? [.. Outputs[kind]] : common.Where(Outputs[kind].Contains).ToList();
        }
        return (common ?? []).Where(id => files.Any(f => Ext(f) != id) && !Settings.Current.Hidden.Contains(id)).Select(Get).ToList();
    }
}
