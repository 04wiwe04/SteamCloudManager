using System.Windows;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public partial class MainWindow
{
    private IEnumerable<Entry> SelectedCloudFiles() => Files.SelectedItems.OfType<Entry>()
        .Where(file => file.CanSelectForDeletion);

    private bool ShowDeleteDetails(string title, string summary, IEnumerable<string> lines, bool confirm) =>
        new DeleteDetails(title, summary, lines, confirm) { Owner = this }.ShowDialog() == true;

    private bool ConfirmDeletion(CloudDelete.GamePlan[] plans, string id)
    {
        long count = plans.Sum(plan => (long)plan.Files.Length);
        var message = T($"Разделов: {plans.Length} · Профиль Steam {id}\nФайлов к удалению: {count}\nSteam может применить изменение при следующей синхронизации. Удаление может быть необратимым.",
            $"Sections: {plans.Length} · Steam account {id}\nFiles to delete: {count}\nSteam may apply these changes during the next sync. Deletion may be permanent.");
        var paths = plans.SelectMany(plan =>
            new[] { T($"{plan.Game.Name} (AppID {plan.Game.Id}) · {plan.Files.Length} файлов", $"{plan.Game.Name} (AppID {plan.Game.Id}) · {plan.Files.Length} files") }
                .Concat(plan.Files.Select(file => $"    {file.Path} · {file.Size}"))
                .Append(""));
        return ShowDeleteDetails(T("Подтвердить удаление", "Confirm deletion"), message, paths, true);
    }

    private async void DeleteSelected(object sender, RoutedEventArgs e)
    {
        if (Busy || current is not { LiveAccount: string account } app) return;
        var files = SelectedCloudFiles().ToArray();
        if (files.Length == 0) return;
        await ExecuteDeletion([app], files, account);
    }

    private async void DeleteSelectedGames(object sender, RoutedEventArgs e)
    {
        if (Busy || !DeleteGames.IsEnabled || cloudAccount == null) return;
        var games = Apps.SelectedItems.OfType<Section>().DistinctBy(game => game.Id).ToArray();
        if (games.Length == 0) return;
        await ExecuteDeletion(games, null, cloudAccount);
    }

    private async Task ExecuteDeletion(Section[] games, Entry[]? files, string account)
    {
        UiText scope = files == null ? Text($"Выбрано разделов: {games.Length}.", $"Selected sections: {games.Length}.")
            : $"{games[0].Name} (AppID {games[0].Id}).";
        using var session = BeginOperation();
        SetAuth(Text($"{scope.Russian} Утилита прочитает облачные списки Steam и покажет их перед удалением.",
            $"{scope.English} Review the Steam Cloud file list before confirming deletion."));
        Dialog.Visibility = Visibility.Visible;
        bool confirmed = false;
        UiText status;
        UiText[] details = [];
        try
        {
            var outcome = await Task.Run(async () =>
            {
                (UiText Message, UiText[] Details)? result = null;
                void Report(UiText text) => ReportSession(session, text);
                await steam.RunSession(account,
                    url => Dispatcher.InvokeAsync(() => ShowSessionQr(session, url)),
                    Report,
                    session.Token,
                    async (cloud, id, ct) =>
                    {
                        void Update(Section game, List<Entry>? rows) => Dispatcher.Invoke(() =>
                        {
                            if (rows == null) game.MarkUnavailable();
                            else game.SetFiles(id, rows);
                        });
                        bool Confirm(CloudDelete.GamePlan[] plans) => Dispatcher.Invoke(() =>
                        {
                            if (ct.IsCancellationRequested || !IsLoaded) return false;
                            confirmed = ConfirmDeletion(plans, id);
                            if (confirmed) Connect.IsEnabled = false;
                            return confirmed;
                        });
                        if (files == null)
                        {
                            result = await CloudDelete.RunGames(cloud, games, Confirm, Report, Update, ct);
                        }
                        else
                        {
                            var game = games[0];
                            var outcome = await CloudDelete.Run(cloud, game, files,
                                () => Confirm([new(game, files)]), Report, ct);
                            Update(game, outcome.Files);
                            result = (outcome.Message, outcome.Details);
                        }
                    });
                return result ?? throw Error(message => new InvalidOperationException(message), Text("Steam не вернул результат операции.", "Steam did not report the outcome."));
            });
            status = outcome.Message;
            details = outcome.Details;
        }
        catch (Exception ex)
        {
            if (confirmed)
            {
                foreach (var game in games) game.MarkUnavailable();
                status = Text("Итог удаления неизвестен. Перечитай список Steam перед повторной попыткой.", "The deletion outcome is unknown. Refresh the Steam Cloud list before trying again.");
            }
            else
            {
                status = qrError ?? ex switch
                {
                    OperationCanceledException => Text("Проверка отменена или соединение прервано.", "The check was canceled or Steam disconnected."),
                    TimeoutException => Text("Время ожидания Steam истекло.", "Steam timed out."),
                    InvalidOperationException => Message(ex),
                    _ => Text($"Проверка файла не удалась · {ex.GetType().Name}", $"Could not verify the file · {ex.GetType().Name}")
                };
            }
        }
        finally
        {
            EndOperation();
            Rebuild();
            UpdateProgress();
        }
        SetStatus(status);
        if (details.Length > 0 && IsLoaded)
            ShowDeleteDetails(T("Результат удаления", "Deletion results"), status, details.Select(line => line.Value), false);
    }
}
