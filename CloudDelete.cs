using SteamKit2;
using static SteamCloudManager.UiLanguage;
using SteamKit2.Internal;

namespace SteamCloudManager;

internal static class CloudDelete
{
    internal static HashSet<string> RemainingPaths(IEnumerable<Entry> files) =>
        files.Where(file => file.State != 2).Select(file => file.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal static CCloud_ClientDeleteFile_Request Request(uint appId, string path, ulong batchId) => new()
    {
        appid = appId,
        filename = path,
        upload_batch_id = batchId,
        is_explicit_delete = true
    };

    internal sealed record Outcome(List<Entry> Files, UiText Message, UiText[] Details, bool Complete = false);
    internal sealed record GamePlan(Section Game, Entry[] Files);

    internal static GamePlan Plan(Section game, IReadOnlyList<Entry> fresh)
    {
        var files = fresh.Where(file => file.State == 0).ToArray();
        if (fresh.Any(file => file.State is < 0 or > 2) ||
            files.Length > 0 && !MatchesSelection(files, fresh))
            throw Error(message => new InvalidOperationException(message), Text($"{game.Name} (AppID {game.Id}) · В списке есть строки, которые невозможно безопасно сопоставить.", $"{game.Name} (AppID {game.Id}) · Some files could not be matched safely."));
        return new(game, files);
    }

    internal static async Task<(UiText Message, UiText[] Details)> RunGames(Cloud cloud, Section[] games,
        Func<GamePlan[], bool> confirm, Action<UiText> info, Action<Section, List<Entry>?> update, CancellationToken ct)
    {
        var plans = new List<GamePlan>();
        foreach (var game in games)
        {
            ct.ThrowIfCancellationRequested();
            info(Text($"Читаю облако · {plans.Count + 1} из {games.Length} · {game.Name}", $"Reading cloud · {plans.Count + 1} of {games.Length} · {game.Name}"));
            var fresh = await SteamReader.ReadFiles(cloud, game, ct);
            update(game, fresh);
            plans.Add(Plan(game, fresh));
            if (plans.Count < games.Length) await Task.Delay(420, ct);
        }

        if (plans.All(plan => plan.Files.Length == 0))
            return (Text("У выбранных игр нет учтённых облачных файлов.", "The selected games have no active cloud files."), []);
        if (!confirm(plans.ToArray())) return (Text("Удаление отменено.", "Deletion canceled."), []);
        ct.ThrowIfCancellationRequested();

        int completed = 0;
        bool stopped = false;
        var details = new List<UiText>();
        foreach (var plan in plans)
        {
            var game = plan.Game;
            details.Add($"{game.Name} · AppID {game.Id}");
            if (plan.Files.Length == 0)
                details.Add(Text("Учтённых файлов нет.", "No active files."));
            else if (stopped)
                details.Add(Text($"Запросы удаления не отправлены · {plan.Files.Length} файлов.", $"Deletion requests not sent · {plan.Files.Length} files."));
            else
            {
                try
                {
                    var outcome = await Run(cloud, game, plan.Files, () => true,
                        message => info(Text($"{game.Name} · {message.Russian}", $"{game.Name} · {message.English}")), ct, entireGame: true);
                    update(game, outcome.Files);
                    details.Add(outcome.Message);
                    details.AddRange(outcome.Details);
                    if (outcome.Complete) completed++;
                    else stopped = true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or TimeoutException
                    or OperationCanceledException or AsyncJobFailedException)
                {
                    update(game, null);
                    details.Add(Text("Итог не подтверждён. Перечитай список Steam для этой игры.", "Deletion could not be verified. Reload the Steam file list for this game."));
                    stopped = true;
                }
            }
            details.Add("");
        }
        var nonEmpty = plans.Count(plan => plan.Files.Length > 0);
        return (Text($"Удаление всех выбранных файлов подтверждено для {completed} из {nonEmpty} непустых разделов.", $"All selected files were confirmed deleted in {completed} of {nonEmpty} non-empty sections."),
            details.ToArray());
    }

    internal static bool MatchesSelection(IReadOnlyList<Entry> selected, IReadOnlyList<Entry> fresh)
    {
        if (selected.Count == 0) return false;

        // Collisions are ambiguous even if one of the remote entries is a tombstone.
        var byPath = new Dictionary<string, Entry?>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in fresh)
            if (!byPath.TryAdd(file.Path, file)) byPath[file.Path] = null;

        foreach (var file in selected)
        {
            if (file.State != 0 || file.Sha.Length != 40 || file.Path.Length == 0) return false;
            // Remove rejects duplicate selections. Record equality also checks exact case and metadata.
            if (!byPath.Remove(file.Path, out var remote) || remote != file) return false;
        }
        return true;
    }

