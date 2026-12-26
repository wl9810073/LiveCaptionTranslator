using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.App;

public enum TranslationBackend
{
    Online,
    Local,
}

public sealed record AppSettings
{
    public const double DefaultWidth = 1000;
    public const double DefaultHeight = 160;
    public const double DefaultBottomMargin = 80;

    public TranslationBackend TranslationBackend { get; init; } = TranslationBackend.Online;

    public SourceLanguage SourceLanguage { get; init; } = SourceLanguage.English;

    public double TranslationFontSize { get; init; } = 32;

    public double BackgroundOpacity { get; init; } = 0.78;

    /// <summary>Saved outer position and size. Null position means place at bottom centre.</summary>
    public double? OverlayLeft { get; init; }

    public double? OverlayTop { get; init; }

    public double OverlayWidth { get; init; } = DefaultWidth;

    public double OverlayHeight { get; init; } = DefaultHeight;

    public AppSettings Normalize()
    {
        var left = OverlayLeft;
        var top = OverlayTop;
        if (left is null || top is null || !double.IsFinite(left.Value) || !double.IsFinite(top.Value))
        {
            left = null;
            top = null;
        }

        return new AppSettings
        {
            TranslationBackend = Enum.IsDefined(TranslationBackend) ? TranslationBackend : TranslationBackend.Online,
            SourceLanguage = Enum.IsDefined(SourceLanguage) ? SourceLanguage : SourceLanguage.English,
            TranslationFontSize = double.IsFinite(TranslationFontSize)
                ? Math.Clamp(TranslationFontSize, 20, 56)
                : 32,
            BackgroundOpacity = double.IsFinite(BackgroundOpacity)
                ? Math.Clamp(BackgroundOpacity, 0.35, 0.95)
                : 0.78,
            OverlayLeft = left,
            OverlayTop = top,
            OverlayWidth = double.IsFinite(OverlayWidth) ? Math.Clamp(OverlayWidth, 360, 4096) : DefaultWidth,
            OverlayHeight = double.IsFinite(OverlayHeight) ? Math.Clamp(OverlayHeight, 82, 4096) : DefaultHeight,
        };
    }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LiveCaptionTranslator");

    public string FilePath => Path.Combine(_folder, "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(
                File.ReadAllText(FilePath),
                JsonOptions);
            return (settings ?? new AppSettings()).Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("Loading settings", ex);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var tempPath = FilePath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(settings.Normalize(), JsonOptions));
            File.Move(tempPath, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Settings persistence must never stop the translator from running.
            Log.Error("Saving settings", ex);
        }
    }
}
