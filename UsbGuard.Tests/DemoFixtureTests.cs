using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class DemoFixtureTests
{
    [Theory]
    [InlineData(DemoFixtureId.GoldCircle, 255, 200, 42)]
    [InlineData(DemoFixtureId.GreenSquare, 30, 200, 120)]
    public async Task RecreatedPngHasOnlyRequiredChunksAndKnownPixels(DemoFixtureId id, byte r, byte g, byte b)
    {
        var fixture = DemoFixtures.Get(id);
        byte[] input = await DemoFixtures.ReadAsync(fixture, CancellationToken.None);
        byte[] rgba = InflatePixels(input);
        byte[] output = DemoFixtures.EncodeVerified(fixture, rgba);
        Assert.Equal(rgba, InflatePixels(output));
        Assert.Equal(new byte[] { r, g, b, 255 }, rgba.AsSpan((48 * 96 + 48) * 4, 4).ToArray());
        Assert.Equal(new[] { "IHDR", "IDAT", "IEND" }, VerifiedChunks(output));
    }

    [Fact]
    public async Task CorruptOrOtherFixturePixelsFailBeforePublish()
    {
        var gold = DemoFixtures.Get(DemoFixtureId.GoldCircle);
        var green = DemoFixtures.Get(DemoFixtureId.GreenSquare);
        byte[] otherPixels = InflatePixels(await DemoFixtures.ReadAsync(green, CancellationToken.None));
        Assert.Throws<InvalidDataException>(() => DemoFixtures.EncodeVerified(gold, otherPixels));
        Assert.Throws<InvalidDataException>(() => DemoFixtures.EncodeVerified(gold, otherPixels[..^1]));
        Assert.Throws<InvalidDataException>(() => DemoFixtures.EncodeVerified(gold, [..otherPixels, 0]));
        byte[] ownPixels = InflatePixels(await DemoFixtures.ReadAsync(gold, CancellationToken.None));
        ownPixels[45] ^= 1;
        Assert.Throws<InvalidDataException>(() => DemoFixtures.EncodeVerified(gold, ownPixels));
    }

    [Fact]
    public async Task TextFixtureIsEmbeddedButHasNoPngSignature()
    {
        var fixture = DemoFixtures.Get(DemoFixtureId.TextFake);
        Assert.False(DemoFixtures.IsPng(await DemoFixtures.ReadAsync(fixture, CancellationToken.None)));
    }

    internal static byte[] InflatePixels(byte[] png)
    {
        using var data = new MemoryStream();
        for (int offset = 8; offset < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset, 4));
            if (png.AsSpan(offset + 4, 4).SequenceEqual("IDAT"u8)) data.Write(png, offset + 8, length);
            offset += 12 + length;
        }
        data.Position = 0;
        using var inflater = new ZLibStream(data, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        inflater.CopyTo(decoded);
        byte[] filtered = decoded.ToArray();
        Assert.Equal(96 * 385, filtered.Length);
        var rgba = new byte[96 * 384];
        for (int y = 0; y < 96; y++)
        {
            Assert.Equal(0, filtered[y * 385]);
            filtered.AsSpan(y * 385 + 1, 384).CopyTo(rgba.AsSpan(y * 384));
        }
        return rgba;
    }

    static string[] VerifiedChunks(byte[] png)
    {
        var chunks = new List<string>();
        int offset = 8;
        while (offset < png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset, 4));
            Assert.InRange(length, 0, png.Length - offset - 12);
            chunks.Add(Encoding.ASCII.GetString(png, offset + 4, 4));
            uint crc = uint.MaxValue;
            foreach (byte value in png.AsSpan(offset + 4, length + 4))
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
            }
            Assert.Equal(~crc, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + length + 8, 4)));
            offset += length + 12;
        }
        Assert.Equal(png.Length, offset);
        return chunks.ToArray();
    }
}
