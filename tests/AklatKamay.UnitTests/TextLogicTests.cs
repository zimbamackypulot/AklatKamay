using AklatKamay.Shared.Text;

namespace AklatKamay.UnitTests;

public class TextDiffTests
{
    private static string Join(IEnumerable<DiffSegment> segments, DiffOperation skip) =>
        string.Concat(segments.Where(s => s.Operation != skip).Select(s => s.Text));

    [Theory]
    [InlineData("", "")]
    [InlineData("same text", "same text")]
    [InlineData("", "added")]
    [InlineData("removed", "")]
    [InlineData("The quick brown fox.\nIt jumps.", "A quick red fox!\n\nIt really jumps.")]
    public void Segments_rebuild_both_texts(string before, string after)
    {
        var segments = TextDiff.Compare(before, after);

        Assert.Equal(before, Join(segments, DiffOperation.Insert));
        Assert.Equal(after, Join(segments, DiffOperation.Delete));
    }

    [Fact]
    public void Marks_only_the_changed_word()
    {
        var segments = TextDiff.Compare("I like red apples", "I like green apples");

        Assert.Equal("red", Assert.Single(segments, s => s.Operation == DiffOperation.Delete).Text);
        Assert.Equal("green", Assert.Single(segments, s => s.Operation == DiffOperation.Insert).Text);
    }

    [Fact]
    public void Handles_large_inputs_by_comparing_lines()
    {
        var before = string.Join('\n', Enumerable.Range(0, 1500).Select(i => $"line number {i} here"));
        var after = before.Replace("line number 7 here", "changed").Replace("line number 1400 here", "changed too");

        var segments = TextDiff.Compare(before, after);

        Assert.Equal(before, Join(segments, DiffOperation.Insert));
        Assert.Equal(after, Join(segments, DiffOperation.Delete));
    }
}

public class TextStatsTests
{
    [Fact]
    public void Counts_words_characters_and_sentences()
    {
        var stats = TextStats.Analyze("Pi is 3.14 today. Isn't it? Yes");

        Assert.Equal(7, stats.Words);
        Assert.Equal(3, stats.Sentences);
        Assert.Equal(31, stats.Characters);
        Assert.Equal(25, stats.CharactersNoSpaces);
    }

    [Fact]
    public void Estimates_reading_time_at_200_words_per_minute() =>
        Assert.Equal(TimeSpan.FromMinutes(2), TextStats.Analyze(string.Join(' ', Enumerable.Repeat("word", 400))).ReadingTime);

    [Fact]
    public void Empty_text_is_all_zero() => Assert.Equal(new TextStats(0, 0, 0, 0, TimeSpan.Zero), TextStats.Analyze(""));
}

public class SimilarityTests
{
    [Fact]
    public void Identical_text_is_a_full_match_and_segments_rebuild_it()
    {
        const string text = "One two three, four five six.";
        var result = Similarity.Compare(text, "one two three four five six");

        Assert.Equal(100, result.Percent);
        Assert.Equal(text, string.Concat(result.Segments.Select(s => s.Text)));
    }

    [Theory]
    [InlineData("one two three four", "one two three four")]
    [InlineData("completely different words are written here", "nothing in common with that text at all")]
    [InlineData("", "")]
    public void Short_or_unrelated_text_does_not_match(string text, string source) =>
        Assert.Equal(0, Similarity.Compare(text, source).Percent);
}

public class PageRangesTests
{
    [Fact]
    public void Parses_groups()
    {
        var result = PageRanges.Parse(" 1-3, 5 ", 5);

        Assert.True(result.IsSuccess);
        Assert.Equal([[1, 2, 3], [5]], result.Value!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("6")]
    [InlineData("3-1")]
    [InlineData("a")]
    [InlineData("1-2-3")]
    public void Rejects_bad_input(string spec) => Assert.False(PageRanges.Parse(spec, 5).IsSuccess);

    [Fact]
    public void Formats_a_selection() => Assert.Equal("1-3,5,7-8", PageRanges.Format([8, 1, 2, 3, 5, 7]));
}
