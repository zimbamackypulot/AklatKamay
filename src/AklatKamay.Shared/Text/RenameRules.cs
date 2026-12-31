namespace AklatKamay.Shared.Text;

public sealed class RenameRules
{
    /// <summary>Replaces the old name altogether when not empty.</summary>
    public string NewName { get; set; } = "";
    public string Find { get; set; } = "";
    public string Replace { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string Suffix { get; set; } = "";
    public bool Number { get; set; } = true;
    public int Start { get; set; } = 1;

    public IReadOnlyList<string> Apply(IReadOnlyList<string> names)
    {
        var digits = Math.Max(2, (Math.Max(0, Start) + names.Count - 1).ToString().Length);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(names.Count);

        for (var i = 0; i < names.Count; i++)
        {
            var extension = Path.GetExtension(names[i]);
            var stem = NewName.Length > 0 ? NewName : Path.GetFileNameWithoutExtension(names[i]);
            if (Find.Length > 0) stem = stem.Replace(Find, Replace, StringComparison.OrdinalIgnoreCase);
            stem = Prefix + stem + Suffix;
            if (Number) stem += "-" + (Math.Max(0, Start) + i).ToString().PadLeft(digits, '0');
            stem = Safe(stem);

            var name = stem + extension;
            for (var copy = 2; !used.Add(name); copy++) name = $"{stem} ({copy}){extension}";
            result.Add(name);
        }

        return result;
    }

    // No folders and nothing Windows refuses, so a ZIP can never write outside where it is opened.
    private static string Safe(string stem)
    {
        var clean = new string([.. stem.Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '-' : c)]).Trim(' ', '.');
        return clean.Length == 0 ? "file" : clean.Length > 120 ? clean[..120] : clean;
    }
}
