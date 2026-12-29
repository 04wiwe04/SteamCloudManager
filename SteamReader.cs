using SteamKit2;
using static SteamCloudManager.UiLanguage;
using SteamKit2.Authentication;
using SteamKit2.Internal;

namespace SteamCloudManager;

internal sealed class SteamReader
{
    internal sealed record SessionLogin(string AccountId, string AccountName, string Token);

    private sealed class SavedLoginRejectedException : Exception { }
    private volatile SessionLogin? cached;

    private SessionLogin? LoginFor(string? expected)
    {
        var login = cached;
        return expected == null || login?.AccountId == expected ? login : null;
    }

    private readonly WindowsSteamLogin storage = new();

    internal bool RememberOnThisPc { get; set; }
    internal void RestoreLogin()
    {
        if (storage.Load() is not { } saved) return;
        cached = saved;
        RememberOnThisPc = true;
    }

    internal void SignOut()
    {
        storage.Forget();
        cached = null;
        RememberOnThisPc = false;
    }

    internal bool HasSavedLogin => cached != null;

    internal sealed class ReadRejected(EResult result, string title) : InvalidOperationException(T($"{title} · Steam не вернул список · {result}", $"{title} · Steam did not return the file list · {result}"))
    {
        internal EResult Result { get; } = result;
    }

    internal static async Task<List<Entry>> ReadFiles(Cloud cloud, Section app, CancellationToken ct)
    {
        var response = await cloud.GetAppFileChangelist(new CCloud_GetAppFileChangelist_Request
        { appid = app.Id }).ToTask().WaitAsync(TimeSpan.FromSeconds(20), ct);
        if (response.Result != EResult.OK)
            throw new ReadRejected(response.Result, $"{app.Name} (AppID {app.Id})");
        return Decode(response.Body);
    }

    internal static List<Entry> Decode(CCloud_GetAppFileChangelist_Response data)
    {
        if (data.is_only_delta) throw InvalidData("Сервер прислал только изменения", "Steam returned a partial file list.");
        var files = new List<Entry>(data.files.Count);
        foreach (var f in data.files)
        {
            var prefix = "";
            if (f.ShouldSerializepath_prefix_index())
            {
                if (f.path_prefix_index >= data.path_prefixes.Count) throw InvalidData("Неизвестный префикс", "Steam returned an unknown path prefix.");
                prefix = data.path_prefixes[(int)f.path_prefix_index];
            }
            if (string.IsNullOrEmpty(f.file_name)) throw InvalidData("Пустое имя файла", "Steam returned an empty filename.");
            string full = prefix + f.file_name;
            files.Add(new Entry(full, f.raw_file_size, (long)f.time_stamp, Convert.ToHexString(f.sha_file ?? []), (int)f.persist_state));
        }
        return files;
    }

