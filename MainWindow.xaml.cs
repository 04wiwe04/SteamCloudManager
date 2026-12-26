using System.Windows;
using System.Windows.Controls;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public partial class MainWindow : Window
{
    readonly SteamReader steam;
    Section[] sections = [];
    string? cloudAccount;
    Section? current;
    bool selecting;
    bool busy;
    bool ShowEmptyCloud => cloudAccount != null && sections.All(app => app.ConfirmedEmpty);
    CancellationTokenSource? active;
    UiText statusText;
    UiText authText;
    UiText qrText;

    public MainWindow() : this(true) { }

    internal MainWindow(bool restoreLogin, WindowsSteamLogin? storage = null)
    {
        steam = new SteamReader(storage);
        InitializeComponent();
        Rebuild();
        SetStatus(Text("Вход не выполнен", "Signed out"));
        ApplyLanguage();
        Closing += (_, _) => active?.Cancel();
        if (restoreLogin) Loaded += RestoreRememberedLogin;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && Dialog.IsVisible) CancelLogin(this, new());
        };
    }

    void RestoreRememberedLogin(object sender, RoutedEventArgs e)
    {
        Loaded -= RestoreRememberedLogin;
        try
        {
            steam.RestoreLogin();
            if (!steam.HasSavedLogin) return;
            RememberLogin.IsChecked = true;
            OpenLogin(this, new RoutedEventArgs());
        }
        catch (InvalidOperationException ex) { SetStatus(Message(ex)); }
    }

    private void SelectLanguage(object sender, RoutedEventArgs e)
    {
        bool english = sender == EnglishFlag;
        if (English == english) return;
        English = english;
        ApplyLanguage();
    }

    void SetStatus(UiText text)
    {
        statusText = text;
        Status.Text = text;
        Status.ToolTip = text.Value;
    }

    void SetAuth(UiText text) { authText = text; AuthNote.Text = text; }
    void SetQr(UiText text) { qrText = text; QrHint.Text = text; }

    void ApplyLanguage()
    {
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(Culture.IetfLanguageTag);
        EnglishFlag.Tag = English ? "Selected" : null;
        RussianFlag.Tag = English ? null : "Selected";
        SearchHint.Text = T("Поиск по игре или AppID", "Search by game or AppID");
        System.Windows.Automation.AutomationProperties.SetName(Search, SearchHint.Text);
        FindFileLabel.Text = T("Найти файл", "Find a file");
        System.Windows.Automation.AutomationProperties.SetName(PathFilter, FindFileLabel.Text);
        PathFilter.ToolTip = T("Поиск по имени файла или пути", "Search by filename or path");
        DeleteGames.Content = T("Удалить все файлы выбранных игр…", "Delete all files for selected games…");
        DeleteGames.ToolTip = T("Ctrl добавляет игру к выделению, Shift выделяет диапазон.",
            "Ctrl adds a game to the selection. Shift selects a range.");
        Files.Columns[0].Header = T("Файл", "File");
        Files.Columns[1].Header = T("Размер", "Size");
        Files.Columns[2].Header = T("Изменён", "Modified");
        RememberLogin.Content = T("Запомнить вход на этом ПК", "Remember my sign-in on this PC");
        LoginTitle.Text = T("Вход в Steam", "Sign in to Steam");
        ForgetSteam.Content = T("Выйти", "Sign out");
        CancelSignIn.Content = T("Отмена", "Cancel");
        SetStatus(statusText);
        SetAuth(authText);
        SetQr(qrText);
        UpdateWelcome();
        UpdateSectionText();
        Progress();
        var selectedFiles = Files.SelectedItems.OfType<Entry>().ToArray();
        Files.Items.Refresh();
        foreach (var file in selectedFiles)
            if (!Files.SelectedItems.Contains(file)) Files.SelectedItems.Add(file);
        UpdateEmptyState();
        ReadDetail(this, null);
    }

    internal void Present(Section[] data, string account)
    {
        sections = data;
        cloudAccount = account;
        int skipped = sections.Count(app => app.Live == null);
        SetStatus(ShowEmptyCloud ? (UiText)""
            : skipped == 0 ? Text("Облако обновлено.", "Cloud refreshed.")
            : Text($"Steam не вернул файлы для {skipped} разделов.", $"Steam did not return files for {skipped} sections."));
        ForgetSteam.Visibility = Visibility.Visible;
        UpdateWelcome();
        Rebuild();
        Progress();
    }

    void UpdateWelcome()
    {
        bool signedIn = cloudAccount != null;
        bool empty = ShowEmptyCloud;
        Welcome.Visibility = !signedIn || empty ? Visibility.Visible : Visibility.Collapsed;
        CloudContent.Visibility = Connect.Visibility = signedIn && !empty ? Visibility.Visible : Visibility.Collapsed;
        WelcomeTitle.Text = empty
            ? T("Скорее всего, ваше облако пустое", "Your Steam Cloud is probably empty")
            : T("Откройте Steam Cloud", "Open Steam Cloud");
        WelcomeHint.Text = busy ? T("Загружаем игры и файлы из вашего Steam Cloud.", "Loading your games and files from Steam Cloud.")
            : empty ? T("Обновите облако, чтобы проверить ещё раз.", "Refresh the cloud to check again.")
            : T("Войдите в Steam, чтобы увидеть игры и файлы, сохранённые в облаке.", "Sign in to Steam to see your games and files stored in the cloud.");
        RememberLogin.Visibility = signedIn || busy ? Visibility.Collapsed : Visibility.Visible;
        WelcomeConnect.Content = busy ? T("Остановить", "Stop")
            : signedIn ? T("Обновить облако", "Refresh cloud") : T("Войти в Steam", "Sign in to Steam");
        Connect.Content = busy ? T("Остановить", "Stop") : T("Обновить облако", "Refresh cloud");
    }

    void Busy(bool value)
    {
        busy = value;
        Connect.IsEnabled = true;
        UpdateWelcome();
        ForgetSteam.IsEnabled = !value;
        ForgetSteam.Visibility = cloudAccount == null && !steam.HasSavedLogin ? Visibility.Collapsed : Visibility.Visible;
        DeleteCloud.IsEnabled = !value && current?.LiveAccount != null && SelectedCloudFiles().Any();
        UpdateDeleteGames();
    }

    void Progress()
    {
        if (cloudAccount == null || ShowEmptyCloud) { Meter.Text = ""; return; }
        int read = sections.Count(app => app.Live != null);
        int files = sections.Sum(app => app.LiveCount ?? 0);
        Meter.Text = T($"Проверено разделов {read}/{sections.Length} · Файлы {files}", $"Sections checked {read}/{sections.Length} · Files {files}");
    }

    void Rebuild()
    {
        if (Search == null || Apps == null) return;
        var query = Search.Text.Trim();
        var rows = sections.Where(app => !app.ConfirmedEmpty &&
            (app.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || app.Label.Contains(query)))
            .OrderByDescending(app => app.HasName).ThenBy(app => app.Name).ThenBy(app => app.Id).ToArray();
        uint? previous = current?.Id;
        selecting = true;
        Apps.ItemsSource = rows;
        Apps.SelectedItem = rows.FirstOrDefault(app => app.Id == previous) ?? rows.FirstOrDefault();
        selecting = false;
        ChooseApp(this, null);
    }

    void FilterApps(object sender, TextChangedEventArgs e) => Rebuild();

    void UpdateDeleteGames()
    {
        var count = Apps.SelectedItems.Count;
        DeleteGames.IsEnabled = cloudAccount != null && !busy && count > 0;
    }

    void ChooseApp(object sender, SelectionChangedEventArgs? e)
    {
        if (selecting || Files == null) return;
        UpdateDeleteGames();
        current = Apps.SelectedItem as Section;
        PathFilter.Clear();
        UpdateSectionText();
        FilterFiles(this, null);
    }

    void UpdateSectionText()
    {
        Category.Text = current?.Sub ?? "";
        TitleText.Text = current?.Name ?? (cloudAccount == null
            ? "Steam Cloud"
            : T("Разделы не найдены", "No sections found"));
        SectionStats.Text = current?.LiveCount is int n ? T($"Файлы: {n}  ·  {current.Size}", $"Files: {n}  ·  {current.Size}") : "";
        Explainer.Text = current?.Note.Value ?? "";
        Explainer.Visibility = Explainer.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void FilterFiles(object sender, TextChangedEventArgs? e)
    {
        if (Files == null || Empty == null || PathFilter == null) return;
        var query = PathFilter.Text.Trim();
        var available = current?.ActiveFiles ?? [];
        var shown = available.Where(file => file.Path.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        Files.ItemsSource = shown;
        Empty.Visibility = shown.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateEmptyState();
        FileCount.Text = current?.Live == null ? "" : $"{shown.Length} / {current.LiveCount}";
        ReadDetail(this, null);
    }

    void UpdateEmptyState()
    {
        Empty.Text = cloudAccount == null ? T("Войдите через Steam Guard, чтобы открыть облако аккаунта.", "Sign in with Steam Guard to view the cloud.")

            : current == null ? T("По этому запросу разделы не найдены.", "No sections match your search.")
            : current.Live == null ? T("Steam пока не вернул файлы этого раздела.", "Steam has not returned files for this section.")
            : current.LiveCount == 0 ? T("В этом разделе нет учтённых файлов.", "There are no active files in this section.")
            : T("Файлы по этому запросу не найдены.", "No files match your search.");
    }

    void ReadDetail(object sender, SelectionChangedEventArgs? e)
    {
        if (Files == null || Detail == null) return;
        int eligible = SelectedCloudFiles().Count();
        DeleteCloud.IsEnabled = !busy && current?.LiveAccount != null && eligible > 0;
        DeleteCloud.Content = eligible > 1 ? T($"Удалить файлы ({eligible})…", $"Delete files ({eligible})…") : T("Удалить файлы…", "Delete files…");
        Detail.Text = Files.SelectedItems.Count > 1 ? T($"Выделено {Files.SelectedItems.Count} · Ctrl+C копирует строки.",
            $"{Files.SelectedItems.Count} selected · Ctrl+C copies rows.")
            : (Files.SelectedItem as Entry)?.Path ?? "";
    }

    void ForgetSteamLogin(object sender, RoutedEventArgs e)
    {
        if (active != null) return;
        try { steam.SignOut(); }
        catch (InvalidOperationException ex) { SetStatus(Message(ex)); return; }
        RememberLogin.IsChecked = false;
        sections = [];
        cloudAccount = null;
        current = null;
        Search.Clear();
        Busy(false);
        Rebuild();
        Progress();
        SetStatus(Text("Вход не выполнен", "Signed out"));
    }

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
        catch { session.Cancel(); }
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

    async Task ExecuteDeletion(Section[] games, Entry[]? files, string? account)
    {
        UiText scope = files == null ? Text($"Выбрано разделов: {games.Length}.", $"Selected sections: {games.Length}.")
            : $"{games[0].Name} (AppID {games[0].Id}).";
        using var session = new CancellationTokenSource();
        active = session;
        Busy(true);
        QrImage.Visibility = Visibility.Collapsed;
        SetAuth(Text($"{scope.Russian} Утилита прочитает облачные списки Steam и покажет их перед удалением.",
            $"{scope.English} Review the Steam Cloud file list before confirming deletion."));
        SetQr(Text("Подключение…", "Connecting…"));
        Dialog.Visibility = Visibility.Visible;
        bool confirmed = false;
        UiText status;
        UiText[] details = [];
        try
        {
            var outcome = await Task.Run(async () =>
            {
                (UiText Message, UiText[] Details)? result = null;
                await steam.RunSession(account,
                    url => Dispatcher.InvokeAsync(() => ShowSessionQr(session, url)),
                    text => Dispatcher.InvokeAsync(() =>
                    {
                        SetStatus(text);
                        if (QrImage.Source == null) SetQr(text);
                    }),
                    session.Token,
                    async (cloud, id, ct) =>
                    {
                        void Update(Section game, List<Entry>? rows) => Dispatcher.Invoke(() =>
                        {
                            game.Live = rows;
                            game.LiveAccount = rows == null ? null : id;
                            game.Note = rows == null ? Text("Требуется повторная проверка", "Refresh required") : "";
                        });
                        void Report(UiText text) => Dispatcher.InvokeAsync(() => SetStatus(text));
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
                status = ex switch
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

    void EndOperation()
    {
        QrImage.Source = null;
        Dialog.Visibility = Visibility.Collapsed;
        active = null;
        Busy(false);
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
        using var session = new CancellationTokenSource();
        active = session;
        Busy(true);
        QrImage.Visibility = Visibility.Collapsed;
        SetQr(Text("Подключение…", "Connecting…"));
        SetAuth(Text("Подтверди вход в мобильном Steam Guard.", "Confirm sign-in in the Steam mobile app."));
        Dialog.Visibility = steam.HasSavedLogin ? Visibility.Collapsed : Visibility.Visible;
        try
        {
            var result = await Task.Run(() => steam.Scan(
                url => Dispatcher.InvokeAsync(() => ShowSessionQr(session, url)),
                message => Dispatcher.InvokeAsync(() => SetStatus(message)),
                session.Token));
            Present(result.Sections, result.Account);

        }
        catch (OperationCanceledException)
        {
            SetStatus(session.IsCancellationRequested ? Text("Сканирование остановлено.", "Scan stopped.")
                : Text("Steam прервал соединение.", "Steam disconnected."));
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or TimeoutException)
        {
            SetStatus(Message(ex));
        }
        catch (Exception ex) { SetStatus(Text($"Ошибка Steam · {ex.GetType().Name}", $"Steam error · {ex.GetType().Name}")); }
        finally
        {
            EndOperation();

        }
    }
}

