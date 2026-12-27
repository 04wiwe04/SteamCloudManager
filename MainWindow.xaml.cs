using System.Windows;
using System.Windows.Controls;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public partial class MainWindow : Window
{
    private readonly SteamReader steam = new();
    private Section[] sections = [];
    private string? cloudAccount;
    private Section? current;
    private bool selecting;
    private bool ShowEmptyCloud => cloudAccount != null && sections.All(app => app.ConfirmedEmpty);
    private UiText statusText;
    private UiText authText;
    private UiText qrText;

    public MainWindow()
    {
        InitializeComponent();
        Rebuild();
        SetStatus(Text("Вход не выполнен", "Signed out"));
        ApplyLanguage();
        Closing += (_, _) => active?.Cancel();
        Loaded += RestoreRememberedLogin;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && Dialog.IsVisible) CancelSignInOperation();
        };
    }

    private async void RestoreRememberedLogin(object sender, RoutedEventArgs e)
    {
        Loaded -= RestoreRememberedLogin;
        try
        {
            steam.RestoreLogin();
            if (!steam.HasSavedLogin) return;
            RememberLogin.IsChecked = true;
            await StartLogin();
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

    private void SetStatus(UiText text)
    {
        statusText = text;
        Status.Text = text;
        Status.ToolTip = text.Value;
    }

    private void SetAuth(UiText text) { authText = text; AuthNote.Text = text; }
    private void SetQr(UiText text) { qrText = text; QrHint.Text = text; }

    private void ApplyLanguage()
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
        UpdateProgress();
        var selectedFiles = Files.SelectedItems.OfType<Entry>().ToArray();
        Files.Items.Refresh();
        foreach (var file in selectedFiles)
            if (!Files.SelectedItems.Contains(file)) Files.SelectedItems.Add(file);
        UpdateEmptyState();
        UpdateFileSelection();
    }

    private void Present(Section[] data, string account)
    {
        sections = data;
        cloudAccount = account;
        int skipped = sections.Count(app => app.ActiveFiles == null);
        SetStatus(ShowEmptyCloud ? (UiText)""
            : skipped == 0 ? Text("Облако обновлено.", "Cloud refreshed.")
            : Text($"Steam не вернул файлы для {skipped} разделов.", $"Steam did not return files for {skipped} sections."));
        Rebuild();
        UpdateProgress();
    }

    private void UpdateWelcome()
    {
        bool signedIn = cloudAccount != null;
        bool empty = ShowEmptyCloud;
        Welcome.Visibility = !signedIn || empty ? Visibility.Visible : Visibility.Collapsed;
        CloudContent.Visibility = Connect.Visibility = signedIn && !empty ? Visibility.Visible : Visibility.Collapsed;
        WelcomeTitle.Text = empty
            ? T("Скорее всего, ваше облако пустое", "Your Steam Cloud is probably empty")
            : T("Откройте Steam Cloud", "Open Steam Cloud");
        WelcomeHint.Text = Busy ? T("Загружаем игры и файлы из вашего Steam Cloud.", "Loading your games and files from Steam Cloud.")
            : empty ? T("Обновите облако, чтобы проверить ещё раз.", "Refresh the cloud to check again.")
            : T("Войдите в Steam, чтобы увидеть игры и файлы, сохранённые в облаке.", "Sign in to Steam to see your games and files stored in the cloud.");
        RememberLogin.Visibility = signedIn || Busy ? Visibility.Collapsed : Visibility.Visible;
        WelcomeConnect.Content = Busy ? T("Остановить", "Stop")
            : signedIn ? T("Обновить облако", "Refresh cloud") : T("Войти в Steam", "Sign in to Steam");
        Connect.Content = Busy ? T("Остановить", "Stop") : T("Обновить облако", "Refresh cloud");
    }

    private void UpdateActions()
    {
        Connect.IsEnabled = true;
        UpdateWelcome();
        ForgetSteam.IsEnabled = !Busy;
        ForgetSteam.Visibility = cloudAccount == null && !steam.HasSavedLogin ? Visibility.Collapsed : Visibility.Visible;
        UpdateFileSelection();
        UpdateDeleteGames();
    }

    private void UpdateProgress()
    {
        if (cloudAccount == null || ShowEmptyCloud) { Meter.Text = ""; return; }
        int read = sections.Count(app => app.ActiveFiles != null);
        int files = sections.Sum(app => app.LiveCount ?? 0);
        Meter.Text = T($"Проверено разделов {read}/{sections.Length} · Файлы {files}", $"Sections checked {read}/{sections.Length} · Files {files}");
    }

    private void Rebuild()
    {
        if (Search == null || Apps == null) return;
        var query = Search.Text.Trim();
        var rows = sections.Where(app => !app.ConfirmedEmpty &&
            (app.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || app.Label.Contains(query)))
            .OrderByDescending(app => app.HasName).ThenBy(app => app.Name).ThenBy(app => app.Id).ToArray();
        uint? previous = current?.Id;
        selecting = true;
        try
        {
            Apps.ItemsSource = rows;
            Apps.SelectedItem = rows.FirstOrDefault(app => app.Id == previous) ?? rows.FirstOrDefault();
        }
        finally { selecting = false; }
        SelectCurrentApp();
    }

    private void FilterApps(object sender, TextChangedEventArgs e) => Rebuild();

    private void UpdateDeleteGames()
    {
        var count = Apps.SelectedItems.Count;
        DeleteGames.IsEnabled = cloudAccount != null && !Busy && count > 0;
    }

    private void ChooseApp(object sender, SelectionChangedEventArgs e) => SelectCurrentApp();

    private void SelectCurrentApp()
    {
        if (selecting || Files == null) return;
        UpdateDeleteGames();
        current = Apps.SelectedItem as Section;
        UpdateSectionText();
        if (PathFilter.Text.Length > 0) PathFilter.Clear();
        else UpdateFileList();
    }

    private void UpdateSectionText()
    {
        Category.Text = current?.Sub ?? "";
        TitleText.Text = current?.Name ?? (cloudAccount == null
            ? "Steam Cloud"
            : T("Разделы не найдены", "No sections found"));
        SectionStats.Text = current?.LiveCount is int n ? T($"Файлы: {n}  ·  {current.Size}", $"Files: {n}  ·  {current.Size}") : "";
        Explainer.Text = current?.Note.Value ?? "";
        Explainer.Visibility = Explainer.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FilterFiles(object sender, TextChangedEventArgs e) => UpdateFileList();

    private void UpdateFileList()
    {
        if (Files == null || Empty == null || PathFilter == null) return;
        var query = PathFilter.Text.Trim();
        var available = current?.ActiveFiles ?? [];
        var shown = available.Where(file => file.Path.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        Files.ItemsSource = shown;
        Empty.Visibility = shown.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateEmptyState();
        FileCount.Text = current?.ActiveFiles == null ? "" : $"{shown.Length} / {current.LiveCount}";
        UpdateFileSelection();
    }

    private void UpdateEmptyState()
    {
        Empty.Text = cloudAccount == null ? T("Войдите через Steam Guard, чтобы открыть облако аккаунта.", "Sign in with Steam Guard to view the cloud.")
            : current == null ? T("По этому запросу разделы не найдены.", "No sections match your search.")
            : current.ActiveFiles == null ? T("Steam пока не вернул файлы этого раздела.", "Steam has not returned files for this section.")
            : current.LiveCount == 0 ? T("В этом разделе нет учтённых файлов.", "There are no active files in this section.")
            : T("Файлы по этому запросу не найдены.", "No files match your search.");
    }

    private void ReadDetail(object sender, SelectionChangedEventArgs e) => UpdateFileSelection();

    private void UpdateFileSelection()
    {
        if (Files == null || Detail == null) return;
        int eligible = SelectedCloudFiles().Count();
        DeleteCloud.IsEnabled = !Busy && current?.LiveAccount != null && eligible > 0;
        DeleteCloud.Content = eligible > 1 ? T($"Удалить файлы ({eligible})…", $"Delete files ({eligible})…") : T("Удалить файлы…", "Delete files…");
        Detail.Text = Files.SelectedItems.Count > 1 ? T($"Выделено {Files.SelectedItems.Count} · Ctrl+C копирует строки.",
            $"{Files.SelectedItems.Count} selected · Ctrl+C copies rows.")
            : (Files.SelectedItem as Entry)?.Path ?? "";
    }

    private void ForgetSteamLogin(object sender, RoutedEventArgs e)
    {
        if (Busy) return;
        try { steam.SignOut(); }
        catch (InvalidOperationException ex) { SetStatus(Message(ex)); return; }
        RememberLogin.IsChecked = false;
        sections = [];
        cloudAccount = null;
        current = null;
        Search.Clear();
        UpdateActions();
        Rebuild();
        UpdateProgress();
        SetStatus(Text("Вход не выполнен", "Signed out"));
    }
}
