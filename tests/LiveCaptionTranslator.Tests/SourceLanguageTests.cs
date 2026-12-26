using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.Tests;

public sealed class SourceLanguageTests
{
    [Fact]
    public void LanguageCatalogContainsTheFourRequestedLanguagesInOrder()
    {
        Assert.Equal(
            new[]
            {
                SourceLanguage.English,
                SourceLanguage.Japanese,
                SourceLanguage.German,
                SourceLanguage.Russian,
            },
            SourceLanguageCatalog.All);
        Assert.Equal(
            new[] { "英语", "日语", "德语", "俄语" },
            SourceLanguageCatalog.All.Select(SourceLanguageCatalog.GetDisplayName).ToArray());
        Assert.Equal(
            new[] { "English", "Japanese", "German", "Russian" },
            SourceLanguageCatalog.All.Select(SourceLanguageCatalog.GetPromptName).ToArray());
    }
}
