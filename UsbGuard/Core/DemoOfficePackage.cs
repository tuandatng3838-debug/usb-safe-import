using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace UsbGuard.Core;

internal enum OfficeFailure { Invalid = 3, OleContainer = 4, Unsupported = 5 }

internal sealed class OfficeFormatException(OfficeFailure failure) : IOException(failure switch
{
    OfficeFailure.OleContainer => "Tệp dùng gói OLE hoặc định dạng Office được bảo vệ.",
    OfficeFailure.Unsupported => "Tài liệu Office chứa thành phần ngoài phạm vi mẫu.",
    _ => "Không đọc được cấu trúc hoặc dữ liệu Office từ Worker."
})
{
    internal OfficeFailure Failure { get; } = failure;
}

internal static class DemoOfficePackage
{
    internal const int MaxBytes = 64 * 1024;
    internal const int MaxPayload = 4096;

    internal static byte[] Build(IReadOnlyDictionary<string, string> fixedParts, string contentPath, XElement content)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, xml) in fixedParts) AddPart(zip, name, xml);
            AddPart(zip, contentPath, content.ToString(SaveOptions.DisableFormatting));
        }
        if (output.Length > MaxBytes) throw new OfficeFormatException(OfficeFailure.Invalid);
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
