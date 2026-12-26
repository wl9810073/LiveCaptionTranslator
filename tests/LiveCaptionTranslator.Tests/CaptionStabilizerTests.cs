using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.Tests;

public sealed class CaptionStabilizerTests
{
    [Fact]
    public void WaitsForTheLongEndSentenceWindowBeforeCommitting()
    {
        var sim = new Simulator();

        sim.Feed("Hello everyone", 200);
        sim.Feed("Hello everyone, welcome to the show.", 1000);
        Assert.Empty(sim.Commits);

        sim.Feed("Hello everyone, welcome to the show.", 500);
        Assert.Equal(new[] { "Hello everyone, welcome to the show." }, sim.Commits);

        sim.Feed("Hello everyone, welcome to the show.", 300);
        Assert.Single(sim.Commits);
    }

    [Fact]
    public void DoesNotCommitAProvisionalPeriodThatLiveCaptionsLaterRemoves()
    {
        var sim = new Simulator();

        // The first period is provisional: it is replaced by "can" after less than
        // the 1.4 second end-of-sentence window.
        sim.Feed("Testing one, two, three.", 1000);
        Assert.Empty(sim.Commits);

        sim.Feed("Testing one, two, three can", 200);
        Assert.Empty(sim.Commits);

        // Once "Can you hear me?" follows, the boundary after "three." is internal
        // and only needs the shorter 0.5 second internal window.
        sim.Feed("Testing one, two, three. Can you hear me?", 800);
        Assert.Equal(new[] { "Testing one, two, three." }, sim.Commits);

        sim.Feed("Testing one, two, three. Can you hear me?", 1200);
        Assert.Equal(
            new[] { "Testing one, two, three.", "Can you hear me?" },
            sim.Commits);
    }

    [Fact]
    public void OldWordRevisionDoesNotMakeCommittedHistoryLookNewAgain()
    {
        var sim = new Simulator();
        sim.Feed(
            "Good morning everyone. The weather is nice today. Let's try the second option because it is fast.",
            2500);
        Assert.Equal(2, sim.Commits.Count);
        Assert.EndsWith("fast.", sim.Commits[^1]);

        // Live Captions rewrites an old word ("second" -> "1st") and adds a new sentence.
        var beforeRevision = sim.Commits.Count;
        sim.Feed(
            "Good morning everyone. The weather is nice today. Let's try the 1st option because it is fast. Next sentence appears here.",
            1800);

        Assert.Equal(3, sim.Commits.Count);
        Assert.Equal("Next sentence appears here.", sim.Commits[^1]);
        Assert.Equal(beforeRevision + 1, sim.Commits.Count);
        Assert.DoesNotContain(
            sim.Commits.Skip(beforeRevision),
            item => item.Contains("Good morning", StringComparison.Ordinal));
    }

    [Fact]
    public void FuzzyAnchorToleratesAChangedWordNearTheBoundary()
    {
        var sim = new Simulator();
        sim.Feed("The weather is nice today.", 1700);
        Assert.Equal(new[] { "The weather is nice today." }, sim.Commits);

        sim.Feed("The weather is lovely today. Next sentence appears here.", 1800);

        Assert.Equal(2, sim.Commits.Count);
        Assert.Equal("Next sentence appears here.", sim.Commits[^1]);
    }

    [Fact]
    public void DoesNotRepeatCommittedTextWhenTheTranscriptGrowsOrTheDisplayScrolls()
    {
        var sim = new Simulator();

        sim.Feed("Hello everyone, welcome to the show.", 1800);
        sim.Feed(
            "Hello everyone, welcome to the show. Today we are going to talk about games.",
            1800);
        Assert.Equal(
            new[]
            {
                "Hello everyone, welcome to the show.",
                "Today we are going to talk about games.",
            },
            sim.Commits);

        // The first committed words have scrolled off the display. Only the new tail
        // should be committed; the anchor's remaining suffix finds the boundary.
        sim.Feed(
            "welcome to the show. Today we are going to talk about games. Next sentence here.",
            1800);

        Assert.Equal(
            new[]
            {
                "Hello everyone, welcome to the show.",
                "Today we are going to talk about games.",
                "Next sentence here.",
            },
            sim.Commits);

        sim.Feed(
            "welcome to the show. Today we are going to talk about games. Next sentence here.",
            400);
        Assert.Equal(3, sim.Commits.Count);
    }

