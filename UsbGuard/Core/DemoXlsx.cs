using System.Text;
using System.Xml.Linq;

namespace UsbGuard.Core;

internal static class DemoXlsx
{
    internal const string WorksheetPath = "xl/worksheets/sheet1.xml";
    internal const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    internal static readonly IReadOnlyDictionary<string, string> FixedParts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["[Content_Types].xml"] = """
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>
            """,
        ["_rels/.rels"] = $"""
            <Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>
            """,
        ["xl/workbook.xml"] = $"""
            <workbook xmlns="{Spreadsheet}" xmlns:r="{Relationships}"><sheets><sheet name="Mẫu" sheetId="1" r:id="rId1"/></sheets></workbook>
            """,
        ["xl/_rels/workbook.xml.rels"] = $"""
            <Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>
            """
    };

    internal static byte[] Build(byte[] payload)
    {
        if (payload.Length > DemoOfficePackage.MaxPayload || DemoFixtureManifest.Hash(payload) != DemoFixtureManifest.XlsxValuesHash)
            throw new OfficeFormatException(OfficeFailure.Invalid);
        string[] values = Encoding.UTF8.GetString(payload).Split(['\t', '\n']);
        XNamespace s = Spreadsheet;
        XElement Cell(string address, string value, bool number) => new(s + "c", new XAttribute("r", address),
            new XAttribute("t", number ? "n" : "inlineStr"),
            number ? new XElement(s + "v", value) : new XElement(s + "is", new XElement(s + "t", value)));

        var sheet = new XElement(s + "worksheet", new XElement(s + "sheetData",
            new XElement(s + "row", new XAttribute("r", "1"), Cell("A1", values[0], false), Cell("B1", values[1], false)),
            new XElement(s + "row", new XAttribute("r", "2"), Cell("A2", values[2], false), Cell("B2", values[3], true))));
        return DemoOfficePackage.Build(FixedParts, WorksheetPath, sheet);
    }
}
