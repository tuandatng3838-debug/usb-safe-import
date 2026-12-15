using System.Xml.Linq;
using UsbGuard.Core;

namespace UsbGuard.Worker;

internal static class LabPptxReader
{
    internal static byte[] Extract(byte[] input)
    {
        var slide = LabOfficeReader.Read(input, DemoPptx.FixedParts, DemoPptx.SlidePath);
        var template = DemoPptx.NewSlide();
        var markers = template.Descendants(DemoPptx.TextName).ToArray();
        var boxes = slide.Descendants(DemoPptx.TextName).ToArray();
        if (boxes.Length != markers.Length || boxes.Any(box => box.Nodes().Any(node => node is not XText)))
            throw new OfficeFormatException(OfficeFailure.Unsupported);

        string[] text = boxes.Select(box => box.Value).ToArray();
        for (int i = 0; i < boxes.Length; i++) boxes[i].Value = markers[i].Value;
        if (!XNode.DeepEquals(slide, template))
            throw new OfficeFormatException(OfficeFailure.Unsupported);

        return DemoDocxText.Encode(text);
    }
}