    [Fact]
    public void CommitsANewSentenceWhenTheWholeSnapshotWasReplacedByUnrelatedText()
    {
        var sim = new Simulator();

        sim.Feed("The first subject was arithmetic.", 1800);
        sim.Feed("A completely different topic appears now.", 1800);

        Assert.Equal(
            new[]
            {
                "The first subject was arithmetic.",
                "A completely different topic appears now.",
            },
            sim.Commits);
    }

    [Fact]
    public void RepeatingAShortSentenceAfterCommitKeepsTheNewRepeat()
    {
        var sim = new Simulator();

        sim.Feed("Yes.", 1800);
        Assert.Equal(new[] { "Yes." }, sim.Commits);

        sim.Feed("Yes. Yes, I agree.", 1800);

        Assert.Equal(new[] { "Yes.", "Yes, I agree." }, sim.Commits);
    }

    [Fact]
    public void ShortBlankDoesNotResetButLongBlankAllowsTheSameSentenceAgain()
    {
        var sim = new Simulator();
        const string sentence = "This is the same sentence again.";

        sim.Feed(sentence, 1800);
        Assert.Single(sim.Commits);

        sim.Feed(string.Empty, 300);
        sim.Feed(sentence, 600);
        Assert.Single(sim.Commits);

        sim.Feed(string.Empty, 900);
        sim.Feed(sentence, 1800);
        Assert.Equal(new[] { sentence, sentence }, sim.Commits);
    }

    [Fact]
    public void UsesAPauseFallbackForSpeechWithoutPunctuation()
    {
        var sim = new Simulator();
        const string sentence = "this sentence keeps going without any ending punctuation at all";

        sim.Feed(sentence, 4800);
        Assert.Empty(sim.Commits);

        sim.Feed(sentence, 500);
        Assert.Equal(new[] { sentence }, sim.Commits);
    }

    [Fact]
    public void CommitsAShorterUnpunctuatedFinalSentenceAfterTheLongPause()
    {
        var sim = new Simulator();
        const string sentence = "Let us see what happens now";

        sim.Feed(sentence, 4800);
        Assert.Empty(sim.Commits);

        sim.Feed(sentence, 500);
        Assert.Equal(new[] { sentence }, sim.Commits);
    }

    [Fact]
    public void CommitsOnlyWholeStableWordsWhileTextKeepsGrowing()
    {
        var sim = new Simulator();
        var words = "we are going to keep adding more and more words to this long sentence without punctuation and we will not stop talking until every word has been said and then we finally finish the test speech completely".Split(' ');
        var text = string.Empty;

        foreach (var word in words)
        {
            text = text.Length == 0 ? word : text + " " + word;
            sim.Feed(text, 100);
        }

        // Growth phases are committed once their prefix has been stable for the longer
        // punctuation-less pause window, so allow two full windows for the last pieces.
        sim.Feed(text, 12000);

        Assert.NotEmpty(sim.Commits);
        Assert.Equal(text, string.Join(" ", sim.Commits));

        foreach (var committed in sim.Commits)
        {
            Assert.False(string.IsNullOrWhiteSpace(committed));
        }
    }

    [Fact]
    public void DoesNotSplitCommonAbbreviation()
    {
        var sim = new Simulator();

        sim.Feed("I met Mr.", 1500);
        Assert.Empty(sim.Commits);

        sim.Feed("I met Mr. Smith today.", 1800);
        Assert.Equal(new[] { "I met Mr. Smith today." }, sim.Commits);
    }

    [Fact]
    public void NormalizesWrappedDisplayWhitespace()
    {
        var sim = new Simulator();

        sim.Feed("  Hello \n  world.\t", 1800);

        Assert.Equal(new[] { "Hello world." }, sim.Commits);
    }