    internal Task<(Section[] Sections, string Account)> Scan(Action<string?> qr, Action<UiText> info, CancellationToken cancel) =>
        RunSession(null, qr, info, cancel, async (client, cloud, account, ct) =>
        {
            info(Text("Открываю список облака аккаунта…", "Opening the Steam Cloud list…"));
            var login = LoginFor(account)
                ?? throw InvalidOperation("Сеанс Steam завершён.", "The Steam session has ended.");
            var web = await client.Authentication.GenerateAccessTokenForAppAsync(client.SteamID!, login.Token, false)
                .WaitAsync(TimeSpan.FromSeconds(25), ct);
            var sections = await CloudIndex.ReadAsync(client.SteamID!.ConvertToUInt64(), web.AccessToken, ct);
            var unknown = sections.Where(app => !app.HasName).Select(app => app.Id).ToArray();
            if (unknown.Length > 0)
            {
                var names = await ResolveNames(client.GetHandler<SteamApps>()!, unknown, ct);
                for (int i = 0; i < sections.Length; i++)
                    if (names.TryGetValue(sections[i].Id, out var name)) sections[i] = new Section(sections[i].Id, name);
            }

            for (int i = 0; i < sections.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (i > 0) await Task.Delay(420, ct);
                var app = sections[i];
                info(Text($"Читаю файлы · {i + 1} из {sections.Length} · {app.Name}", $"Reading files · {i + 1} of {sections.Length} · {app.Name}"));
                try
                {
                    app.SetFiles(account, await ReadFiles(cloud, app, ct));
                }
                catch (ReadRejected ex)
                {
                    app.MarkUnavailable(ex.Result.ToString());
                    if (ex.Result == EResult.RateLimitExceeded)
                    {
                        foreach (var pending in sections.Skip(i + 1)) pending.MarkUnavailable(Text("Лимит запросов Steam", "Steam request limit reached"));
                        break;
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or TimeoutException or AsyncJobFailedException)
                {
                    app.MarkUnavailable(Text("Не удалось прочитать", "Could not load files"));
                }
            }
            return (sections, account);
        });

    private static async Task<Dictionary<uint, string>> ResolveNames(SteamApps apps, uint[] ids, CancellationToken ct)
    {
        var names = new Dictionary<uint, string>();
        foreach (var group in ids.Chunk(100))
        {
            try
            {
                var response = await apps.PICSGetProductInfo(group.Select(id => new SteamApps.PICSRequest(id)), [])
                    .ToTask().WaitAsync(TimeSpan.FromSeconds(8), ct);
                foreach (var part in response.Results ?? [])
                    foreach (var (id, app) in part.Apps)
                        if (app.KeyValues["common"]["name"].AsString() is { Length: > 0 and < 256 } name)
                            names.TryAdd(id, name);
            }
            catch (Exception ex) when (ex is TimeoutException or AsyncJobFailedException) { break; }
        }
        return names;
    }

    internal async Task<TResult> RunSession<TResult>(string? expected, Action<string?> qr, Action<UiText> info,
        CancellationToken cancel, Func<SteamClient, Cloud, string, CancellationToken, Task<TResult>> run)
    {
        var saved = LoginFor(expected);
        try
        {
            return await RunSessionCore(expected, saved, qr, info, cancel, run);
        }
        catch (SavedLoginRejectedException)
        {
            cached = null;
            storage.Forget();
            cancel.ThrowIfCancellationRequested();
            info(Text("Steam запросил новый вход…", "Steam requested a new sign-in…"));
            return await RunSessionCore(expected ?? saved?.AccountId, null, qr, info, cancel, run);
        }
    }

    private async Task<TResult> RunSessionCore<TResult>(string? expected, SessionLogin? saved, Action<string?> qr, Action<UiText> info,
        CancellationToken cancel, Func<SteamClient, Cloud, string, CancellationToken, Task<TResult>> run)
    {
        var client = new SteamClient();
        var user = client.GetHandler<SteamUser>()!;
        var messages = client.GetHandler<SteamUnifiedMessages>()!;
        var cloud = messages.CreateService<Cloud>();
        var callbacks = new CallbackManager(client);
        using var life = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var ct = life.Token;
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var login = new TaskCompletionSource<EResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onConnect = callbacks.Subscribe<SteamClient.ConnectedCallback>(_ => connected.TrySetResult());
        using var onStop = callbacks.Subscribe<SteamClient.DisconnectedCallback>(_ => life.Cancel());
        using var onLogin = callbacks.Subscribe<SteamUser.LoggedOnCallback>(x => login.TrySetResult(x.Result));
        var pump = Task.Run(async () =>
        {
            try { while (!ct.IsCancellationRequested) await callbacks.RunWaitCallbackAsync(ct); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); life.Cancel(); }
        });
        try
        {
            info(Text("Соединение со Steam…", "Connecting to Steam…"));
            client.Connect();
            await connected.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            string accountName, token;
            if (saved != null)
            {
                accountName = saved.AccountName;
                token = saved.Token;
                info(Text("Вход в запомненный аккаунт Steam…", "Signing in with the saved Steam session…"));
            }
            else
            {
                info(Text("Запрос входа Steam Guard…", "Requesting Steam Guard sign-in…"));
                var approved = await SignInWithQr(client, qr, ct);
                accountName = approved.AccountName;
                token = approved.RefreshToken;
            }
            info(Text("Проверка аккаунта…", "Verifying the account…"));
            user.LogOn(new SteamUser.LogOnDetails
            {
                Username = accountName,
                AccessToken = token,
                ShouldRememberPassword = false
            });
            var logged = await login.Task.WaitAsync(TimeSpan.FromSeconds(35), ct);
            if (logged != EResult.OK)
            {
                if (saved != null && logged is EResult.InvalidPassword or EResult.AccessDenied or EResult.Expired
                    or EResult.Revoked or EResult.InvalidSignature or EResult.AccountLogonDenied)
                    throw new SavedLoginRejectedException();
                throw InvalidOperation($"Вход отклонён Steam · {logged}", $"Steam rejected sign-in · {logged}");
            }
            var accountId = client.SteamID?.AccountID.ToString();
            var requiredAccount = expected ?? saved?.AccountId;
            if (accountId == null || requiredAccount != null && accountId != requiredAccount)
            {
                cached = null;
                throw InvalidOperation("Аккаунт Steam отличается от ожидаемого. Операция отменена.", "The Steam account does not match. The operation was canceled.");
            }
            ct.ThrowIfCancellationRequested();
            var verified = new SessionLogin(accountId, accountName, token);
            if (RememberOnThisPc && saved == null) storage.Save(verified);
            cached = verified;
            qr(null);
            return await run(client, cloud, accountId, ct);
        }
        finally
        {
            life.Cancel();
            try { client.Disconnect(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            try { await pump.WaitAsync(TimeSpan.FromSeconds(2)); } catch (TimeoutException) { }
        }
    }

    private async Task<AuthPollResult> SignInWithQr(SteamClient client, Action<string?> qr, CancellationToken ct)
    {
        var auth = await client.Authentication.BeginAuthSessionViaQRAsync(new AuthSessionDetails
        {
            DeviceFriendlyName = "Steam Cloud Manager • Windows",
            IsPersistentSession = RememberOnThisPc
        }).WaitAsync(TimeSpan.FromSeconds(30), ct);

        void ShowChallenge()
        {
            if (!ct.IsCancellationRequested && Uri.TryCreate(auth.ChallengeURL, UriKind.Absolute, out var uri) &&
                uri.Scheme == "https" && uri.Host is "s.team" or "steamcommunity.com" or "store.steampowered.com")
                qr(auth.ChallengeURL);
        }

        auth.ChallengeURLChanged = ShowChallenge;
        try
        {
            ShowChallenge();
            using var approval = CancellationTokenSource.CreateLinkedTokenSource(ct);
            approval.CancelAfter(TimeSpan.FromMinutes(3));
            try { return await auth.PollingWaitForResultAsync(approval.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw Timeout("Время подтверждения Steam Guard истекло.", "Steam Guard approval timed out.");
            }
        }
        finally
        {
            auth.ChallengeURLChanged = null;
            qr(null);
        }
    }
}
