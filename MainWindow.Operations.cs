using System.Windows;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public partial class MainWindow
{
    CancellationTokenSource? active;
    UiText? qrError;
    bool Busy => active != null;

    void CancelLogin(object sender, RoutedEventArgs e)
    {
        active?.Cancel();
        Dialog.Visibility = Visibility.Collapsed;
        QrImage.Source = null;
    }

    void ShowSessionQr(CancellationTokenSource session, string? url)
    {
        if (active != session || session.IsCancellationRequested) return;
        if (url == null)
        {
            QrImage.Source = null;
            Dialog.Visibility = Visibility.Collapsed;
            return;
        }
        try
        {
            Dialog.Visibility = Visibility.Visible;
            QrImage.Source = SteamReader.Qr(url);
            QrImage.Visibility = Visibility.Visible;
            SetQr(Text("Ожидание подтверждения в Steam Guard…", "Waiting for Steam Guard approval…"));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            qrError = Text("Не удалось создать QR-код. Повторите вход.", "Could not create the QR code. Try signing in again.");
            session.Cancel();
        }
    }

    IEnumerable<Entry> SelectedCloudFiles() => Files.SelectedItems.OfType<Entry>()
        .Where(file => file is { State: 0, Sha.Length: 40 });

    bool ShowDeleteDetails(string title, string summary, IEnumerable<string> lines, bool confirm) =>
        new DeleteDetails(title, summary, lines, confirm) { Owner = this }.ShowDialog() == true;

    async void DeleteSelected(object sender, RoutedEventArgs e)
    {
        if (active != null || current is not { LiveAccount: string account } app) return;
        var files = SelectedCloudFiles().ToArray();
        if (files.Length == 0) return;
        await ExecuteDeletion([app], files, account);
    }

    async void DeleteSelectedGames(object sender, RoutedEventArgs e)
    {
        if (active != null || !DeleteGames.IsEnabled) return;
        var games = Apps.SelectedItems.OfType<Section>().DistinctBy(game => game.Id).ToArray();
        if (games.Length == 0) return;
        if (cloudAccount != null) await ExecuteDeletion(games, null, cloudAccount);
    }

    async Task ExecuteDeletion(Section[] games, Entry[]? files, string account)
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
                            game.Live = rows;
                            game.LiveAccount = rows == null ? null : id;
                            game.Note = rows == null ? Text("Требуется повторная проверка", "Refresh required") : "";
                        });
                        bool Confirm(CloudDelete.GamePlan[] plans) => Dispatcher.Invoke(() =>
                        {
                            if (ct.IsCancellationRequested || !IsLoaded) return false;
                            long count = plans.Sum(plan => (long)plan.Files.Length);
                            var message = T($"Разделов: {plans.Length} · Профиль Steam {id}\nФайлов к удалению: {count}\nSteam может применить изменение при следующей синхронизации. Удаление может быть необратимым.",
                                $"Sections: {plans.Length} · Steam account {id}\nFiles to delete: {count}\nSteam may apply these changes during the next sync. Deletion may be permanent.");
                            var paths = plans.SelectMany(plan =>
                                new[] { T($"{plan.Game.Name} (AppID {plan.Game.Id}) · {plan.Files.Length} файлов", $"{plan.Game.Name} (AppID {plan.Game.Id}) · {plan.Files.Length} files") }
                                    .Concat(plan.Files.Select(file => $"    {file.Path} · {file.Size}"))
                                    .Append(""));
                            confirmed = ShowDeleteDetails(T("Подтвердить удаление", "Confirm deletion"), message, paths, true);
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
                foreach (var game in games)
                {
                    game.Live = null;
                    game.LiveAccount = null;
                    game.Note = Text("Требуется повторная проверка", "Refresh required");
                }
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
            Progress();
        }
        SetStatus(status);
        if (details.Length > 0 && IsLoaded)
            ShowDeleteDetails(T("Результат удаления", "Deletion results"), status, details.Select(line => line.Value), false);
    }

    CancellationTokenSource BeginOperation()
    {
        active = new CancellationTokenSource();
        qrError = null;
        UpdateActions();
        QrImage.Visibility = Visibility.Collapsed;
        SetQr(Text("Подключение…", "Connecting…"));
        return active;
    }

    void ReportSession(CancellationTokenSource session, UiText text) => Dispatcher.InvokeAsync(() =>
    {
        if (active != session || session.IsCancellationRequested) return;
        SetStatus(text);
        if (QrImage.Source == null) SetQr(text);
    });

    void EndOperation()
    {
        QrImage.Source = null;
        Dialog.Visibility = Visibility.Collapsed;
        active = null;
        UpdateActions();
    }

    async void OpenLogin(object sender, RoutedEventArgs e)
    {
        if (active != null) { active.Cancel(); return; }
        if (cloudAccount == null)
        {
            bool remember = RememberLogin.IsChecked == true;
            if (!remember && steam.RememberOnThisPc)
            {
                try { steam.SignOut(); }
                catch (InvalidOperationException ex) { SetStatus(Message(ex)); return; }
            }
            steam.RememberOnThisPc = remember;
        }
        using var session = BeginOperation();
        SetAuth(Text("Подтвердите вход в мобильном Steam Guard.", "Confirm sign-in in the Steam mobile app."));
        Dialog.Visibility = steam.HasSavedLogin ? Visibility.Collapsed : Visibility.Visible;
        try
        {
            var result = await Task.Run(() => steam.Scan(
                url => Dispatcher.InvokeAsync(() => ShowSessionQr(session, url)),
                message => ReportSession(session, message),
                session.Token));
            Present(result.Sections, result.Account);
        }
        catch (OperationCanceledException)
        {
            SetStatus(qrError ?? (session.IsCancellationRequested ? Text("Сканирование остановлено.", "Scan stopped.")
                : Text("Steam прервал соединение.", "Steam disconnected.")));
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or TimeoutException)
        {
            SetStatus(qrError ?? Message(ex));
        }
        catch (Exception ex) { SetStatus(Text($"Ошибка Steam · {ex.GetType().Name}", $"Steam error · {ex.GetType().Name}")); }
        finally
        {
            EndOperation();
        }
    }
}
