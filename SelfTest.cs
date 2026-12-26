using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SteamKit2.Internal;

namespace SteamCloudManager;

internal static class SelfTest
{
    internal static int Run(string folder)
    {
        var dir = Path.GetFullPath(folder);
        Directory.CreateDirectory(dir);
        using var log = new StreamWriter(Path.Combine(dir, "test.txt"));
        log.AutoFlush = true;
        void Expect(bool ok, string test)
        {
            if (!ok) throw new Exception(test);
            log.WriteLine("OK " + test);
        }

        try
        {
            const ulong steamId = 76561197960265729;
            const string page = """
                <script>var g_steamID = "76561197960265729";</script><table>
                <tr><td>Example Game</td><td>2</td><td><a href="/account/remotestorageapp/?appid=40700">Show Files</a></td></tr>
                <tr><td>Steam Input</td><td>1</td><td><a href="https://store.steampowered.com/account/remotestorageapp?appid=241100">Show Files</a></td></tr>
                <tr><td>External</td><td><a href="https://example.net/account/remotestorageapp?appid=3">Invalid</a></td></tr>
                </table>
                """;
            var games = CloudIndex.Parse(page, steamId);
            Expect(games.Length == 2 && games[0].Name == "Example Game" && games[1].Id == 241100, "account index supplies names and AppIDs");
            foreach (var bad in new[] { "<html>Please sign in</html>", page.Replace(steamId.ToString(), "76561197960265730") })
            {
                bool blocked = false;
                try { CloudIndex.Parse(bad, steamId); }
                catch (InvalidDataException) { blocked = true; }
                Expect(blocked, "unverified index rejected");
            }
            Expect(CloudIndex.Parse("<a id='account_pulldown'>User</a><p>No cloud files</p>", steamId).Length == 0, "explicit empty index");
            Expect(CloudIndex.Parse("<a id='account_pulldown'>User</a><div></div>", steamId).Length == 0, "signed-in page without a list is probably empty");

            var sample = new CCloud_GetAppFileChangelist_Response();
            sample.path_prefixes.Add("%WinAppDataLocal%Game/");
            sample.files.Add(new() { file_name = "save.dat", path_prefix_index = 0, sha_file = new byte[20], raw_file_size = 5 });
            sample.files.Add(new() { file_name = "old.dat", persist_state = ECloudStoragePersistState.k_ECloudStoragePersistStateDeleted });
            var rows = SteamReader.Decode(sample);
            Expect(rows.Count == 2 && rows[0].Path == "%WinAppDataLocal%Game/save.dat" && rows[1].State == 2, "cloud filenames decoded");
            sample.is_only_delta = true;
            bool incomplete = false;
            try { SteamReader.Decode(sample); } catch (InvalidDataException) { incomplete = true; }
            Expect(incomplete, "partial file lists rejected");
            const string cloudPath = @"C:\Games\Example\profile.sav";
            var remote = rows[0] with { Path = cloudPath };
            Expect(remote.FileName == "profile.sav" && CloudDelete.Request(40700, remote.Path, 1).filename == cloudPath,
                "drive-like cloud key stays unchanged in Steam request");
            var second = rows[0] with { Path = "another.sav" };
            Expect(CloudDelete.MatchesSelection([rows[0], second], [second, rows[0]]) &&
                !CloudDelete.MatchesSelection([rows[0], second], [rows[0]]) &&
                !CloudDelete.MatchesSelection([rows[0], rows[0]], [rows[0]]), "deletion validates all selected paths");
            Expect(!CloudDelete.RemainingPaths(rows).Contains(rows[1].Path) && CloudDelete.RemainingPaths(rows).Contains(rows[0].Path), "deletion requires server verification");
            var original = rows[0];
            var changedCase = original with { Path = original.Path.ToUpperInvariant() };
            Expect(!CloudDelete.MatchesSelection([original], [original, changedCase]) &&
                !CloudDelete.MatchesSelection([original], [changedCase]) &&
                !CloudDelete.MatchesSelection([original], [original with { Timestamp = original.Timestamp + 1 }]) &&
                !CloudDelete.MatchesSelection([original], [original with { Bytes = original.Bytes + 1 }]) &&
                !CloudDelete.MatchesSelection([original], [original with { Sha = new string('B', 40) }]) &&
                !CloudDelete.MatchesSelection([original], [original with { State = 2 }]), "ambiguous and changed files blocked");
            var large = Enumerable.Range(1, 10000).Select(i => original with { Path = $"game/{i}.sav" }).ToArray();
            Expect(CloudDelete.MatchesSelection(large, large.Reverse().ToArray()), "10000 reordered entries verified");
            var request = CloudDelete.Request(40700, rows[0].Path, 1);
            Expect(request.appid == 40700 && request.filename == rows[0].Path && request.is_explicit_delete, "exact delete request");
            var cache = new SteamReader.LoginCache();
            cache.Remember(new("123", "test-user", "synthetic"));
            Expect(cache.ForAccount("123") != null && cache.ForAccount("456") == null, "login tied to account");
            cache.Forget();
            Expect(cache.ForAccount(null) == null && SteamReader.Qr("test-only").PixelWidth > 128, "login clearing and QR");
            games[0].Live = [.. rows, second];
            games[0].LiveAccount = "123";
            games[1].Live = [new Entry("preferences.vdf", 912, 1704000000, new string('A', 40), 0)];
            games[1].LiveAccount = "123";
            var testStorage = new WindowsSteamLogin("SteamCloudManager/SelfTest/" + Guid.NewGuid().ToString("N"));
            var w = new MainWindow(restoreLogin: false, storage: testStorage);
            Expect(w.Apps.Items.Count == 0 && !w.DeleteGames.IsEnabled, "starts without local catalogue");
            Expect(w.Welcome.Visibility == Visibility.Visible && w.WelcomeConnect.IsEnabled &&
                w.CloudContent.Visibility == Visibility.Collapsed && w.Connect.Visibility == Visibility.Collapsed,
                "signed-out window shows the welcome action in place of the file controls");
            w.EnglishFlag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(Equals(w.WelcomeConnect.Content, "Sign in to Steam") && w.Status.Text == "Signed out",
                "English switches the welcome text and existing status");
            w.RussianFlag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(Equals(w.WelcomeConnect.Content, "Войти в Steam"), "Russian restores the welcome text");
            w.Present(games, "123");
            Expect(w.Apps.Items.Count == 2 && w.Files.Items.Count == 2, "cloud entries displayed without tombstones");
            Expect(w.Welcome.Visibility == Visibility.Collapsed && w.CloudContent.Visibility == Visibility.Visible &&
                w.Connect.Visibility == Visibility.Visible, "loaded account shows the cloud workspace");

            void Preview(string name, int width, int height)
            {
                var view = (Grid)w.Content;
                view.Background = w.Background;
                view.Measure(new Size(width, height));
                view.Arrange(new Rect(0, 0, width, height));
                view.UpdateLayout();
                w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                view.UpdateLayout();
                var render = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                render.Render(view);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(render));
                using var output = File.Create(Path.Combine(dir, name + ".png"));
                png.Save(output);
            }
            Preview("preview", 1150, 744);
            var confirmation = new DeleteDetails("Test", "Steam Cloud", [cloudPath], true);
            Expect(confirmation.Dismiss.IsDefault && confirmation.Dismiss.IsCancel &&
                !confirmation.RemoveFiles.IsDefault && confirmation.Paths.Text == cloudPath,
                "confirmation defaults to cancel and displays the exact path");
            confirmation.Close();

            w.PathFilter.Text = "save.dat";
            Expect(w.Files.Items.Count == 1 && w.FileCount.Text == "1 / 2", "file search counts active entries only");
            w.PathFilter.Clear();
            w.Files.SelectAll();
            Expect(w.DeleteCloud.IsEnabled && w.DeleteCloud.Content.ToString()!.Contains("(2)"), "group file deletion");
            w.Apps.SelectAll();
            Expect(w.DeleteGames.IsEnabled && w.Apps.SelectedItems.Count == 2 &&
                Equals(w.DeleteGames.Content, "Удалить все файлы выбранных игр…"), "group deletion uses explicit all-files label");
            w.Files.SelectAll();
            w.EnglishFlag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Preview("compact", 810, 480);
            Expect(w.Apps.SelectedItems.Count == 2 && w.Files.SelectedItems.Count == 2 &&
                Equals(w.Files.Columns[2].Header, "Modified") && rows[0].Size.EndsWith(" B") &&
                Equals(w.DeleteGames.Content, "Delete all files for selected games…"),
                "English updates the workspace while preserving both selections");
            w.RussianFlag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(Equals(w.Files.Columns[2].Header, "Изменён") && rows[0].Size.EndsWith(" Б"),
                "Russian updates column captions and file units");
            w.Search.Text = "example";
            Expect(w.Apps.Items.Count == 1 && w.Apps.Items[0] == games[0], "case-insensitive name search");
            w.Search.Text = "241100";
            Expect(w.Apps.Items.Count == 1 && w.Apps.Items[0] == games[1], "AppID search");
            w.Search.Clear();
            Expect(w.Apps.Items.Count == 2, "clearing search restores complete list");
            var unavailable = new Section(10002, "Unavailable") { Note = "AccessDenied" };
            var unknown = new Section(10003, "Unknown state") { Live = [rows[0] with { State = 9 }] };
            games[0].Live = [rows[1], rows[0] with { State = 1 }];
            w.Present([games[0], games[1], unavailable, unknown], "123");
            Expect(w.Apps.Items.Count == 3 && !w.Apps.Items.Contains(games[0]) &&
                w.Apps.Items.Contains(unavailable) && w.Apps.Items.Contains(unknown),
                "hide deleted/excluded-only sections and retain unreadable or uncertain sections");
            w.Search.Text = games[0].Label;
            Expect(w.Apps.Items.Count == 0, "search does not bring back empty sections");
            w.Search.Clear();
            w.Present([unavailable], "123");
            Expect(w.CloudContent.Visibility == Visibility.Visible && w.Apps.Items.Contains(unavailable),
                "unreadable section alone does not trigger the empty screen");
            games[1].Live = [];
            w.Present(games, "123");
            Expect(w.Apps.Items.Count == 0 && w.WelcomeTitle.Text == "Скорее всего, ваше облако пустое" && !w.DeleteGames.IsEnabled,
                "after final game is emptied the workspace shows an empty cloud");
            try
            {
                Expect(testStorage.Load() == null, "credential starts absent");
                var fixture = new SteamReader.SessionLogin("123", "test-user", "test-only-token");
                testStorage.Save(fixture);
                Expect(testStorage.Load() == fixture, "credential round-trip through Windows");
                testStorage.Forget();
                Expect(testStorage.Load() == null, "sign-out removes the credential");
            }
            finally { testStorage.Forget(); }
            w.Present([], "123");
            Preview("empty", 810, 480);
            Expect(w.WelcomeTitle.TextWrapping == TextWrapping.Wrap, "long empty-cloud title wraps");
            Expect(w.CloudContent.Visibility == Visibility.Collapsed && w.Welcome.Visibility == Visibility.Visible &&
                w.Connect.Visibility == Visibility.Collapsed && !w.DeleteGames.IsEnabled &&
                w.WelcomeTitle.Text == "Скорее всего, ваше облако пустое" &&
                Equals(w.WelcomeConnect.Content, "Обновить облако") && w.Meter.Text.Length == 0, "likely empty keeps signed-in refresh available");
            w.EnglishFlag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Preview("empty-en", 810, 480);
            Expect(w.WelcomeTitle.Text == "Your Steam Cloud is probably empty", "likely empty text switches to English");
            w.RussianFlag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(w.WelcomeTitle.Text == "Скорее всего, ваше облако пустое", "empty screen switches back to Russian");
            w.Connect.IsEnabled = false;
            w.ForgetSteam.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(w.Connect.IsEnabled, "idle state restores refresh action");
            Expect(w.Apps.Items.Count == 0 && !w.DeleteGames.IsEnabled, "sign-out clears the account view");
            Expect(w.Welcome.Visibility == Visibility.Visible && w.CloudContent.Visibility == Visibility.Collapsed,
                "sign-out restores welcome screen");
            Preview("welcome", 1150, 744);
            w.Close();
            log.WriteLine("PASS");
            return 0;
        }
        catch (Exception ex) { log.WriteLine(ex); return 1; }
    }
}
