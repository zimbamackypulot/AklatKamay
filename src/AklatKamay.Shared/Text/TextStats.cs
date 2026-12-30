using System.Text.RegularExpressions;

namespace AklatKamay.Shared.Text;

public sealed partial record TextStats(int Words, int Characters, int CharactersNoSpaces, int Sentences, TimeSpan ReadingTime)
{
    public const int WordsPerMinute = 200;

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’\-.,][\p{L}\p{N}]+)*")]
    private static partial Regex WordPattern();

    // A sentence ends at . ! ? … followed by space or end of text, so "3.14" does not split.
    [GeneratedRegex(@"(?:[.!?…]+[""'”’)\]]*(?=\s|$))|[。！？]+")]
    private static partial Regex SentenceEndPattern();

    public static TextStats Analyze(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new TextStats(0, 0, 0, 0, TimeSpan.Zero);
        }

        var words = WordPattern().Count(text);
        var sentences = SentenceEndPattern().Split(text).Count(s => WordPattern().IsMatch(s));
        var runes = text.EnumerateRunes().Where(r => r.Value != '\r').ToList();

        return new TextStats(
            words,
            runes.Count,
            runes.Count(r => !System.Text.Rune.IsWhiteSpace(r)),
            sentences,
            TimeSpan.FromSeconds(Math.Ceiling(words * 60d / WordsPerMinute)));
    }
}
