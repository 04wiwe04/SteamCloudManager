using AngleSharp.Html.Parser;
using static SteamCloudManager.UiLanguage;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace SteamCloudManager;

internal static class CloudIndex
{
    private static readonly Uri Source = new("https://store.steampowered.com/account/remotestorage?l=english");
    private const int PageLimit = 12 * 1024 * 1024;

    internal static async Task<Section[]> ReadAsync(ulong steamId, string accessToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw Error(message => new InvalidOperationException(message), Text("Steam не выдал токен для списка облака.", "Steam did not provide an access token for the cloud list."));

        var cookies = new CookieContainer();
        cookies.Add(Source, new Cookie("steamLoginSecure", $"{steamId}||{accessToken}", "/") { Secure = true, HttpOnly = true });
        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            CookieContainer = cookies,
            AutomaticDecompression = DecompressionMethods.All
        };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(35) };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            using var response = await http.GetAsync(Source, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if ((int)response.StatusCode is >= 300 and < 400 || response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
                throw Error(message => new InvalidOperationException(message), Text("Steam Store отклонил вход для списка облака. Попробуй войти снова.", "Steam Store rejected the cloud sign-in. Please sign in again."));
            if (!response.IsSuccessStatusCode)
                throw Error(message => new InvalidOperationException(message), Text($"Steam Store не вернул список облака · HTTP {(int)response.StatusCode}.", $"Steam Store could not load the cloud list (HTTP {(int)response.StatusCode})."));
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var page = new MemoryStream();
            var buffer = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(buffer, deadline.Token)) != 0)
            {
                if (page.Length + read > PageLimit) throw Error(message => new InvalidDataException(message), Text("Список Steam больше допустимого размера.", "The Steam Cloud page is too large."));
                page.Write(buffer, 0, read);
            }
            return Parse(Encoding.UTF8.GetString(page.GetBuffer(), 0, (int)page.Length), steamId);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Error(message => new TimeoutException(message), Text("Steam Store не ответил вовремя.", "Steam Store timed out."));
        }
    }

    internal static Section[] Parse(string html, ulong steamId)
    {
        using var doc = new HtmlParser().ParseDocument(html);
        var id = Regex.Match(html, """\bg_steamID\s*=\s*['"]?(\d{17,20})\b""",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (id.Success && (!ulong.TryParse(id.Groups[1].Value, out var actual) || actual != steamId))
            throw Error(message => new InvalidDataException(message), Text("Страница списка принадлежит другому аккаунту Steam.", "The cloud page belongs to a different Steam account."));
        if (!id.Success && doc.QuerySelector("#account_pulldown") == null)
            throw Error(message => new InvalidDataException(message), Text("Steam вернул страницу без подтверждённого входа.", "Steam returned an unsigned-in page."));

        var apps = new Dictionary<uint, Section>();
        foreach (var link in doc.QuerySelectorAll("a[href]"))
        {
            if (!Uri.TryCreate(Source, link.GetAttribute("href") ?? "", out var uri) ||
                uri.Scheme != "https" || uri.Host != Source.Host ||
                uri.AbsolutePath.TrimEnd('/') != "/account/remotestorageapp") continue;
            var query = Regex.Match(uri.Query, @"(?:^\?|&)appid=([0-9]+)(?:&|$)");
            if (!query.Success || !uint.TryParse(query.Groups[1].Value, out var appId) || appId == 0)
                throw Error(message => new InvalidDataException(message), Text("На странице Steam обнаружен некорректный AppID.", "The Steam page contains an invalid AppID."));
            var row = link.Closest("tr");
            var name = row?.QuerySelectorAll("td")
                .Where(cell => !cell.Contains(link))
                .Select(cell => cell.TextContent.Trim())
                .FirstOrDefault(text => text.Length > 0) ?? "";
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256)
                name = appId switch { 7 => "Steam Client", 241100 => "Steam Input Configs", _ => $"App {appId}" };
            apps.TryAdd(appId, new Section(appId, name));
        }

        return apps.Values.ToArray();
    }
}
