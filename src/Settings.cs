using System.Text.Json;

namespace Degisim;

public enum Shortcut { CtrlAlt, CtrlShift, DoubleCtrl }
public enum Quality { High, Balanced, Small }

public sealed class Settings
{
    public Shortcut Shortcut { get; set; } = Shortcut.CtrlAlt;
    public Quality Quality { get; set; } = Quality.Balanced;
    public HashSet<string> Hidden { get; set; } = [];

    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Degisim", "ayarlar.json");

    public static Settings Current { get; private set; } = Load();

    static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        Current = this;
    }

    /// <summary>Seçili kaliteye göre değer: yüksek / dengeli / küçük dosya.</summary>
    public static T Pick<T>(T high, T balanced, T small) =>
        Current.Quality switch { Quality.High => high, Quality.Small => small, _ => balanced };

    public static string ShortcutName => Current.Shortcut switch
    {
        Shortcut.CtrlShift => "Ctrl + Shift", Shortcut.DoubleCtrl => "Ctrl'ye iki kez", _ => "Ctrl + sol Alt",
    };
}