    internal static async Task<Outcome> Run(
        Cloud cloud, Section app, IReadOnlyList<Entry> selected, Func<bool> confirm, Action<UiText> info,
        CancellationToken ct, bool entireGame = false)
    {
        bool Unchanged(List<Entry> fresh) => MatchesSelection(selected, fresh) &&
            (!entireGame || fresh.Count(file => file.State == 0) == selected.Count &&
                fresh.All(file => file.State is >= 0 and <= 2));

        info(Text($"Сверяю выбранные файлы со Steam · {selected.Count}", $"Checking selected files against Steam · {selected.Count}"));
        var files = await SteamReader.ReadFiles(cloud, app, ct);
        if (!Unchanged(files))
            return new(files, Text("Удаление отменено. Одну или несколько строк не удалось сверить. Обнови выделение.", "Deletion canceled. Some files could not be matched. Refresh your selection."), []);
        ct.ThrowIfCancellationRequested();
        if (!confirm()) return new(files, Text("Удаление отменено.", "Deletion canceled."), []);
        ct.ThrowIfCancellationRequested();

        files = await SteamReader.ReadFiles(cloud, app, ct);
        if (!Unchanged(files))
            return new(files, Text("Удаление отменено. Список выбранных файлов изменился после первой проверки.", "Deletion canceled. The selected files changed after the first check."), []);

        var begin = new CCloud_BeginAppUploadBatch_Request { appid = app.Id, machine_name = Environment.MachineName };
        begin.files_to_delete.AddRange(selected.Select(file => file.Path));
        var opened = await cloud.BeginAppUploadBatch(begin).ToTask().WaitAsync(TimeSpan.FromSeconds(20), ct);
        if (opened.Result != EResult.OK || opened.Body.batch_id == 0)
            return new(files, Text($"Steam не открыл операцию удаления · {opened.Result}", $"Steam did not open the deletion batch · {opened.Result}"), []);

        ulong batchId = opened.Body.batch_id;
        var replies = new Dictionary<string, EResult?>(StringComparer.Ordinal);
        var batchResult = EResult.Fail;
        EResult? completed = null;
        try
        {
            foreach (var file in selected)
            {
                ct.ThrowIfCancellationRequested();
                info(Text($"Отправляю запрос удаления · {replies.Count + 1} из {selected.Count}", $"Sending deletion request · {replies.Count + 1} of {selected.Count}"));
                replies.Add(file.Path, null);
                try
                {
                    var reply = await cloud.ClientDeleteFile(Request(app.Id, file.Path, batchId))
                        .ToTask().WaitAsync(TimeSpan.FromSeconds(20), ct);
                    replies[file.Path] = reply.Result;
                    if (reply.Result != EResult.OK)
                    {
                        batchResult = reply.Result;
                        break;
                    }
                }
                catch (Exception ex) when (ex is TimeoutException or AsyncJobFailedException or OperationCanceledException)
                {
                    ct.ThrowIfCancellationRequested();
                    break;
                }
                if (replies.Count < selected.Count) await Task.Delay(420, ct);
            }
            if (replies.Count == selected.Count && replies.Values.All(reply => reply == EResult.OK))
                batchResult = EResult.OK;
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                try
                {
                    var end = await cloud.CompleteAppUploadBatchBlocking(new CCloud_CompleteAppUploadBatch_Request
                    {
                        appid = app.Id,
                        batch_id = batchId,
                        batch_eresult = (uint)batchResult
                    }).ToTask().WaitAsync(TimeSpan.FromSeconds(20), ct);
                    completed = end.Result;
                }
                catch (Exception ex) when (ex is TimeoutException or AsyncJobFailedException or OperationCanceledException)
                {
                    ct.ThrowIfCancellationRequested();
                }
            }
        }

        info(Text("Проверяю состояние выбранных файлов в Steam…", "Verifying the selected files in Steam…"));
        HashSet<string> remaining;
        for (int attempt = 0; ; attempt++)
        {
            if (attempt > 0) await Task.Delay(TimeSpan.FromSeconds(2), ct);
            files = await SteamReader.ReadFiles(cloud, app, ct);
            remaining = RemainingPaths(files);
            if (attempt >= 2 || !replies.Keys.Any(remaining.Contains) || completed != EResult.OK || batchResult != EResult.OK)
                break;
        }

        int verified = replies.Keys.Count(path => !remaining.Contains(path));
        int unsent = selected.Count - replies.Count;
        var details = selected.Select(file =>
        {
            if (!replies.TryGetValue(file.Path, out var reply)) return Text($"Запрос не отправлен · {file.Path}", $"Request not sent · {file.Path}");
            var status = !remaining.Contains(file.Path) ? Text("Отсутствие подтверждено Steam", "Steam confirmed the file is absent") : Text("Удаление не подтверждено", "Deletion unverified");
            return Text($"{status.Russian} · Ответ {reply?.ToString() ?? "не получен"} · {file.Path}",
                $"{status.English} · Reply {reply?.ToString() ?? "not received"} · {file.Path}");
        }).ToArray();
        return new(files,
            Text($"Удаление подтверждено для {verified} из {selected.Count} · Не подтверждено {replies.Count - verified} · Запрос не отправлен для {unsent} · Завершение Steam: {completed?.ToString() ?? "без ответа"}",
                $"Verified {verified} of {selected.Count} · Unverified {replies.Count - verified} · Not sent {unsent} · Steam completion: {completed?.ToString() ?? "no reply"}"),
            details, verified == selected.Count && completed == EResult.OK);
    }
}
