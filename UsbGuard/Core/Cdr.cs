using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace UsbGuard.Core;

/// <summary>Lớp 2b: Content Disarm &amp; Reconstruction - tái tạo file sạch.</summary>
public static class Cdr
{
    static readonly HashSet<string> OfficeXml = new() { ".docx", ".xlsx", ".pptx", ".docm", ".xlsm", ".pptm" };
    static readonly HashSet<string> Images = new() { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };
    static readonly HashSet<string> PlainSafe = new() { ".txt", ".csv", ".md", ".log" };

    /// <returns>(đường dẫn file sạch hoặc null, ghi chú)</returns>
    public static async Task<(string? path, string note)> SanitizeAsync(string src, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string ext = Path.GetExtension(src).ToLowerInvariant();
        string stem = Path.GetFileNameWithoutExtension(src);
        try
        {
            if (OfficeXml.Contains(ext)) return (SanitizeOffice(src, outDir, ext), "Đã bóc macro/ActiveX template");
            if (Images.Contains(ext))
            {
                string dest = Unique(outDir, stem + ".png");
                using var img = Image.FromFile(src);
                using var bmp = new Bitmap(img);
                bmp.Save(dest, ImageFormat.Png);
                return (dest, "Ảnh được dựng lại (PNG)");
            }
            if (ext == ".pdf") return (await SanitizePdfAsync(src, outDir, stem), "PDF dựng lại từ ảnh (mất JS/mã nhúng/text chọn được)");
            if (PlainSafe.Contains(ext))
            {
                string dest = Unique(outDir, Path.GetFileName(src));
                File.Copy(src, dest);
                return (dest, "Văn bản thuần, sao chép nguyên");
            }
            return (null, $"Chưa hỗ trợ CDR cho {ext}: cách ly");
        }
        catch (Exception ex) { return (null, "Lỗi CDR: " + ex.Message); }
    }

    // ---------- Office OOXML ----------
    static string SanitizeOffice(string src, string outDir, string ext)
    {
        string newExt = ext switch { ".docm" => ".docx", ".xlsm" => ".xlsx", ".pptm" => ".pptx", _ => ext };
        string dest = Unique(outDir, Path.GetFileNameWithoutExtension(src) + newExt);
        File.Copy(src, dest, true);
        File.SetAttributes(dest, System.IO.FileAttributes.Normal);

        using var zip = ZipFile.Open(dest, ZipArchiveMode.Update);
        foreach (var e in zip.Entries.ToList())
        {
            string n = e.FullName.ToLowerInvariant();
            if (n.EndsWith("vbaproject.bin") || n.EndsWith("vbadata.xml")) e.Delete();
        }
        foreach (var e in zip.Entries.ToList())
        {
            if (e.FullName != "[Content_Types].xml" && !e.FullName.EndsWith(".rels")) continue;
            string text;
            using (var r = new StreamReader(e.Open(), Encoding.UTF8)) text = r.ReadToEnd();
            string fixedText = Rewrite(text, e.FullName);
            if (fixedText == text) continue;
            string name = e.FullName;
            e.Delete();
            var ne = zip.CreateEntry(name);
            using var w = new StreamWriter(ne.Open(), new UTF8Encoding(false));
            w.Write(fixedText);
        }
        return dest;
    }

    static string Rewrite(string text, string name)
    {
        if (name == "[Content_Types].xml")
        {
            text = Regex.Replace(text, @"<Override [^>]*(vbaProject|vbaData)[^>]*/>", "", RegexOptions.IgnoreCase);
            text = text.Replace("application/vnd.ms-word.document.macroEnabled.main+xml",
                                "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml")
                       .Replace("application/vnd.ms-excel.sheet.macroEnabled.main+xml",
                                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")
                       .Replace("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml",
                                "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml");
        }
        else
        {
            text = Regex.Replace(text, @"<Relationship [^>]*(vbaProject|vbaData)[^>]*/>", "", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"<Relationship [^>]*attachedTemplate[^>]*/>", "", RegexOptions.IgnoreCase);
        }
        return text;
    }

    // ---------- PDF: render từng trang -> JPEG -> ghép PDF mới ----------
    static async Task<string> SanitizePdfAsync(string src, string outDir, string stem)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(src));
        var doc = await PdfDocument.LoadFromFileAsync(file);
        var pages = new List<(byte[] data, int w, int h, double pw, double ph)>();

        for (uint i = 0; i < doc.PageCount; i++)
        {
            using var page = doc.GetPage(i);
            var size = page.Size; // đơn vị 1/96 inch
            var opt = new PdfPageRenderOptions { DestinationWidth = (uint)(size.Width * 2) };
            using var ras = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(ras, opt);
            ras.Seek(0);
            using var net = ras.AsStreamForRead();
            using var bmp = new Bitmap(net);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Jpeg);
            pages.Add((ms.ToArray(), bmp.Width, bmp.Height, size.Width * 0.75, size.Height * 0.75));
        }

        string dest = Unique(outDir, stem + ".pdf");
        WritePdf(dest, pages);
        return dest;
    }

    static void WritePdf(string path, List<(byte[] data, int w, int h, double pw, double ph)> pages)
    {
        var inv = CultureInfo.InvariantCulture;
        using var fs = File.Create(path);
        var offsets = new List<long>();
        void Raw(string s) { var b = Encoding.ASCII.GetBytes(s); fs.Write(b, 0, b.Length); }
        void Begin(int id) { offsets.Add(fs.Position); Raw($"{id} 0 obj\n"); }

        Raw("%PDF-1.4\n");
        int n = pages.Count;
        Begin(1); Raw("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        string kids = string.Join(" ", Enumerable.Range(0, n).Select(i => $"{3 + 3 * i} 0 R"));
        Begin(2); Raw($"<< /Type /Pages /Kids [{kids}] /Count {n} >>\nendobj\n");

        for (int i = 0; i < n; i++)
        {
            var p = pages[i];
            string pw = p.pw.ToString("0.##", inv), ph = p.ph.ToString("0.##", inv);
            Begin(3 + 3 * i);
            Raw($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pw} {ph}] /Resources << /XObject << /Im0 {5 + 3 * i} 0 R >> >> /Contents {4 + 3 * i} 0 R >>\nendobj\n");
            string content = $"q {pw} 0 0 {ph} 0 0 cm /Im0 Do Q";
            Begin(4 + 3 * i);
            Raw($"<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");
            Begin(5 + 3 * i);
            Raw($"<< /Type /XObject /Subtype /Image /Width {p.w} /Height {p.h} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {p.data.Length} >>\nstream\n");
            fs.Write(p.data, 0, p.data.Length);
            Raw("\nendstream\nendobj\n");
        }

        long xref = fs.Position;
        int total = offsets.Count + 1;
        Raw($"xref\n0 {total}\n0000000000 65535 f \n");
        foreach (var o in offsets) Raw($"{o:D10} 00000 n \n");
        Raw($"trailer\n<< /Size {total} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF");
    }

    static string Unique(string dir, string fileName)
    {
        string path = Path.Combine(dir, fileName);
        for (int i = 1; File.Exists(path); i++)
            path = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(fileName)}_{i}{Path.GetExtension(fileName)}");
        return path;
    }
}
