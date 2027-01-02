using System.IO.Compression;
using System.Text;
using static UsbGuard.Core.DemoFixtureManifest;

namespace UsbGuard.Core;

// The worker supplies RGB only. The host defines every PDF object and page dimension.
internal static class DemoPdfRaster
{
    public static byte[] Encode(byte[] pixels)
    {
        if (pixels.Length != PdfPayloadLength) throw new InvalidDataException("Kích thước raster PDF không khớp.");
        const int pageBytes = PdfWidth * PdfHeight * 3;
        using var pdf = new MemoryStream();
        var offsets = new List<long>();
        void Write(string value) => pdf.Write(Encoding.ASCII.GetBytes(value));
        void Begin(int id)
        {
            offsets.Add(pdf.Position);
            Write($"{id} 0 obj\n");
        }
        void End() => Write("endobj\n");

        Write("%PDF-1.4\n");
        Begin(1); Write("<< /Type /Catalog /Pages 2 0 R >>\n"); End();
        string kids = string.Join(' ', Enumerable.Range(0, PdfPageCount).Select(i => $"{3 + i * 3} 0 R"));
        Begin(2); Write($"<< /Type /Pages /Kids [{kids}] /Count {PdfPageCount} >>\n"); End();
        for (int page = 0; page < PdfPageCount; page++)
        {
            int id = 3 + page * 3;
            Begin(id);
            Write($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PdfWidthPoints} {PdfHeightPoints}] /Resources << /XObject << /Im0 {id + 2} 0 R >> >> /Contents {id + 1} 0 R >>\n");
            End();
            string imagePlacement = $"q {PdfWidthPoints} 0 0 {PdfHeightPoints} 0 0 cm /Im0 Do Q";
            Begin(id + 1);
            Write($"<< /Length {imagePlacement.Length} >>\nstream\n{imagePlacement}\nendstream\n");
            End();
            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                zlib.Write(pixels.AsSpan(page * pageBytes, pageBytes));
            Begin(id + 2);
            Write($"<< /Type /XObject /Subtype /Image /Width {PdfWidth} /Height {PdfHeight} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {compressed.Length} >>\nstream\n");
            compressed.WriteTo(pdf);
            Write("\nendstream\n"); End();
        }
        long crossReference = pdf.Position;
        int objects = offsets.Count + 1;
        Write($"xref\n0 {objects}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Write(FormattableString.Invariant($"{offset:D10} 00000 n \n"));
        Write($"trailer\n<< /Size {objects} /Root 1 0 R >>\nstartxref\n{crossReference}\n%%EOF\n");
        if (pdf.Length > PdfOutputLimit) throw new InvalidDataException("PDF đã dựng vượt giới hạn dữ liệu.");
        return pdf.ToArray();
    }
}
