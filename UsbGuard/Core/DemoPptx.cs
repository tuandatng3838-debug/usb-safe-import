using System.IO.Compression;
using System.Xml.Linq;

namespace UsbGuard.Core;

internal static class DemoPptx
{
    internal const string SlidePath = "ppt/slides/slide1.xml";
    internal const string Presentation = "http://schemas.openxmlformats.org/presentationml/2006/main";
    internal const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    internal static readonly XName TextName = XName.Get("t", Drawing);
    static readonly (IReadOnlyDictionary<string, string> Parts, string Slide) Template = ReadTemplate();

    internal static IReadOnlyDictionary<string, string> FixedParts => Template.Parts;
    internal static XElement NewSlide() => XElement.Parse(Template.Slide);

    internal static byte[] Build(byte[] payload)
    {
        if (payload.Length > DemoOfficePackage.MaxPayload || DemoFixtureManifest.Hash(payload) != DemoFixtureManifest.PptxTextHash)
            throw new OfficeFormatException(OfficeFailure.Invalid);

        var slide = NewSlide();
        var boxes = slide.Descendants(TextName).ToArray();
        string[] text = DemoDocxText.Decode(payload);
        for (int i = 0; i < boxes.Length; i++) boxes[i].Value = text[i];
        return DemoOfficePackage.Build(FixedParts, SlidePath, slide);
    }

    static (IReadOnlyDictionary<string, string>, string) ReadTemplate()
    {
        using var resource = typeof(DemoPptx).Assembly.GetManifestResourceStream("UsbGuard.Resources.PlainSlideTemplate.pptx")
            ?? throw new OfficeFormatException(OfficeFailure.Invalid);
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        if (DemoFixtureManifest.Hash(buffer.ToArray()) != "35D37416FD28B74A2ECE3371B46AA35C19048D24F0B8D68E69E9C7C6016386AB")
            throw new OfficeFormatException(OfficeFailure.Invalid);

        buffer.Position = 0;
        using var zip = new ZipArchive(buffer, ZipArchiveMode.Read);
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            parts.Add(entry.FullName, reader.ReadToEnd());
        }

        string slide = parts[SlidePath];
        parts.Remove(SlidePath);
        return (parts, slide);
    }
}
