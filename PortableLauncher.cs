using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Steam Cloud Manager")]
[assembly: AssemblyProduct("Steam Cloud Manager")]

internal static class PortableLauncher
{
    [STAThread]
    private static int Main()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SteamCloudManager-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        int exitCode;
        try
        {
            if (Directory.Exists(folder) || File.Exists(folder))
                throw new IOException("Временная папка уже существует.");
            Directory.CreateDirectory(folder);
            created = true;
            string child = Path.Combine(folder, "SteamCloudManager.App.exe");
            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload"))
            using (FileStream output = new FileStream(child, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (payload == null) throw new InvalidDataException("Сборка приложения отсутствует.");
                payload.CopyTo(output);
            }

            var start = new ProcessStartInfo(child);
            start.UseShellExecute = false;
            start.WorkingDirectory = folder;
            start.EnvironmentVariables["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = Path.Combine(folder, "runtime");
            start.EnvironmentVariables["TEMP"] = folder;
            start.EnvironmentVariables["TMP"] = folder;
            using (Process process = Process.Start(start))
            {
                if (process == null) throw new InvalidOperationException("Не удалось запустить приложение.");
                process.WaitForExit();
                exitCode = process.ExitCode;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Steam Cloud Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
            exitCode = 1;
        }

        if (created)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, true);
                    return exitCode;
                }
                catch (IOException) { Thread.Sleep(150); }
                catch (UnauthorizedAccessException) { Thread.Sleep(150); }
            }
            MessageBox.Show("Windows удерживает временные файлы. Папка: " + folder,
                "Steam Cloud Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 3;
        }
        return exitCode;
    }
}
