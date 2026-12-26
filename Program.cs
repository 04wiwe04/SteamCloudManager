using System.Windows;
using System.Globalization;

namespace SteamCloudManager;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        var app = new Application();
        if (args.Length != 2 || args[0] != "--self-test") return app.Run(new MainWindow());
        return SelfTest.Run(args[1]);
    }
}
