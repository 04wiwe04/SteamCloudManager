using System.Windows;
using System.Globalization;

namespace SteamCloudManager;

public static class Program
{
    [STAThread]
    public static int Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        return new Application().Run(new MainWindow());
    }
}
