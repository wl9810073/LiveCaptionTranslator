namespace LiveCaptionTranslator.Core;

public enum SourceLanguage
{
    English = 0,
    Japanese = 1,
    German = 2,
    Russian = 3,
}

/// <summary>
/// One small place to describe a source language. Adding a language here plus its
/// translation wording is enough to make it available to both translation backends.
/// </summary>
public static class SourceLanguageCatalog
{
    public static IReadOnlyList<SourceLanguage> All { get; } = new[]
    {
        SourceLanguage.English,
        SourceLanguage.Japanese,
        SourceLanguage.German,
        SourceLanguage.Russian,
    };

    public static string GetDisplayName(SourceLanguage language)
    {
        return language switch
        {
            SourceLanguage.English => "英语",
            SourceLanguage.Japanese => "日语",
            SourceLanguage.German => "德语",
            SourceLanguage.Russian => "俄语",
            _ => throw new ArgumentOutOfRangeException(nameof(language)),
        };
    }

    /// <summary>Name used inside the local model's English system prompt.</summary>
    public static string GetPromptName(SourceLanguage language)
    {
        return language switch
        {
            SourceLanguage.English => "English",
            SourceLanguage.Japanese => "Japanese",
            SourceLanguage.German => "German",
            SourceLanguage.Russian => "Russian",
            _ => throw new ArgumentOutOfRangeException(nameof(language)),
        };
    }
}
