using System.IO;

namespace LiveCaptionTranslator.App;

internal static class Log
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LiveCaptionTranslator",
        "logs");

    public static void Error(string context, Exception exception)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, "app.log");
            if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
            {
                File.Move(path, path + ".old", overwrite: true);
            }

            File.AppendAllText(
                path,
                $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] {context}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Logging is best-effort only.
        }
    }
}
