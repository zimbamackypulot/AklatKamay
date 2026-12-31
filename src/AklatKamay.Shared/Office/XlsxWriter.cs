using System.Globalization;
using System.Text;

namespace AklatKamay.Shared.Office;

public sealed record Sheet(string Name, IReadOnlyList<IReadOnlyList<string>> Rows);

public static class XlsxWriter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static byte[] Create(IReadOnlyList<Sheet> sheets)
    {
        if (sheets.Count == 0) throw new ArgumentException("A workbook needs at least one sheet.", nameof(sheets));

        return OfficeZip.Create((xml, _) =>
        {
            const string ml = "application/vnd.openxmlformats-officedocument.spreadsheetml";
            var numbers = Enumerable.Range(1, sheets.Count).ToList();
            xml("[Content_Types].xml", OfficeZip.Types(
            [
                ("/xl/workbook.xml", $"{ml}.sheet.main+xml"),
                .. numbers.Select(n => ($"/xl/worksheets/sheet{n}.xml", $"{ml}.worksheet+xml"))
            ]));
            xml("_rels/.rels", OfficeZip.Rels([("rId1", "officeDocument", "xl/workbook.xml")]));
            xml("xl/_rels/workbook.xml.rels", OfficeZip.Rels(numbers.Select(n => ($"rId{n}", "worksheet", $"worksheets/sheet{n}.xml"))));
            xml("xl/workbook.xml",
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>" +
                string.Concat(numbers.Select(n => $"<sheet name=\"{OfficeZip.Escape(sheets[n - 1].Name)}\" sheetId=\"{n}\" r:id=\"rId{n}\"/>")) +
                "</sheets></workbook>");

            foreach (var n in numbers)
            {
                var body = new StringBuilder("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
                foreach (var row in sheets[n - 1].Rows)
                {
                    body.Append("<row>");
                    foreach (var value in row)
                    {
                        if (IsNumber(value)) body.Append("<c><v>").Append(value).Append("</v></c>");
                        // Written as text, so nothing from a document is ever run as a formula.
                        else body.Append("<c t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(OfficeZip.Escape(value)).Append("</t></is></c>");
                    }

                    body.Append("</row>");
                }

                xml($"xl/worksheets/sheet{n}.xml", body.Append("</sheetData></worksheet>").ToString());
            }
        });
    }

    // Leading zeros and very long digit runs are codes, not amounts.
    private static bool IsNumber(string value) =>
        value.Length is > 0 and <= 15
        && !(value.Length > 1 && value[0] == '0' && value[1] != '.')
        && !value.StartsWith('+')
        && value.All(c => char.IsAsciiDigit(c) || c is '.' or '-')
        && double.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _);
}
