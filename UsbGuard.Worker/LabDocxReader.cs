using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using UsbGuard.Core;
using static UsbGuard.Core.DemoDocxText;

namespace UsbGuard.Worker;

internal static class LabDocxReader
{
    static readonly byte[] OleHeader = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    static readonly string[] AllowedParts = [TypesPath, RelationshipsPath, DocumentPath];

    internal static byte[] Extract(byte[] input)
    {
        if (input.AsSpan().StartsWith(OleHeader)) throw new DocxFormatException(DocxFailure.OleContainer);
        if (input.Length > DemoFixtureManifest.DocxInputLimit) throw new DocxFormatException(DocxFailure.Unsupported);
        try
        {
            using var stream = new MemoryStream(input, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Count != AllowedParts.Length || AllowedParts.Any(name => archive.GetEntry(name) is null))
                throw new DocxFormatException(DocxFailure.Unsupported);
            if (!XNode.DeepEquals(ReadPart(archive, TypesPath), XElement.Parse(Types)) ||
                !XNode.DeepEquals(ReadPart(archive, RelationshipsPath), XElement.Parse(Relationships)))
                throw new DocxFormatException(DocxFailure.Unsupported);

            XNamespace w = Word;
            var root = ReadPart(archive, DocumentPath);
            if (!IsContainer(root, w + "document") || root.Elements().ToArray() is not [var body] || !IsContainer(body, w + "body"))
                throw new DocxFormatException(DocxFailure.Unsupported);
            var paragraphs = body.Elements().ToArray();
            if (paragraphs.Length is 0 or > 32) throw new DocxFormatException(DocxFailure.Unsupported);
            var result = new List<string>(paragraphs.Length);
            foreach (var paragraph in paragraphs)
            {
                var runs = paragraph.Elements().ToArray();
                if (!IsContainer(paragraph, w + "p") || runs.Length == 0 || runs.Any(run => !IsContainer(run, w + "r") ||
                    !run.HasElements || run.Elements().Any(text => text.Name != w + "t" || text.HasElements ||
                        text.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name != XNamespace.Xml + "space"))))
                    throw new DocxFormatException(DocxFailure.Unsupported);
                result.Add(string.Concat(runs.SelectMany(run => run.Elements()).Select(text => text.Value)));
            }
            return Encode(result);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            throw new DocxFormatException(DocxFailure.Invalid);
        }
    }

    static bool IsContainer(XElement element, XName name) => element.Name == name &&
        element.Attributes().All(attribute => attribute.IsNamespaceDeclaration) && element.Nodes().All(node => node is XElement);

    static XElement ReadPart(ZipArchive archive, string name)
    {
        const int limit = 16 * 1024;
        var entry = archive.GetEntry(name)!;
        if (entry.Length <= 0 || entry.Length > limit) throw new DocxFormatException(DocxFailure.Unsupported);
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = limit
        });
        return XDocument.Load(reader).Root ?? throw new DocxFormatException(DocxFailure.Invalid);
    }
}
