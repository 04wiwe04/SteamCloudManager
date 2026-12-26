global using System.IO;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public record Entry(string Path, long Bytes, long Timestamp, string Sha, int State)
{
    public string FileName => System.IO.Path.GetFileName(Path);
    public string Size => Catalog.Format(Bytes);
    public string Date => Timestamp is > 0 and < 253402300800
        ? DateTimeOffset.FromUnixTimeSeconds(Timestamp).ToLocalTime().ToString(English ? "MMM d, yyyy HH:mm" : "dd.MM.yy HH:mm", Culture) : "—";
}

public class Section(uint id, string name)
{
    public uint Id { get; } = id;
    public string Name { get; } = name;
    public string Label => Id.ToString();
    public bool HasName => Name != $"App {Id}";
    public List<Entry>? Live { get; set; }
    public string? LiveAccount { get; set; }
    internal UiText Note { get; set; } = "";
    internal IEnumerable<Entry>? ActiveFiles => Live?.Where(file => file.State == 0);
    public int? LiveCount => ActiveFiles?.Count();
    public bool ConfirmedEmpty => Live is { } files && files.All(file => file.State is 1 or 2);
    public string Count => Note.Value.Length > 0 ? "!" : LiveCount?.ToString() ?? "—";
    public string Size => ActiveFiles is { } files ? Catalog.Format(files.Sum(file => file.Bytes)) : "—";
    public string Sub => $"AppID {Label}";
}

public static class Catalog
{
    private static readonly string[] EnglishUnits = ["B", "KB", "MB", "GB", "TB"];
    private static readonly string[] RussianUnits = ["Б", "КБ", "МБ", "ГБ", "ТБ"];

    public static string Format(long bytes)
    {
        double n = bytes;
        int i = 0;
        while (n >= 1024 && i < 4) { i++; n /= 1024; }
        return n.ToString("0.##", Culture) + " " + (English ? EnglishUnits : RussianUnits)[i];
    }
}

