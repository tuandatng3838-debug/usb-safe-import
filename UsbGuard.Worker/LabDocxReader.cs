using System.Xml.Linq;
using UsbGuard.Core;
using static UsbGuard.Core.DemoDocxText;
using static UsbGuard.Worker.LabOfficeReader;

namespace UsbGuard.Worker;

internal static class LabDocxReader
{
    internal static byte[] Extract(byte[] input)
    {
        XNamespace w = Word;
        var root = Read(input, FixedParts, DocumentPath);
        if (!ContainsOnly(root, w + "document") || root.Elements().ToArray() is not [var body] || !ContainsOnly(body, w + "body"))
            throw new OfficeFormatException(OfficeFailure.Unsupported);
        var paragraphs = body.Elements().ToArray();
        if (paragraphs.Length is 0 or > 32) throw new OfficeFormatException(OfficeFailure.Unsupported);
        var result = new List<string>(paragraphs.Length);
        foreach (var paragraph in paragraphs)
        {
            var runs = paragraph.Elements().ToArray();
            if (!ContainsOnly(paragraph, w + "p") || runs.Length == 0 || runs.Any(run => !ContainsOnly(run, w + "r") ||
                !run.HasElements || run.Elements().Any(text => text.Name != w + "t" || text.HasElements ||
                    text.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name != XNamespace.Xml + "space"))))
                throw new OfficeFormatException(OfficeFailure.Unsupported);
            result.Add(string.Concat(runs.SelectMany(run => run.Elements()).Select(text => text.Value)));
        }
        return Encode(result);
    }
}
