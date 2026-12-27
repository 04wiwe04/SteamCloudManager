using QRCoder;
using System.Windows;
using System.Windows.Media.Imaging;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

public partial class MainWindow
{
    private CancellationTokenSource? active;
    private UiText? qrError;
    private bool Busy => active != null;

    private void CancelLogin(object sender, RoutedEventArgs e) => CancelSignInOperation();

    private void CancelSignInOperation()
    {
        active?.Cancel();
        Dialog.Visibility = Visibility.Collapsed;
        QrImage.Source = null;
    }

    private static BitmapImage CreateQr(string text)
    {
        using var qr = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        using var enc = new PngByteQRCode(qr);
        using var stream = new MemoryStream(enc.GetGraphic(8));
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void ShowSessionQr(CancellationTokenSource session, string? url)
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
            QrImage.Source = CreateQr(url);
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

    private CancellationTokenSource BeginOperation()
    {
        active = new CancellationTokenSource();
        qrError = null;
        UpdateActions();
        QrImage.Visibility = Visibility.Collapsed;
        SetQr(Text("Подключение…", "Connecting…"));
        return active;
    }

    private void ReportSession(CancellationTokenSource session, UiText text) => Dispatcher.InvokeAsync(() =>
    {
        if (active != session || session.IsCancellationRequested) return;
        SetStatus(text);
        if (QrImage.Source == null) SetQr(text);
    });

    private void EndOperation()
    {
        QrImage.Source = null;
        Dialog.Visibility = Visibility.Collapsed;
        active = null;
        UpdateActions();
    }

    private async void OpenLogin(object sender, RoutedEventArgs e) => await StartLogin();

    private async Task StartLogin()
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
