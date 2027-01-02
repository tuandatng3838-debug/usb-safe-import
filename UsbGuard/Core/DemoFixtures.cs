using System.Buffers.Binary;

namespace UsbGuard.Core;

public static class DemoFixtures
{
    static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];

    public static DemoFixture Get(DemoFixtureId id) => DemoFixtureManifest.Get(id);

    public static bool IsPng(ReadOnlySpan<byte> bytes) => bytes.StartsWith(Signature);
    public static bool IsPdf(ReadOnlySpan<byte> bytes) => bytes.StartsWith("%PDF-"u8);
    internal static bool IsZip(ReadOnlySpan<byte> bytes) => bytes.StartsWith(new byte[] { 0x50, 0x4B, 3, 4 });

    internal static int InputLimit(DemoFixture fixture) => fixture.Id switch
    {
        DemoFixtureId.RasterPdf => DemoFixtureManifest.PdfInputLimit,
        _ when fixture.IsOffice => DemoOfficePackage.MaxBytes,
        _ => LabPngSnapshot.MaxInputBytes
    };

    public static async Task<byte[]> ReadAsync(DemoFixture fixture, CancellationToken cancel)
    {
        fixture = Get(fixture.Id);
        using var input = OpenEmbedded(fixture);
        byte[] snapshot = await LabPngSnapshot.ReadAsync(input, static () => true, cancel).ConfigureAwait(false);
        if (!fixture.IsKnownInput(snapshot)) throw new InvalidDataException("Mã SHA-256 của tệp mẫu không khớp.");
        return snapshot;
    }

    public static long EmbeddedSize(DemoFixtureId id)
    {
        using var input = OpenEmbedded(Get(id));
        return input.Length;
    }

    static Stream OpenEmbedded(DemoFixture fixture) =>
        typeof(DemoFixtures).Assembly.GetManifestResourceStream("UsbGuard.DemoFixtures." + fixture.Name)
            ?? throw new InvalidDataException("Thiếu tệp mẫu đi kèm.");

    public static byte[] EncodeVerified(DemoFixture fixture, byte[] pixels)
    {
        fixture = Get(fixture.Id);
        if (fixture.IsPdf) return DemoPdfRaster.Encode(pixels);
        if (fixture.IsDocx) return DemoDocx.Build(pixels);
        if (fixture.Id == DemoFixtureId.ValuesXlsx) return DemoXlsx.Build(pixels);
        if (fixture.Id == DemoFixtureId.TextPptx) return DemoPptx.Build(pixels);
        if (fixture.PixelHash is null || pixels.Length != fixture.PixelByteCount ||
            DemoFixtureManifest.Hash(pixels) != fixture.PixelHash)
            throw new InvalidDataException("Kết quả Worker khác mẫu điểm ảnh đã duyệt.");

        using var png = new MemoryStream();
        png.Write(Signature);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, fixture.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], fixture.Height);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(png, "IHDR"u8, header);

        WriteChunk(png, "IDAT"u8, StoredScanlines(fixture, pixels));
        WriteChunk(png, "IEND"u8, []);
        byte[] output = png.ToArray();
        if (DemoFixtureManifest.Hash(output) != fixture.OutputHash)
            throw new InvalidDataException("PNG tạo lại không khớp SHA-256 trong danh sách mẫu.");
        return output;
    }

    static byte[] StoredScanlines(DemoFixture fixture, ReadOnlySpan<byte> pixels)
    {
        // One uncompressed DEFLATE block makes these small, fixed PNGs reproducible across runtimes.
        int stride = fixture.Width * 4;
        ushort length = checked((ushort)(fixture.Height * (stride + 1)));
        var data = new byte[length + 11];
        data[0] = 0x78;
        data[1] = 0x01;
        data[2] = 0x01;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(3), length);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(5), unchecked((ushort)~length));
        Span<byte> scanlines = data.AsSpan(7, length);
        for (int row = 0; row < fixture.Height; row++)
            pixels.Slice(row * stride, stride).CopyTo(scanlines.Slice(row * (stride + 1) + 1, stride));

        const uint adlerModulus = 65521;
        uint first = 1, second = 0;
        foreach (byte value in scanlines)
        {
            first = (first + value) % adlerModulus;
            second = (second + first) % adlerModulus;
        }
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(7 + length), (second << 16) | first);
        return data;
    }

    static void WriteChunk(Stream png, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> content)
    {
        Span<byte> field = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(field, content.Length);
        png.Write(field);
        png.Write(kind);
        png.Write(content);
        uint crc = UpdateCrc(UpdateCrc(uint.MaxValue, kind), content);
        BinaryPrimitives.WriteUInt32BigEndian(field, ~crc);
        png.Write(field);
    }

    static uint UpdateCrc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        }
        return crc;
    }
}
