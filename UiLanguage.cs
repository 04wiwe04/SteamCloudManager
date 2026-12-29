using System.Globalization;

namespace SteamCloudManager;

internal readonly record struct UiText(string Russian, string English)
{
    internal string Value => UiLanguage.English ? English ?? "" : Russian ?? "";
    public override string ToString() => Value;
    public static implicit operator UiText(string text) => new(text, text);
    public static implicit operator string(UiText text) => text.Value;
}

internal static class UiLanguage
{
    private static volatile bool english;
    internal static bool English { get => english; set => english = value; }
    internal static CultureInfo Culture => CultureInfo.GetCultureInfo(English ? "en-US" : "ru-RU");

    internal static UiText Text(string russian, string english) => new(russian, english);
    internal static string T(string russian, string english) => Text(russian, english).Value;

    internal static TException Error<TException>(Func<string, TException> create, UiText text) where TException : Exception
    {
        var exception = create(text);
        exception.Data[typeof(UiText)] = text;
        return exception;
    }

    internal static InvalidDataException InvalidData(string ru, string en) => Error(s => new InvalidDataException(s), Text(ru, en));
    internal static InvalidOperationException InvalidOperation(string ru, string en) => Error(s => new InvalidOperationException(s), Text(ru, en));
    internal static TimeoutException Timeout(string ru, string en) => Error(s => new TimeoutException(s), Text(ru, en));

    internal static UiText Message(Exception exception) => exception.Data[typeof(UiText)] is UiText text ? text : exception.Message;
}
