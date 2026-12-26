namespace LiveCaptionTranslator.Core;

/// <summary>
/// Tuning for turning repeatedly revised Live Captions snapshots into committed sentences.
/// Times are measured from the timestamps supplied to <see cref="CaptionStabilizer.Push"/>.
/// </summary>
public sealed record CaptionStabilizerOptions
{
    /// <summary>
    /// A sentence ending that is already followed by more recognized text only needs this
    /// short stability window. Live Captions has clearly moved on to another word.
    /// </summary>
    public int InternalSentenceStableMilliseconds { get; init; } = 500;

    /// <summary>
    /// A sentence ending at the very end of the current caption needs a longer window.
    /// Live Captions often adds a provisional period, then removes it as it hears the
    /// next words, so committing at the first period would create a false sentence.
    /// </summary>
    public int EndSentenceStableMilliseconds { get; init; } = 1400;

    /// <summary>
    /// Fallback for long speech without sentence punctuation: commit the stable prefix
    /// once it has been unchanged for this long.
    /// </summary>
    public int PauseStableMilliseconds { get; init; } = 5000;

    /// <summary>
    /// Do not use the punctuation-less fallback for tiny fragments.
    /// </summary>
    public int MinimumPauseCommitCharacters { get; init; } = 20;

    /// <summary>
    /// How many committed Unicode letters/digits are remembered as an anchor for locating
    /// the boundary in the next snapshot. Character-level anchors work for spaced languages
    /// and for unspaced Japanese text. Live Captions can revise old text, so the anchor is
    /// matched approximately rather than by assuming an exact prefix.
    /// </summary>
    public int AnchorCharacterCount { get; init; } = 40;

    /// <summary>
    /// A blank caption display for this long means the previous utterance is over. New text
    /// after that point starts a fresh alignment context and may repeat an earlier sentence.
    /// </summary>
    public int ClearResetMilliseconds { get; init; } = 800;

    internal void Validate()
    {
        if (InternalSentenceStableMilliseconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(InternalSentenceStableMilliseconds));
        }

        if (EndSentenceStableMilliseconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(EndSentenceStableMilliseconds));
        }

        if (PauseStableMilliseconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(PauseStableMilliseconds));
        }

        if (MinimumPauseCommitCharacters <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MinimumPauseCommitCharacters));
        }

        if (AnchorCharacterCount is < 4 or > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(AnchorCharacterCount));
        }

        if (ClearResetMilliseconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ClearResetMilliseconds));
        }
    }
}
