using System.Text.RegularExpressions;

namespace AklatKamay.Shared.Text;

public enum DiffOperation { Equal, Delete, Insert }

public sealed record DiffSegment(DiffOperation Operation, string Text);

/// <summary>Word-level diff (longest common subsequence). Joining Equal+Delete gives the old text; Equal+Insert the new.</summary>
public static partial class TextDiff
{
    private const long MaxCells = 4_000_000;

    [GeneratedRegex(@"\s+|[\p{L}\p{N}_'’]+|.", RegexOptions.Singleline)]
    private static partial Regex Tokens();

    [GeneratedRegex(@"[^\n]*\n|[^\n]+")]
    private static partial Regex Lines();

    public static IReadOnlyList<DiffSegment> Compare(string? oldText, string? newText)
    {
        oldText ??= "";
        newText ??= "";
        var a = Split(Tokens(), oldText);
        var b = Split(Tokens(), newText);

        // Very large inputs fall back to line-level comparison to keep browser memory bounded.
        if ((long)a.Length * b.Length > MaxCells)
        {
            a = Split(Lines(), oldText);
            b = Split(Lines(), newText);
        }

        var segments = new List<DiffSegment>();
        int start = 0, endA = a.Length, endB = b.Length;
        while (start < endA && start < endB && a[start] == b[start]) start++;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1]) { endA--; endB--; }

        Add(segments, DiffOperation.Equal, a[..start]);
        DiffMiddle(a[start..endA], b[start..endB], segments);
        Add(segments, DiffOperation.Equal, a[endA..]);
        return segments;
    }

    private static string[] Split(Regex pattern, string text) => [.. pattern.Matches(text).Select(m => m.Value)];

    private static void DiffMiddle(string[] a, string[] b, List<DiffSegment> output)
    {
        if ((long)a.Length * b.Length > MaxCells)
        {
            Add(output, DiffOperation.Delete, a);
            Add(output, DiffOperation.Insert, b);
            return;
        }

        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        int x = 0, y = 0;
        while (x < a.Length || y < b.Length)
        {
            if (x < a.Length && y < b.Length && a[x] == b[y])
            {
                Add(output, DiffOperation.Equal, a[x]);
                x++;
                y++;
            }
            else if (x < a.Length && (y == b.Length || lcs[x + 1, y] >= lcs[x, y + 1]))
            {
                Add(output, DiffOperation.Delete, a[x++]);
            }
            else
            {
                Add(output, DiffOperation.Insert, b[y++]);
            }
        }
    }

    private static void Add(List<DiffSegment> output, DiffOperation operation, params IEnumerable<string> tokens)
    {
        var text = string.Concat(tokens);
        if (text.Length == 0) return;

        if (output.Count > 0 && output[^1].Operation == operation)
        {
            output[^1] = new DiffSegment(operation, output[^1].Text + text);
        }
        else
        {
            output.Add(new DiffSegment(operation, text));
        }
    }
}
