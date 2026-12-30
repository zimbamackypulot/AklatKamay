namespace AklatKamay.Client.Components;

public sealed record Tool(string Key, string Studio, string Group, string Name, string Help)
{
    public string Url => $"{Studio}?tool={Key}";
}

/// <summary>Every tool the site offers, in the order it is shown.</summary>
public static class ToolList
{
    public static readonly Tool[] All =
    [
        new("merge", "pdf", "Organize PDF", "Merge PDF", "Join several PDFs into one file, in your order."),
        new("split", "pdf", "Organize PDF", "Split PDF", "Keep only the pages or ranges you need."),
        new("rotate", "pdf", "Organize PDF", "Rotate PDF", "Turn sideways pages the right way up."),
        new("imagestopdf", "pdf", "Convert and clean up", "Images to PDF", "Turn JPEG and PNG pictures into pages."),
        new("compress", "pdf", "Convert and clean up", "Clean up PDF", "Drop metadata and unused data."),
        new("resize", "images", "Edit images", "Resize image", "Set a new size in pixels or percent."),
        new("shrink", "images", "Edit images", "Compress image", "Make picture files smaller."),
        new("convert", "images", "Edit images", "Convert image", "Save as JPG, PNG or WebP."),
        new("crop", "images", "Edit images", "Crop image", "Cut out the part you want to keep."),
        new("paraphrase", "writing", "Rewrite", "Paraphrase", "Say it another way in five styles."),
        new("humanize", "writing", "Rewrite", "Humanize", "Make stiff text sound natural."),
        new("translate", "writing", "Rewrite", "Translate", "English, Filipino, Cebuano and more."),
        new("summarize", "writing", "Rewrite", "Summarize", "Get the main points of text or a PDF."),
        new("grammar", "writing", "Check your writing", "Grammar check", "Fix spelling and grammar mistakes."),
        new("aicheck", "writing", "Check your writing", "AI check", "A rough guess at who wrote it."),
        new("similarity", "writing", "Check your writing", "Similarity", "Find phrases copied from a source."),
        new("compare", "writing", "Check your writing", "Compare", "See what changed between two drafts."),
        new("create", "writing", "Create and cite", "Create", "Draft a resume, post or presentation."),
        new("citations", "writing", "Create and cite", "Citations", "APA, MLA and Chicago references.")
    ];

    public static Tool Get(string key) => All.Single(t => t.Key == key);
}
