using AklatKamay.Shared.Common;

namespace AklatKamay.Shared.Text;

/// <summary>Parses and formats page selections such as "1-3,5,8-9".</summary>
public static class PageRanges
{
    public static Result<IReadOnlyList<IReadOnlyList<int>>> Parse(string? spec, int pageCount)
    {
        var groups = new List<IReadOnlyList<int>>();
        var total = 0;
        foreach (var part in (spec ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var bounds = part.Split('-', StringSplitOptions.TrimEntries);
            if (bounds.Length > 2 || !int.TryParse(bounds[0], out var from) || !int.TryParse(bounds[^1], out var to))
            {
                return Fail($"\"{part}\" is not a page number or range.");
            }

            if (from < 1 || to > pageCount || from > to)
            {
                return Fail($"\"{part}\" is outside pages 1-{pageCount}.");
            }

            total += to - from + 1;
            if (total > Limits.MaxPages) return Fail("Too many pages selected.");
            groups.Add([.. Enumerable.Range(from, to - from + 1)]);
        }

        return groups.Count == 0
            ? Fail("Choose at least one page.")
            : Result<IReadOnlyList<IReadOnlyList<int>>>.Ok(groups);
    }

    public static string Format(IEnumerable<int> pages)
    {
        var sorted = pages.Distinct().Order().ToList();
        var parts = new List<string>();
        for (var i = 0; i < sorted.Count; i++)
        {
            var from = sorted[i];
            while (i + 1 < sorted.Count && sorted[i + 1] == sorted[i] + 1) i++;
            parts.Add(from == sorted[i] ? $"{from}" : $"{from}-{sorted[i]}");
        }

        return string.Join(",", parts);
    }

    private static Result<IReadOnlyList<IReadOnlyList<int>>> Fail(string message) =>
        Result<IReadOnlyList<IReadOnlyList<int>>>.Fail(message);
}
