using Microsoft.Win32;

namespace LiveCaptionTranslator.App;

/// <summary>
/// Registers this installation in the current user's login Run key. The existing launcher
/// starts the app with a hidden window, so signing in is all that is needed before opening
/// Windows Live Captions. The value is refreshed whenever the app starts, which also repairs
/// the path after the folder is moved.
/// </summary>
internal static class AutoStart
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "LiveCaptionTranslator";

    public static void EnsureRegistered()
    {
        try
        {
            var launcher = FindLauncher(AppContext.BaseDirectory);
            if (launcher is null)
            {
                return;
            }

            var wscript = Path.Combine(Environment.SystemDirectory, "wscript.exe");
            var command = $"\"{wscript}\" //nologo \"{launcher}\"";
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is not null
                && !string.Equals(key.GetValue(ValueName) as string, command, StringComparison.Ordinal))
            {
                key.SetValue(ValueName, command, RegistryValueKind.String);
            }
        }
        catch (Exception ex)
        {
            // Auto-start is a convenience; never prevent the translator from running.
            Log.Error("Registering auto-start", ex);
        }
    }

    private static string? FindLauncher(string baseDirectory)
    {
        for (var directory = new DirectoryInfo(baseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidates = new[]
            {
                Path.Combine(directory.FullName, "启动翻译器.vbs"),
                Path.Combine(directory.FullName, "release", "启动翻译器.vbs"),
                Path.Combine(directory.FullName, "tools", "launch-hidden.vbs"),
            };
            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
