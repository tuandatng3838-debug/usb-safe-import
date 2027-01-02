using System.Globalization;
using System.Text;
using System.Xml.Linq;
using UsbGuard.Core;
using static UsbGuard.Worker.LabOfficeReader;

namespace UsbGuard.Worker;

internal static class LabXlsxReader
{
    static readonly XNamespace Sheet = DemoXlsx.Spreadsheet;

    internal static byte[] Extract(byte[] input)
    {
        var root = Read(input, DemoXlsx.FixedParts, DemoXlsx.WorksheetPath);
        if (!ContainsOnly(root, Sheet + "worksheet") || root.Elements().ToArray() is not [var data] ||
            !ContainsOnly(data, Sheet + "sheetData") || data.Elements().ToArray() is not [var first, var second])
            throw new OfficeFormatException(OfficeFailure.Unsupported);
        var (a1, b1) = ReadRow(first, "1");
        var (a2, b2) = ReadRow(second, "2");
        string label = ReadCell(a1, "A1", false);
        string count = ReadCell(b1, "B1", false);
        string name = ReadCell(a2, "A2", false);
        string number = ReadCell(b2, "B2", true);
        byte[] payload = Encoding.UTF8.GetBytes($"{label}\t{count}\n{name}\t{number}");
        if (payload.Length > DemoOfficePackage.MaxPayload) throw new OfficeFormatException(OfficeFailure.Unsupported);
        return payload;
    }

    static (XElement First, XElement Second) ReadRow(XElement row, string index)
    {
        if (!ContainsOnly(row, Sheet + "row", "r") || (string?)row.Attribute("r") != index ||
            row.Elements().ToArray() is not [var first, var second]) throw new OfficeFormatException(OfficeFailure.Unsupported);
        return (first, second);
    }

    static string ReadCell(XElement cell, string address, bool number)
    {
        if (!ContainsOnly(cell, Sheet + "c", "r", "t") || (string?)cell.Attribute("r") != address ||
            (string?)cell.Attribute("t") != (number ? "n" : "inlineStr") || cell.Elements().ToArray() is not [var value])
            throw new OfficeFormatException(OfficeFailure.Unsupported);
        if (!number)
        {
            if (!ContainsOnly(value, Sheet + "is") || value.Elements().ToArray() is not [var text])
                throw new OfficeFormatException(OfficeFailure.Unsupported);
            value = text;
        }
        if (value.Name != Sheet + (number ? "v" : "t") || value.Attributes().Any(a => !a.IsNamespaceDeclaration) ||
            value.Nodes().Any(node => node is not XText) || value.Value.Length is 0 or > 512 || value.Value.Any(char.IsControl))
            throw new OfficeFormatException(OfficeFailure.Unsupported);
        if (number && !decimal.TryParse(value.Value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out _)) throw new OfficeFormatException(OfficeFailure.Unsupported);
        return value.Value;
    }
}
