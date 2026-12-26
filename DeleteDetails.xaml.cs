using System.Windows;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public partial class DeleteDetails : Window
{
    internal DeleteDetails(string title, string summary, IEnumerable<string> lines, bool confirm)
    {
        InitializeComponent();
        Title = title;
        Summary.Text = summary;
        Paths.Text = string.Join(Environment.NewLine, lines);
        Dismiss.Content = confirm ? T("Отмена", "Cancel") : T("Закрыть", "Close");
        RemoveFiles.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        RemoveFiles.Content = T("Удалить выбранные файлы", "Delete selected files");
        Loaded += (_, _) => Dismiss.Focus();
    }

    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
