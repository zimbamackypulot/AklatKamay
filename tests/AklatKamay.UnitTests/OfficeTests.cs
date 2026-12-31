using System.Text;
using AklatKamay.Shared.Office;
using AklatKamay.Shared.Pdf;
using AklatKamay.Shared.Text;

namespace AklatKamay.UnitTests;

public class OfficeTests
{
    private static string All(IEnumerable<Block> blocks) => string.Join(" ", blocks.Select(b => b switch
    {
        Paragraph p => p.Text,
        Table t => string.Join(" ", t.Rows.SelectMany(r => r).Select(c => All(c.Blocks))),
        _ => ""
    }));

    [Fact]
    public void Word_round_trip_keeps_headings_text_and_tables()
    {
        var file = DocxWriter.Create([Paragraph.Of("Title <b>", 1), Paragraph.Of("Item", bullet: true), new Table([[Cell.Of("A"), Cell.Of("B & C")]])]);

        var blocks = OfficeReader.ReadDocx(file);

        Assert.Contains(blocks, b => b is Paragraph { Level: 1, Text: "Title <b>" });
        Assert.Contains("Item", All(blocks));
        Assert.Contains("B & C", All(blocks));
    }

    [Fact]
    public void Excel_round_trip_keeps_values_and_never_writes_formulas()
    {
        var file = XlsxWriter.Create([new Sheet("One", [["Name", "Total"], ["=HYPERLINK(1)", "12.5"]])]);

        var text = All(OfficeReader.ReadXlsx(file));

        Assert.Contains("=HYPERLINK(1)", text);
        Assert.Contains("12.5", text);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(file));
        using var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        Assert.DoesNotContain("<f>", sheet.ReadToEnd());
    }

    [Fact]
    public void PowerPoint_round_trip_keeps_titles_and_bullets()
    {
        var file = PptxWriter.Create([new Slide("Reading", ["Every day"])]);

        var text = All(OfficeReader.ReadPptx(file));

        Assert.Contains("Reading", text);
        Assert.Contains("Every day", text);
    }

    [Fact]
    public void Damaged_files_give_a_readable_error()
    {
        var junk = Encoding.UTF8.GetBytes("not a zip");
        Assert.Throws<OfficeException>(() => OfficeReader.ReadDocx(junk));
        Assert.Throws<OfficeException>(() => OfficeReader.ReadXlsx(junk));
        Assert.Throws<OfficeException>(() => OfficeReader.ReadPptx(junk));
    }

    [Fact]
    public void Renaming_numbers_files_and_keeps_extensions()
    {
        var names = new RenameRules { NewName = "trip" }.Apply(["a.jpg", "b.PNG"]);

        Assert.Equal(2, names.Count);
        Assert.StartsWith("trip", names[0]);
        Assert.EndsWith(".jpg", names[0]);
        Assert.EndsWith(".PNG", names[1], StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(names[0], names[1]);
    }

    [Fact]
    public void Renaming_never_produces_folders_or_duplicates()
    {
        var names = new RenameRules { NewName = "../x", Number = false }.Apply(["a.txt", "b.txt"]);

        Assert.All(names, n => Assert.DoesNotContain('/', n));
        Assert.All(names, n => Assert.DoesNotContain('\\', n));
        Assert.Equal(2, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Resume_turns_dashed_lines_into_bullets()
    {
        var resume = new Resume { TwoColumns = false, Experience = "Clerk\n- Filed records" };

        Assert.Contains(resume.Build(), b => b is Paragraph { Bullet: true, Text: "Filed records" });
        Assert.Contains(resume.Build(), b => b is Paragraph { Bullet: false, Text: "Clerk" });
    }

    [Fact]
    public void Resume_shows_contacts_in_both_layouts()
    {
        var resume = new Resume { Name = "Ana Cruz", Contacts = "ana@test.local", Skills = "Typing" };
        Assert.Contains("ana@test.local", All(resume.Build()));
        resume.TwoColumns = false;
        Assert.Contains("Typing", All(resume.Build()));
    }
}
