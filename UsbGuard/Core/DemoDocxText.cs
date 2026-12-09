using System.Text;
using System.Xml;

namespace UsbGuard.Core;

internal enum DocxFailure { Invalid = 3, OleContainer = 4, Unsupported = 5 }

internal sealed class DocxFormatException(DocxFailure failure) : IOException(failure switch
{
    DocxFailure.OleContainer => "Tệp dùng gói OLE hoặc định dạng Office được bảo vệ.",
    DocxFailure.Unsupported => "DOCX chứa thành phần ngoài phạm vi văn bản đơn giản.",
    _ => "Không đọc được cấu trúc DOCX hoặc văn bản từ Worker."
})
{
    internal DocxFailure Failure { get; } = failure;
}

internal static class DemoDocxText
{
    internal const int MaxPayload = 4096;
    internal const string DocumentPath = "word/document.xml";
    internal const string TypesPath = "[Content_Types].xml";
    internal const string RelationshipsPath = "_rels/.rels";
    internal const string Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    internal const string Types = """
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>
        """;
    internal const string Relationships = """
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>
        """;
    static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    internal static byte[] Encode(IEnumerable<string> paragraphs)
    {
        byte[] bytes = StrictUtf8.GetBytes(string.Join('\n', paragraphs));
        Decode(bytes);
        return bytes;
    }

    internal static string[] Decode(byte[] payload)
    {
        if (payload.Length is 0 or > MaxPayload) throw new DocxFormatException(DocxFailure.Invalid);
        try
        {
            string[] paragraphs = StrictUtf8.GetString(payload).Split('\n');
            if (paragraphs.Length > 32 || paragraphs.Any(text => string.IsNullOrWhiteSpace(text) ||
                text.Length > 512 || text.Any(char.IsControl))) throw new DocxFormatException(DocxFailure.Unsupported);
            foreach (string text in paragraphs) XmlConvert.VerifyXmlChars(text);
            return paragraphs;
        }
        catch (Exception ex) when (ex is DecoderFallbackException or XmlException)
        {
            throw new DocxFormatException(DocxFailure.Invalid);
        }
    }
}
