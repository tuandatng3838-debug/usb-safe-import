using System.Xml.Linq;
using static UsbGuard.Core.DemoDocxText;

namespace UsbGuard.Core;

internal static class DemoDocx
{
    internal static byte[] Build(byte[] payload)
    {
        if (payload.Length > DemoOfficePackage.MaxPayload || DemoFixtureManifest.Hash(payload) != DemoFixtureManifest.DocxTextHash)
            throw new OfficeFormatException(OfficeFailure.Invalid);
        string[] paragraphs = Decode(payload);
        XNamespace w = Word;
        var body = new XElement(w + "body", paragraphs.Select(text => new XElement(w + "p",
            new XElement(w + "r", new XElement(w + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)))));

        return DemoOfficePackage.Build(FixedParts, DocumentPath, new XElement(w + "document", body));
    }
}
