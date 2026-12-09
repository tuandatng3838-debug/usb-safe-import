using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using static UsbGuard.Core.DemoDocxText;

namespace UsbGuard.Core;

internal static class DemoDocx
{
    internal static byte[] Build(byte[] payload)
    {
        if (payload.Length > MaxPayload || DemoFixtureManifest.Hash(payload) != DemoFixtureManifest.DocxTextHash)
            throw new DocxFormatException(DocxFailure.Invalid);
        string[] paragraphs = Decode(payload);
        XNamespace w = Word;
        var body = new XElement(w + "body", paragraphs.Select(text => new XElement(w + "p",
            new XElement(w + "r", new XElement(w + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)))));

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddPart(zip, TypesPath, Types);
            AddPart(zip, RelationshipsPath, Relationships);
            AddPart(zip, DocumentPath, new XElement(w + "document", body).ToString(SaveOptions.DisableFormatting));
        }
        if (output.Length > DemoFixtureManifest.DocxOutputLimit) throw new DocxFormatException(DocxFailure.Invalid);
        return output.ToArray();
    }

    static void AddPart(ZipArchive zip, string name, string xml)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes(xml));
    }
}
