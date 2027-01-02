using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using UsbGuard.Core;

namespace UsbGuard.Worker;

internal static class LabOfficeReader
{
    static readonly byte[] OleHeader = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    internal static XElement Read(byte[] input, IReadOnlyDictionary<string, string> fixedParts, string contentPath)
    {
        if (input.AsSpan().StartsWith(OleHeader)) throw new OfficeFormatException(OfficeFailure.OleContainer);
        if (input.Length > DemoOfficePackage.MaxBytes) throw new OfficeFormatException(OfficeFailure.Unsupported);
        try
        {
            using var stream = new MemoryStream(input, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Count != fixedParts.Count + 1 || archive.GetEntry(contentPath) is null ||
                fixedParts.Keys.Any(name => archive.GetEntry(name) is null))
                throw new OfficeFormatException(OfficeFailure.Unsupported);
            foreach (var (name, expected) in fixedParts)
            {
                if (!XNode.DeepEquals(ReadPart(archive, name), XElement.Parse(expected)))
                    throw new OfficeFormatException(OfficeFailure.Unsupported);
            }
            return ReadPart(archive, contentPath);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            throw new OfficeFormatException(OfficeFailure.Invalid);
        }
    }

    internal static bool ContainsOnly(XElement element, XName name, params string[] attributes) =>
        element.Name == name && element.Attributes().All(a => a.IsNamespaceDeclaration ||
            (a.Name.Namespace == XNamespace.None && attributes.Contains(a.Name.LocalName))) &&
        element.Nodes().All(node => node is XElement);

    static XElement ReadPart(ZipArchive archive, string name)
    {
        const int limit = 16 * 1024;
        var entry = archive.GetEntry(name)!;
        if (entry.Length <= 0 || entry.Length > limit) throw new OfficeFormatException(OfficeFailure.Unsupported);
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = limit
        });
        return XDocument.Load(reader).Root ?? throw new OfficeFormatException(OfficeFailure.Invalid);
    }
}
