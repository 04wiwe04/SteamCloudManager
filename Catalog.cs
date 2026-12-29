global using System.IO;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public sealed record Entry(string Path, long Bytes, long Timestamp, string Sha, int State)
{
    internal bool IsActive => State == 0;
    internal bool CanSelectForDeletion => IsActive && Sha.Length == 40 && Path.Length > 0;
    public string FileName => System.IO.Path.GetFileName(Path);
    public string Size => Catalog.Format(Bytes);
    public string Date => Timestamp is > 0 and < 253402300800
        ? DateTimeOffset.FromUnixTimeSeconds(Timestamp).ToLocalTime().ToString(English ? "MMM d, yyyy HH:mm" : "dd.MM.yy HH:mm", Culture) : "—";
}

public sealed class Section(uint id, string name)
{
    public uint Id { get; } = id;
    public string Name { get; } = name;
    public string Label { get; } = id.ToString();
    public bool HasName { get; } = name != $"App {id}";
    internal Entry[]? ActiveFiles { get; private set; }
    internal string? LiveAccount { get; private set; }
    internal UiText Note { get; private set; } = "";
    internal bool ConfirmedEmpty { get; private set; }
    internal int? LiveCount => ActiveFiles?.Length;
    internal string Size => ActiveFiles == null ? "—" : Catalog.Format(totalBytes);
    private long totalBytes;

    public string Count => Note.Value.Length > 0 ? "!" : LiveCount?.ToString() ?? "—";
    public string Sub => $"AppID {Label}";

    internal void SetFiles(string account, List<Entry> files)
    {
        var active = files.Where(file => file.IsActive).OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        totalBytes = active.Sum(file => file.Bytes);
        ActiveFiles = active;
        ConfirmedEmpty = files.All(file => file.State is 1 or 2);
        LiveAccount = account;
        Note = "";
    }

    internal void MarkUnavailable(UiText? reason = null)
    {
        ActiveFiles = null;
        totalBytes = 0;
        ConfirmedEmpty = false;
        LiveAccount = null;
        Note = reason ?? Text("Требуется повторная проверка", "Refresh required");
    }
}

internal static class Catalog
{
    private static readonly string[] EnglishUnits = ["B", "KB", "MB", "GB", "TB"];
    private static readonly string[] RussianUnits = ["Б", "КБ", "МБ", "ГБ", "ТБ"];

    public static string Format(long bytes)
    {
        double n = bytes;
        int i = 0;
        while (n >= 1024 && i < EnglishUnits.Length - 1) { i++; n /= 1024; }
        return n.ToString("0.##", Culture) + " " + (English ? EnglishUnits : RussianUnits)[i];
    }
}