    [Fact]
    public void UnicodeCharacterAnchorHandlesJapaneseRevisionWithoutRepeatingHistory()
    {
        var sim = new Simulator();

        sim.Feed("こんにちは、みなさん。", 1700);
        sim.Feed("こんにちは、みなさん。今日はとてもいい天気ですね。", 2200);
        Assert.Equal(
            new[] { "こんにちは、みなさん。", "今日はとてもいい天気ですね。" },
            sim.Commits);

        sim.Commits.Clear();
        sim.Feed("こんにちは、みなさん。今日はいい天気ですね。新しい文です。", 2200);
        Assert.Equal(new[] { "新しい文です。" }, sim.Commits);
    }

    [Fact]
    public void CharacterAnchorHandlesRussianRevisionAndUmlautText()
    {
        var sim = new Simulator();

        sim.Feed("Всем привет.", 1700);
        sim.Feed("Всем привет. Сегодня мы проверим небольшой переводчик субтитров.", 2200);
        sim.Commits.Clear();
        sim.Feed("Всем привет. Сегодня мы проверим новый переводчик субтитров. Начинаем сейчас.", 2200);
        Assert.Equal(new[] { "Начинаем сейчас." }, sim.Commits);

        sim = new Simulator();
        sim.Feed("Guten Morgen zusammen.", 1700);
        sim.Feed("Guten Morgen zusammen. Wir testen heute einen kleinen Übersetzer für Untertitel.", 2200);
        sim.Commits.Clear();
        sim.Feed("Guten Morgen zusammen. Wir testen heute einen kleinen Übersetzer für Untertitel. Das Wetter ist schön.", 2200);
        Assert.Equal(new[] { "Das Wetter ist schön." }, sim.Commits);
    }

    [Fact]
    public void RecognizesJapaneseClosingQuotesAtSentenceEnd()
    {
        var sim = new Simulator();

        sim.Feed("「今日はいい天気ですね。」明日はどうですか。", 2600);

        Assert.Equal(
            new[] { "「今日はいい天気ですね。」", "明日はどうですか。" },
            sim.Commits);
    }

    [Fact]
    public void SeedExistingTextSkipsCompleteHistoryAndKeepsOnlyAnUnfinishedTrailingSentence()
    {
        var sim = new Simulator();
        const string trailing = "Currently being spoken without punctuation";
        var snapshot = "Old sentence one. Old sentence two. " + trailing;

        sim.Seed(snapshot);
        sim.Feed(snapshot, 5300);

        Assert.Equal(new[] { trailing }, sim.Commits);
    }

    [Fact]
    public void SeedExistingTextEndingWithPunctuationProducesNoOutputUntilNewSpeechArrives()
    {
        var sim = new Simulator();
        const string existing = "Old sentence one. Old sentence two.";

        sim.Seed(existing);
        sim.Feed(existing, 3000);
        Assert.Empty(sim.Commits);

        sim.Feed(existing + " New sentence arrives.", 1900);
        Assert.Equal(new[] { "New sentence arrives." }, sim.Commits);
    }

    [Fact]
    public void ClearScreenSeedTreatsEvenAnUnfinishedTrailingSentenceAsAlreadySeen()
    {
        var stabilizer = new CaptionStabilizer();
        const string existing = "This sentence is still being spoken by the speaker";
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        stabilizer.SeedExistingText(existing, keepTrailingSentence: false);
        for (var elapsed = 100; elapsed <= 6000; elapsed += 100)
        {
            now = now.AddMilliseconds(100);
            Assert.Empty(stabilizer.Push(existing, now));
        }

        var committed = new List<string>();
        const string next = existing + " and this is the new ending.";
        for (var elapsed = 100; elapsed <= 2000; elapsed += 100)
        {
            now = now.AddMilliseconds(100);
            committed.AddRange(stabilizer.Push(next, now));
        }

        Assert.Equal(new[] { "and this is the new ending." }, committed);
    }

    private sealed class Simulator
    {
        private readonly CaptionStabilizer _stabilizer = new();
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public List<string> Commits { get; } = new();

        public void Seed(string existingText)
        {
            _stabilizer.SeedExistingText(existingText);
        }

        public void Feed(string snapshot, int milliseconds, int intervalMilliseconds = 100)
        {
            for (var elapsed = intervalMilliseconds;
                 elapsed <= milliseconds;
                 elapsed += intervalMilliseconds)
            {
                _now = _now.AddMilliseconds(intervalMilliseconds);
                Commits.AddRange(_stabilizer.Push(snapshot, _now));
            }
        }
    }
}
