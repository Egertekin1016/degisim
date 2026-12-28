using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Degisim;

/// <summary>Video ve ses işleri: ffmpeg.</summary>
static partial class Media
{
    static string? _ffmpeg;

    static string? FindFfmpeg()
    {
        var dirs = new List<string> { AppContext.BaseDirectory };
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
        dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links"));
        return dirs.Where(d => Path.IsPathFullyQualified(d.Trim('"')))
                   .Select(d => Path.Combine(d.Trim('"'), "ffmpeg.exe")).FirstOrDefault(File.Exists);
    }

    [GeneratedRegex(@"Duration: (\d+):(\d+):(\d+\.?\d*)")]
    private static partial Regex DurationRegex();

    public static Task ConvertAsync(string input, string output, string target, Action<double> progress, CancellationToken ct) =>
        RunAsync(["-i", input, .. Codec(target), output], progress, ct);

    static string S(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

    public static string TrimExt(string file) => Formats.KindOf(file) == Kind.Audio
        ? Path.GetExtension(file).TrimStart('.').ToLowerInvariant()
        : Formats.Ext(file) is ("mp4" or "mkv" or "mov" or "webm") and var e ? e : "mp4";

    public static Task TrimAsync(string input, string output, double start, double end, Action<double> progress, CancellationToken ct)
    {
        if (end - start < 0.1) throw new ConvertException("Bitiş, başlangıçtan sonra olmalı.");
        // Seste yeniden sıkıştırmadan kes; flac başlığı süreyi taşıdığı için yeniden yazılmalı.
        string[] codec = Formats.KindOf(input) != Kind.Audio ? Codec(TrimExt(input))
            : ["-map", "0:a:0", "-c:a", Formats.Ext(input) == "flac" ? "flac" : "copy"];
        return RunAsync(["-ss", S(start), "-i", input, "-t", S(end - start), .. codec, output], progress, ct, end - start);
    }

    /// <summary>Videoyu verilen boyutun altına iki geçişli kodlamayla sığdırır.</summary>
    public static async Task ShrinkAsync(string input, string output, int mb, Action<double> progress, CancellationToken ct)
    {
        long limit = mb * 1024L * 1024;
        if (new FileInfo(input).Length <= limit) throw new ConvertException($"Bu video zaten {mb} MB'tan küçük.");
        double duration = await DurationAsync(input, ct);
        if (duration <= 0) throw new ConvertException("Videonun süresi okunamadı.");
        double total = limit * 8 * 0.94 / duration / 1000, audio = total > 700 ? 128 : 64, video = total - audio;
        if (video < 80) throw new ConvertException($"Bu video {mb} MB'a sığmayacak kadar uzun, daha büyük bir boyut seç.");
        video = Math.Min(video, 12000);
        int side = video < 700 ? 480 : video < 2000 ? 720 : 1080;
        string k = $"min(1,{side}/min(iw,ih))";
        string[] common = ["-map", "0:v:0", "-vf", $"scale='trunc(iw*{k}/2)*2':'trunc(ih*{k}/2)*2'",
            "-c:v", "libx264", "-preset", "medium", "-b:v", S(video) + "k", "-pix_fmt", "yuv420p"];
        using var tmp = new TempDir();
        var log = Path.Combine(tmp.Path, "gecis");
        await RunAsync(["-i", input, .. common, "-pass", "1", "-passlogfile", log, "-an", "-f", "null", "NUL"],
            p => progress(p * 0.4), ct);
        await RunAsync(["-i", input, .. common, "-pass", "2", "-passlogfile", log, "-map", "0:a:0?", "-c:a", "aac",
            "-b:a", S(audio) + "k", "-movflags", "+faststart", output], p => progress(0.4 + p * 0.6), ct);
        if (new FileInfo(output).Length > limit) throw new ConvertException($"{mb} MB'a sığdırılamadı, daha büyük bir boyut seç.");
    }

    public static async Task<double> DurationAsync(string input, CancellationToken ct)
    {
        double found = 0;
        await RunAsync(["-i", input, "-map", "0", "-c", "copy", "-t", "0.01", "-f", "null", "NUL"], null, ct, 0, d => found = d);
        return found;
    }

    /// <summary>Önizleme: videoda o andaki kare, seste dalga biçimi.</summary>
    public static Task FrameAsync(string input, double at, string png, CancellationToken ct) =>
        RunAsync(["-ss", S(at), "-i", input, "-frames:v", "1", "-vf", "scale=480:-2", png], null, ct);
    public static Task WaveAsync(string input, string png, CancellationToken ct) =>
        RunAsync(["-i", input, "-filter_complex", "[0:a:0]aformat=channel_layouts=mono,showwavespic=s=1200x160:scale=sqrt:colors=#F2A93B", "-frames:v", "1", png], null, ct);

    static string[] Codec(string target)
    {
        string aac = Settings.Pick("256k", "192k", "128k");
        const string even = "scale=trunc(iw/2)*2:trunc(ih/2)*2";
        string[] x264 = ["-map", "0:v:0", "-map", "0:a:0?", "-vf", even, "-c:v", "libx264", "-preset", "medium",
                         "-crf", Settings.Pick("17", "20", "27"), "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", aac];
        return target switch
        {
            "mp4" or "mov" => [.. x264, "-movflags", "+faststart"],
            "mkv" => x264,
            "webm" => ["-map", "0:v:0", "-map", "0:a:0?", "-c:v", "libvpx-vp9", "-crf", Settings.Pick("26", "32", "40"), "-b:v", "0",
                       "-deadline", "good", "-cpu-used", "4", "-row-mt", "1", "-pix_fmt", "yuv420p", "-c:a", "libopus", "-b:a", "128k"],
            "gif" => ["-an", "-filter_complex",
                      "[0:v:0]fps=12,scale='min(480,iw)':-2:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse"],
            "mp3" => ["-map", "0:a:0", "-c:a", "libmp3lame", "-q:a", Settings.Pick("0", "2", "6")],
            "wav" => ["-map", "0:a:0", "-c:a", "pcm_s16le"],
            "m4a" => ["-map", "0:a:0", "-c:a", "aac", "-b:a", aac],
            "flac" => ["-map", "0:a:0", "-c:a", "flac"],
            "ogg" => ["-map", "0:a:0", "-c:a", "libvorbis", "-q:a", Settings.Pick("8", "6", "3")],
            _ => throw new ConvertException("Bu dönüşüm desteklenmiyor."),
        };
    }

    public static async Task RunAsync(string[] args, Action<double>? progress, CancellationToken ct,
        double knownDuration = 0, Action<double>? onDuration = null)
    {
        _ffmpeg ??= FindFfmpeg() ?? throw new ConvertException(
            "ffmpeg bulunamadı. Terminalde şunu çalıştır: winget install Gyan.FFmpeg");

        var psi = new ProcessStartInfo(_ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in (string[])["-hide_banner", "-nostdin", "-n", "-progress", "pipe:1", "-nostats", .. args])
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi)!;
        using var kill = ct.Register(() => { try { p.Kill(true); } catch (InvalidOperationException) { } });

        double duration = knownDuration;
        var log = new List<string>();
        async Task ReadErrors()
        {
            while (await p.StandardError.ReadLineAsync() is { } line)
            {
                var m = DurationRegex().Match(line);
                if (m.Success && duration == 0)
                {
                    duration = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60
                             + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                    onDuration?.Invoke(duration);
                }
                log.Add(line);
            }
        }
        async Task ReadProgress()
        {
            while (await p.StandardOutput.ReadLineAsync() is { } line)
                if (duration > 0 && line.StartsWith("out_time_us=") && long.TryParse(line[12..], out var us))
                    progress?.Invoke(Math.Clamp(us / 1e6 / duration, 0, 1));
        }
        await Task.WhenAll(ReadErrors(), ReadProgress());
        await p.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();

        if (p.ExitCode != 0)
        {
            if (log.Any(l => l.Contains("matches no streams")))
                throw new ConvertException(args.Contains("0:a:0") ? "Bu dosyada ses yok." : "Bu dosyada görüntü yok.");
            throw new ConvertException("ffmpeg hatası: " + (log.LastOrDefault(l => l.Trim().Length > 0) ?? "bilinmiyor"));
        }
    }
}
