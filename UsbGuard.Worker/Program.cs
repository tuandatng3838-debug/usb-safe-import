using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;
using UsbGuard.Core;

namespace UsbGuard.Worker;

internal static class Program
{
    const int MaxBytes = 20 * 1024 * 1024;
    const int MaxPixels = 16_000_000;
    static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    // Lab worker. The caller supplies a known benign fixture on stdin, never a path.
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--lab-isolation-probe")
            return IsolationProbe.Run(args[1]);
        if (args is ["--lab-pdf"])
            return LabPdfWorker.RunAsync().GetAwaiter().GetResult();
        if (args is ["--lab-docx"])
            return RunOffice(DemoFixtureId.PlainDocx, LabDocxReader.Extract);
        if (args is ["--lab-xlsx"])
            return RunOffice(DemoFixtureId.ValuesXlsx, LabXlsxReader.Extract);
        if (args is ["--lab-pptx"])
            return RunOffice(DemoFixtureId.TextPptx, LabPptxReader.Extract);
        if (args.Length != 2 || args[0] != "--lab-png" ||
            !Enum.TryParse<DemoFixtureId>(args[1], out var id) ||
            id is not (DemoFixtureId.GoldCircle or DemoFixtureId.GreenSquare)) return 2;
        try
        {
            using var source = new MemoryStream();
            using var input = Console.OpenStandardInput();
            var buffer = new byte[65536];
            int n;
            while ((n = input.Read(buffer)) > 0)
            {
                if (source.Length + n > MaxBytes) throw new InvalidDataException();
                source.Write(buffer, 0, n);
            }
            var fixture = DemoFixtureManifest.Get(id);
            var bytes = source.GetBuffer().AsSpan(0, checked((int)source.Length));
            if (!fixture.IsKnownInput(bytes)) throw new InvalidDataException();
            var (width, height) = ValidateProfile(bytes);
            if (width != fixture.Width || height != fixture.Height) throw new InvalidDataException();
            source.Position = 0;
            using var image = Image.FromStream(source, false, true);
            if (image.Width != width || image.Height != height || image.RawFormat.Guid != ImageFormat.Png.Guid)
                throw new InvalidDataException();
            var rectangle = new Rectangle(0, 0, width, height);
            var sourceBitmap = (Bitmap)image;
            var read = sourceBitmap.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                using var output = Console.OpenStandardOutput();
                var row = new byte[checked(width * 4)];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(read.Scan0, y * read.Stride), row, 0, row.Length);
                    for (int x = 0; x < row.Length; x += 4)
                        (row[x], row[x + 2]) = (row[x + 2], row[x]);
                    output.Write(row);
                }
            }
            finally { sourceBitmap.UnlockBits(read); }
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("PNG_LAB_REJECTED");
            return 1;
        }
    }

    static int RunOffice(DemoFixtureId fixtureId, Func<byte[], byte[]> extract)
    {
        try
        {
            using var input = Console.OpenStandardInput();
            var bytes = new byte[DemoOfficePackage.MaxBytes + 1];
            int count = input.ReadAtLeast(bytes, bytes.Length, false);
            if (count > DemoOfficePackage.MaxBytes ||
                !DemoFixtureManifest.Get(fixtureId).IsKnownInput(bytes.AsSpan(0, count))) return 2;
            byte[] text = extract(bytes[..count]);
            using var output = Console.OpenStandardOutput();
            output.Write(text);
            return 0;
        }
        catch (OfficeFormatException ex) { return (int)ex.Failure; }
        catch (IOException) { return 1; }
    }

    static (int Width, int Height) ValidateProfile(ReadOnlySpan<byte> png)
    {
        if (png.Length < 33 || !png[..8].SequenceEqual(Signature)) throw new InvalidDataException();
        int offset = 8, width = 0, height = 0;
        bool sawData = false;
        while (png.Length - offset >= 12)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(png[offset..]);
            if (length > png.Length - offset - 12) throw new InvalidDataException();
            var type = png.Slice(offset + 4, 4);
            int size = (int)length;
            var data = png.Slice(offset + 8, size);
            var storedCrc = BinaryPrimitives.ReadUInt32BigEndian(png[(offset + 8 + size)..]);
            if (Crc(png.Slice(offset + 4, size + 4)) != storedCrc) throw new InvalidDataException();
            if (offset == 8)
            {
                if (!type.SequenceEqual("IHDR"u8) || size != 13) throw new InvalidDataException();
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                if (width <= 0 || height <= 0 || (long)width * height > MaxPixels ||
                    data[8] != 8 || data[9] is not (2 or 6) ||
                    data[10] != 0 || data[11] != 0 || data[12] != 0) throw new InvalidDataException();
            }
            else if (type.SequenceEqual("IDAT"u8)) sawData = true;
            else if (type.SequenceEqual("IEND"u8))
            {
                if (!sawData || size != 0 || offset + 12 != png.Length) throw new InvalidDataException();
                return (width, height);
            }
            else if (!type.SequenceEqual("tEXt"u8)) throw new InvalidDataException();
            offset += size + 12;
        }
        throw new InvalidDataException();
    }

    static uint Crc(ReadOnlySpan<byte> bytes)
    {
        uint value = uint.MaxValue;
        foreach (byte b in bytes)
        {
            value ^= b;
            for (int i = 0; i < 8; ++i)
                value = (value >> 1) ^ ((value & 1) == 0 ? 0u : 0xedb88320u);
        }
        return ~value;
    }
}
