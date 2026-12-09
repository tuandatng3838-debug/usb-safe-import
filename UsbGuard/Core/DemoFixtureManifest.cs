using System.Security.Cryptography;

namespace UsbGuard.Core;

public enum DemoFixtureId { GoldCircle, GreenSquare, TextFake, RasterPdf, PlainDocx, ValuesXlsx, TextPptx }

public sealed record DemoFixture(DemoFixtureId Id, string Name, string InputHash,
    int Width, int Height, string? PixelHash, string? OutputHash)
{
    public int PixelByteCount => checked(Width * Height * 4);
    public bool IsPdf => Id == DemoFixtureId.RasterPdf;
    public bool IsDocx => Id == DemoFixtureId.PlainDocx;
    public bool IsOffice => Id is DemoFixtureId.PlainDocx or DemoFixtureId.ValuesXlsx or DemoFixtureId.TextPptx;
    public bool UsesRecordedHash => IsPdf || IsOffice;
    public bool CanSanitize => PixelHash is not null || UsesRecordedHash;
    public bool IsKnownInput(ReadOnlySpan<byte> bytes) => DemoFixtureManifest.Hash(bytes) == InputHash;
}

public static class DemoFixtureManifest
{
    public const int PdfPageCount = 2;
    public const int PdfWidth = 640, PdfHeight = 480;
    public const int PdfWidthPoints = 320, PdfHeightPoints = 240;
    public const int PdfInputLimit = 128 * 1024;
    public const int PdfPayloadLength = PdfPageCount * PdfWidth * PdfHeight * 3;
    public const int PdfOutputLimit = PdfPayloadLength + 64 * 1024;
    public const string DocxTextHash = "B14D548BCE731264CF27B1A6A3AAECF0AE641FE60E907B7D8125546EA31CFB7E";

    public const string XlsxValuesHash = "F4C192F88D3B892B1DB43E440B71A7BA433C72C0321366621883342147FF3592";

    public const string PptxTextHash = "17CC5E1512F05B4E70E6B6DAA8C7A54CF62450A2DE4231CAAB3C17910B97C9E1";

    public static DemoFixture Get(DemoFixtureId id) => id switch
    {
        DemoFixtureId.GoldCircle => new(id, "gold-circle.png",
            "5EB32AAA0AEA7ABA486B25EF8E7522DA01ED3FE10AEE62D68A908B53AABEFAD8", 96, 96,
            "16987A6E78C3B4F8AAB6631B1D5BDB933C95EB7A99AB2E315604BF0C95B0437D",
            "736675F5F17D0D072E2CE86B704EB8A0ACDA1F87821119E22E6B4A7C15E134C1"),
        DemoFixtureId.GreenSquare => new(id, "green-square.png",
            "B71EC64673F1A342F0F5DF8FD6633197C00E9327ACF9268C40B865A1D94841CB", 96, 96,
            "C7E4FA424C228EBCE53FCB67F6BBD7C04F1A92EDF894D2BB03479083639718A8",
            "41CF605EBA27AF9F281D59084B5D9884316F167640531E0E32498B548B7E2EA3"),
        DemoFixtureId.TextFake => new(id, "text-fake.png",
            "2CF6813CE2B0E5F89CFAB1214639C90E3EB6FC7F2BB589808948A5B2BB504535", 0, 0, null, null),
        DemoFixtureId.RasterPdf => new(id, "raster-sample.pdf",
            "CFB52A067403DB005564A34406705A2083F677617A23AC3BAE3C03BBF18DB279", 0, 0, null, null),
        DemoFixtureId.PlainDocx => new(id, "plain-sample.docx",
            "F9C7C526E0524D3408A6AACD891AE4C86B1149B526972E9976958A36373A4077", 0, 0, null, null),
        DemoFixtureId.ValuesXlsx => new(id, "values-sample.xlsx",
            "C15EFBD0695E71234B8C9C9A34BA27D919932AA30D66EDFB4D8ECC24BD66B701", 0, 0, null, null),
        DemoFixtureId.TextPptx => new(id, "text-slide.pptx",
            "E3C7EFF5EE66F1AAE83AB6BF7EBEAF44E8E74B37755ADF03C15D333E9E0B6A4D", 0, 0, null, null),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
