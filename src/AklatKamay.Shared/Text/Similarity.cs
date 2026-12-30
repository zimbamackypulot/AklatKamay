using System.Text.RegularExpressions;

namespace AklatKamay.Shared.Text;

public sealed record SimilaritySegment(string Text, bool Matched);

/// <summary>Percent is the share of words in the checked text that sit inside a phrase also found in the source.</summary>
public sealed record SimilarityResult(int Percent, int Words, IReadOnlyList<SimilaritySegment> Segments);

/// <summary>Finds copied phrases between two texts. This is not a web plagiarism search.</summary>
public static partial class Similarity
{
    public const int PhraseWords = 5;

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’][\p{L}\p{N}]+)*")]
    private static partial Regex Word();

    public static SimilarityResult Compare(string? text, string? source)
    {
        text ??= "";
        var words = Word().Matches(text).ToList();
        var other = Word().Matches(source ?? "").Select(m => m.Value.ToLowerInvariant()).ToList();
        var phrases = Phrases(other).ToHashSet();

        var matched = new bool[words.Count];
        var index = 0;
        foreach (var phrase in Phrases(words.Select(m => m.Value.ToLowerInvariant()).ToList()))
        {
            if (phrases.Contains(phrase)) Array.Fill(matched, true, index, PhraseWords);
            index++;
        }

        var segments = new List<SimilaritySegment>();
        var at = 0;
        for (var i = 0; i < words.Count; i++)
        {
            if (!matched[i]) continue;
            var last = i;
            while (last + 1 < words.Count && matched[last + 1]) last++;

            var start = words[i].Index;
            var end = words[last].Index + words[last].Length;
            if (start > at) segments.Add(new SimilaritySegment(text[at..start], false));
            segments.Add(new SimilaritySegment(text[start..end], true));
            at = end;
            i = last;
        }

        if (at < text.Length) segments.Add(new SimilaritySegment(text[at..], false));

        var percent = words.Count == 0 ? 0 : (int)Math.Round(100d * matched.Count(m => m) / words.Count);
        return new SimilarityResult(percent, words.Count, segments);
    }

    private static IEnumerable<string> Phrases(IReadOnlyList<string> words)
    {
        for (var i = 0; i + PhraseWords <= words.Count; i++)
        {
            yield return string.Join(' ', words.Skip(i).Take(PhraseWords));
        }
    }
}
