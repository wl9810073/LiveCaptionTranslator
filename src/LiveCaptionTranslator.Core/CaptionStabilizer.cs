using System.Text;
using System.Text.RegularExpressions;

namespace LiveCaptionTranslator.Core;

/// <summary>
/// Turns the changing text shown by Windows Live Captions into committed sentences.
///
/// Windows 11 keeps a growing transcript in the caption TextBlock, and it may revise
/// earlier words or punctuation later. The stabilizer keeps an approximate anchor made
/// from the last committed words. A new snapshot is aligned against that anchor, so an
/// old-word correction does not make the whole transcript look new again.
/// </summary>
public sealed class CaptionStabilizer
{
    private const double FuzzyAnchorThreshold = 0.8;
    private const int AcceptedDebugLimit = 4096;
    private const int MaximumCommitsPerPush = 8;

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    // Character anchors (not words) work for English, German, Russian and unspaced Japanese.
    private static readonly Regex Word = new(@"[\p{L}\p{N}]", RegexOptions.Compiled);
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "vs", "etc", "e.g", "i.e",
        "no", "fig", "inc", "ltd", "co", "dept", "est", "approx", "gen", "gov", "sgt",
        "capt", "lt", "rev", "hon", "a.m", "p.m", "u.s", "u.k", "eg", "ie",
    };

    private readonly CaptionStabilizerOptions _options;
    private readonly List<HistoryEntry> _history = new();
    private readonly List<string> _anchorTokens = new();
    private readonly List<string> _none = new();

    private string _acceptedText = string.Empty;
    private int _lastCommittedTokenCount;
    private DateTimeOffset? _emptySince;

    public CaptionStabilizer(CaptionStabilizerOptions? options = null)
    {
        _options = options ?? new CaptionStabilizerOptions();
        _options.Validate();
    }

    /// <summary>The tail of committed transcript text, kept for diagnostics only.</summary>
    public string AcceptedText => _acceptedText;

    /// <summary>
    /// Call once when a new Live Captions session begins. Complete old sentences already
    /// on screen are treated as history and are not translated again; a trailing partial
    /// sentence that already has no ending punctuation remains eligible for translation
    /// unless <paramref name="keepTrailingSentence"/> is false (used by Clear Screen to
    /// treat everything currently on screen as already seen).
    /// </summary>
    public void SeedExistingText(string? rawText, bool keepTrailingSentence = true)
    {
        ResetCore();
        var snapshot = Normalize(rawText);
        if (snapshot.Length == 0)
        {
            return;
        }

        var cut = keepTrailingSentence
            ? FindLastSentenceBoundary(snapshot, snapshot.Length, requireFollowingText: false)
            : snapshot.Length;
        if (cut <= 0)
        {
            return;
        }

        var history = snapshot[..cut].Trim();
        var tokens = Tokenize(history);
        if (tokens.Count == 0)
        {
            return;
        }

        AppendAnchorTokens(tokens.Select(token => token.Normalized));
        _lastCommittedTokenCount = tokens.Count;
        _acceptedText = LimitAcceptedText(history);
    }

    /// <summary>
    /// Committed sentences in this call, in order. May be empty.
    /// </summary>
    public IReadOnlyCollection<string> Push(string? rawText, DateTimeOffset timestamp)
    {
        var snapshot = Normalize(rawText);

        if (snapshot.Length == 0)
        {
            if (_emptySince is null)
            {
                _emptySince = timestamp;
            }

            if ((timestamp - _emptySince.Value).TotalMilliseconds >= _options.ClearResetMilliseconds)
            {
                Reset();
            }

            return _none;
        }

        if (_emptySince is not null)
        {
            var blankDuration = (timestamp - _emptySince.Value).TotalMilliseconds;
            _emptySince = null;
            if (blankDuration >= _options.ClearResetMilliseconds)
            {
                Reset();
            }
        }

        List<string>? committed = null;

        for (var pass = 0; pass < MaximumCommitsPerPush; pass++)
        {
            var extraction = ExtractTail(snapshot);
            var tail = extraction.Tail;
            if (tail.Length == 0)
            {
                break;
            }

            _history.Add(new HistoryEntry(timestamp, tail));
            TrimHistory(timestamp);

            var cut = 0;

            // Internal sentence end: another word already follows, so a short stability
            // window is enough. This is the fast path for continuous speech.
            var stableInternal = StablePrefixLength(
                timestamp,
                _options.InternalSentenceStableMilliseconds,
                tail);
            if (stableInternal > 0)
            {
                cut = FindLastSentenceBoundary(tail, stableInternal, requireFollowingText: true);
            }

            // Sentence end at the frontier of recognition: wait much longer, because a
            // provisional period can disappear when Live Captions hears more words.
            if (cut <= 0)
            {
                var stableEnd = StablePrefixLength(
                    timestamp,
                    _options.EndSentenceStableMilliseconds,
                    tail);
                if (stableEnd > 0)
                {
                    cut = FindLastSentenceBoundary(tail, stableEnd, requireFollowingText: false);
                }
            }

            // No punctuation at all: fall back to a long pause and only complete words.
            if (cut <= 0)
            {
                var stablePause = StablePrefixLength(
                    timestamp,
                    _options.PauseStableMilliseconds,
                    tail);
                if (stablePause > 0)
                {
                    cut = FindPauseCut(tail, stablePause);
                }
            }

            if (cut <= 0)
            {
                break;
            }

            var piece = tail[..cut].Trim();
            if (piece.Length == 0)
            {
                break;
            }

            var tokenCount = Tokenize(piece).Count;
            if (tokenCount == 0)
            {
                // Punctuation can only confirm a sentence; it is never a subtitle by itself.
                break;
            }

            AppendAccepted(piece, tokenCount, extraction.CommittedTokenCount);
            (committed ??= new List<string>()).Add(piece);

            // Text left after a commit must earn its own stability window.
            _history.Clear();
        }

        return committed is null ? _none : committed;
    }

    /// <summary>
    /// Forget all alignment and timing history, for example when the Live Captions window
    /// was closed or its source language was changed.
    /// </summary>
    public void Reset()
    {
        ResetCore();
        _emptySince = null;
    }

    private void ResetCore()
    {
        _acceptedText = string.Empty;
        _anchorTokens.Clear();
        _history.Clear();
        _lastCommittedTokenCount = 0;
    }

    private static string Normalize(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        var withoutInvisible = rawText.Replace("\u200B", string.Empty, StringComparison.Ordinal)
            .Replace("\uFEFF", string.Empty, StringComparison.Ordinal);
        return Whitespace.Replace(withoutInvisible, " ").Trim();
    }

    private Extraction ExtractTail(string snapshot)
    {
        if (_anchorTokens.Count == 0)
        {
            return new Extraction(snapshot, -1);
        }

        var tokens = Tokenize(snapshot);
        if (tokens.Count == 0)
        {
            return new Extraction(snapshot, -1);
        }

        var matchIndex = FindAnchorMatch(tokens);
        if (matchIndex < 0)
        {
            // The snapshot was replaced by unrelated text. Treat it as new rather than stalling.
            return new Extraction(snapshot, -1);
        }

        _lastCommittedTokenCount = matchIndex + 1;

        var start = tokens[matchIndex].End;
        while (start < snapshot.Length
            && (char.IsWhiteSpace(snapshot[start]) || IsBoundarySkippablePunctuation(snapshot[start])))
        {
            start++;
        }

        return new Extraction(snapshot[start..], matchIndex + 1);
    }

    private int FindAnchorMatch(IReadOnlyList<WordToken> tokens)
    {
        var anchorCount = _anchorTokens.Count;
        var previousCount = _lastCommittedTokenCount;

        // Usual case: the whole anchor is still present, maybe after an edit elsewhere.
        var index = FindExactOccurrence(tokens, _anchorTokens, previousCount);
        if (index >= 0)
        {
            return index;
        }

        // The display scrolled or an early anchor word was revised. Match the longest
        // exact suffix of the anchor that still occurs at the committed boundary.
        var minimumSuffix = anchorCount <= 4 ? 1 : 4;
        for (var length = anchorCount - 1; length >= minimumSuffix; length--)
        {
            var suffix = _anchorTokens.GetRange(anchorCount - length, length);
            index = FindExactOccurrence(tokens, suffix, previousCount);
            if (index >= 0)
            {
                return index;
            }
        }

        // A short word inside the anchor was changed by Live Captions (for example
        // "second" becoming "1st"). Allow a small word-level mismatch in the full anchor.
        if (anchorCount >= 3)
        {
            return FindFuzzyOccurrence(tokens, previousCount);
        }

        return -1;
    }

    private static int FindExactOccurrence(
        IReadOnlyList<WordToken> tokens,
        IReadOnlyList<string> pattern,
        int previousCommittedCount)
    {
        var patternLength = pattern.Count;
        var bestIndex = -1;
        var bestDistance = int.MaxValue;

        for (var end = patternLength - 1; end < tokens.Count; end++)
        {
            var offset = end - patternLength + 1;
            var equal = true;
            for (var i = 0; i < patternLength; i++)
            {
                if (!string.Equals(tokens[offset + i].Normalized, pattern[i], StringComparison.Ordinal))
                {
                    equal = false;
                    break;
                }
            }

            if (!equal)
            {
                continue;
            }

            var distance = Math.Abs(end + 1 - previousCommittedCount);
            if (bestIndex < 0
                || distance < bestDistance
                || (distance == bestDistance && end > bestIndex))
            {
                bestIndex = end;
                bestDistance = distance;
            }
        }

        return bestIndex;
    }

    private int FindFuzzyOccurrence(IReadOnlyList<WordToken> tokens, int previousCommittedCount)
    {
        var anchorCount = _anchorTokens.Count;
        if (tokens.Count < anchorCount)
        {
            return -1;
        }

        var required = (int)Math.Ceiling(anchorCount * FuzzyAnchorThreshold);
        var bestIndex = -1;
        var bestScore = 0;
        var bestDistance = int.MaxValue;

        for (var end = anchorCount - 1; end < tokens.Count; end++)
        {
            var offset = end - anchorCount + 1;
            var score = 0;
            for (var i = 0; i < anchorCount; i++)
            {
                if (string.Equals(tokens[offset + i].Normalized, _anchorTokens[i], StringComparison.Ordinal))
                {
                    score++;
                }
            }

            if (score < required)
            {
                continue;
            }

            var distance = Math.Abs(end + 1 - previousCommittedCount);
            if (bestIndex < 0
                || score > bestScore
                || (score == bestScore && distance < bestDistance)
                || (score == bestScore && distance == bestDistance && end > bestIndex))
            {
                bestIndex = end;
                bestScore = score;
                bestDistance = distance;
            }
        }

        return bestIndex;
    }

    private int StablePrefixLength(DateTimeOffset now, int windowMilliseconds, string currentTail)
    {
        var threshold = now.AddMilliseconds(-windowMilliseconds);
        var lastAtOrBeforeThreshold = -1;

        for (var i = 0; i < _history.Count; i++)
        {
            if (_history[i].Timestamp <= threshold)
            {
                lastAtOrBeforeThreshold = i;
            }
        }

        if (lastAtOrBeforeThreshold < 0)
        {
            // A full observed window is required before anything can be called stable.
            return 0;
        }

        var common = currentTail.Length;
        for (var i = lastAtOrBeforeThreshold; i < _history.Count; i++)
        {
            common = Math.Min(common, CommonPrefixLength(currentTail, _history[i].Tail));
            if (common == 0)
            {
                break;
            }
        }

        return common;
    }

    private void TrimHistory(DateTimeOffset now)
    {
        var keepMilliseconds = Math.Max(
            _options.InternalSentenceStableMilliseconds,
            Math.Max(_options.EndSentenceStableMilliseconds, _options.PauseStableMilliseconds)) + 1500;
        var cutoff = now.AddMilliseconds(-keepMilliseconds);
        _history.RemoveAll(entry => entry.Timestamp < cutoff);
    }

    private static int CommonPrefixLength(string left, string right)
    {
        var max = Math.Min(left.Length, right.Length);
        var i = 0;
        while (i < max && left[i] == right[i])
        {
            i++;
        }

        return i;
    }

    /// <summary>
    /// Finds the end of the last safe sentence ending within the stable prefix.
    /// When <paramref name="requireFollowingText"/> is true, a boundary at the very end
    /// of the current caption is ignored (it could be a provisional period).
    /// </summary>
    private static int FindLastSentenceBoundary(
        string text,
        int stableLimit,
        bool requireFollowingText)
    {
        var limit = Math.Min(stableLimit, text.Length);
        for (var i = limit - 1; i >= 0; i--)
        {
            if (!IsSentenceTerminator(text[i]))
            {
                continue;
            }

            var end = i + 1;
            while (end < text.Length && IsClosingWrapper(text[end]))
            {
                end++;
            }

            if (end > limit)
            {
                continue;
            }

            if (end < text.Length
                && !char.IsWhiteSpace(text[end])
                && text[i] is not ('\u3002' or '\uFF01' or '\uFF1F'))
            {
                continue;
            }

            if (requireFollowingText)
            {
                var following = end;
                while (following < text.Length && char.IsWhiteSpace(text[following]))
                {
                    following++;
                }

                if (following >= text.Length)
                {
                    continue;
                }
            }

            if (text[i] == '.' && IsAbbreviationDot(text, i))
            {
                continue;
            }

            return end;
        }

        return 0;
    }

    /// <summary>
    /// Fallback for unpunctuated speech. Only complete words from the stable prefix are eligible.
    /// </summary>
    private int FindPauseCut(string text, int stableLength)
    {
        if (stableLength <= 0)
        {
            return 0;
        }

        var cutEnd = Math.Min(stableLength, text.Length);
        if (cutEnd < text.Length && !char.IsWhiteSpace(text[cutEnd]))
        {
            if (!char.IsLetterOrDigit(text[cutEnd]))
            {
                // Punctuation was just added/changed outside the stable prefix. Wait for it.
                return 0;
            }

            // The stable prefix ends in the middle of the current word. Back up to a word gap.
            while (cutEnd > 0 && !char.IsWhiteSpace(text[cutEnd - 1]))
            {
                cutEnd--;
            }
        }

        while (cutEnd > 0 && char.IsWhiteSpace(text[cutEnd - 1]))
        {
            cutEnd--;
        }

        return cutEnd >= _options.MinimumPauseCommitCharacters ? cutEnd : 0;
    }

    private void AppendAccepted(string piece, int tokenCount, int matchedCommittedCount)
    {
        var tokens = Tokenize(piece);
        AppendAnchorTokens(tokens.Select(token => token.Normalized));

        _lastCommittedTokenCount = matchedCommittedCount >= 0
            ? matchedCommittedCount + tokenCount
            : tokenCount;

        var needsSpace = _acceptedText.Length > 0
            && !char.IsWhiteSpace(_acceptedText[^1])
            && !char.IsWhiteSpace(piece[0])
            && !IsAttachingPunctuation(piece[0]);
        _acceptedText = LimitAcceptedText(
            _acceptedText + (needsSpace ? " " : string.Empty) + piece);
    }

    private void AppendAnchorTokens(IEnumerable<string> tokens)
    {
        _anchorTokens.AddRange(tokens);
        var excess = _anchorTokens.Count - _options.AnchorCharacterCount;
        if (excess > 0)
        {
            _anchorTokens.RemoveRange(0, excess);
        }
    }

    private static string LimitAcceptedText(string text)
    {
        return text.Length <= AcceptedDebugLimit ? text : text[^AcceptedDebugLimit..];
    }

    private static List<WordToken> Tokenize(string text)
    {
        var tokens = new List<WordToken>();
        foreach (Match match in Word.Matches(text))
        {
            var normalized = match.Value
                .Replace("'", string.Empty, StringComparison.Ordinal)
                .Replace("\u2019", string.Empty, StringComparison.Ordinal)
                .ToLowerInvariant();
            tokens.Add(new WordToken(normalized, match.Index + match.Length));
        }

        return tokens;
    }

    private static bool IsSentenceTerminator(char c)
    {
        return c is '.' or '!' or '?' or '\u2026' or '\u3002' or '\uFF01' or '\uFF1F';
    }

    private static bool IsClosingWrapper(char c)
    {
        return c is '"' or '\'' or '\u201D' or '\u2019' or ')' or ']' or '}' or '\u00BB'
            or '\u300D' or '\u300F' or '\u3009' or '\u300B' or '\u3011' or '\u3015' or '\uFF09';
    }

    private static bool IsBoundarySkippablePunctuation(char c)
    {
        return c is '.' or ',' or ';' or ':' or '!' or '?' or ')' or ']' or '}' or '\u00BB'
            or '\u201D' or '\u2019' or '\u2026' or '\u3002' or '\uFF0C' or '\uFF01' or '\uFF1F'
            or '\uFF1B' or '\uFF1A' or '\u3001' or '\uFF09' or '\u3011' or '\u300B'
            or '\u300D' or '\u300F' or '\u3009' or '\u3015';
    }

    private static bool IsAttachingPunctuation(char c)
    {
        return IsBoundarySkippablePunctuation(c);
    }

    private static bool IsAbbreviationDot(string text, int dotIndex)
    {
        if (dotIndex <= 0)
        {
            return false;
        }

        if (text[dotIndex - 1] == '.' || (dotIndex + 1 < text.Length && text[dotIndex + 1] == '.'))
        {
            return false;
        }

        if (char.IsDigit(text[dotIndex - 1])
            && dotIndex + 1 < text.Length
            && char.IsDigit(text[dotIndex + 1]))
        {
            return true;
        }

        var start = dotIndex - 1;
        while (start >= 0 && !char.IsWhiteSpace(text[start]) && text[start] is not ('(' or '"' or '\u201C'))
        {
            start--;
        }

        var token = text[(start + 1)..dotIndex].TrimStart('(', '"', '\u201C', '\'');
        if (token.Length == 0)
        {
            return false;
        }

        if (token.Length == 1 && char.IsUpper(token[0]))
        {
            return true;
        }

        return Abbreviations.Contains(token);
    }

    private readonly record struct HistoryEntry(DateTimeOffset Timestamp, string Tail);

    private readonly record struct WordToken(string Normalized, int End);

    private readonly record struct Extraction(string Tail, int CommittedTokenCount);
}
