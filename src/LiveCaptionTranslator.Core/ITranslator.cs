namespace LiveCaptionTranslator.Core;

/// <summary>The minimal surface both the online and local translation backends expose.</summary>
public interface ITranslator : IDisposable
{
    Task<TranslationResult> TranslateAsync(
        string sourceText,
        IReadOnlyList<TranslationPair>? context = null,
        Action<string>? onDelta = null,
        CancellationToken cancellationToken = default,
        SourceLanguage sourceLanguage = SourceLanguage.English);

    /// <summary>Eagerly load any local model. Online backends have nothing to load.</summary>
    Task LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Release any local model memory. Online backends have nothing to unload.</summary>
    Task UnloadAsync(CancellationToken cancellationToken = default);
}
