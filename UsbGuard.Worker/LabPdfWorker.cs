using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using UsbGuard.Core;
using static UsbGuard.Core.DemoFixtureManifest;

namespace UsbGuard.Worker;

internal static class LabPdfWorker
{
    public static async Task<int> RunAsync()
    {
        try
        {
            using var input = Console.OpenStandardInput();
            var buffer = new byte[PdfInputLimit + 1];
            int count = input.ReadAtLeast(buffer, buffer.Length, false);
            if (count > PdfInputLimit || !Get(DemoFixtureId.RasterPdf).IsKnownInput(buffer.AsSpan(0, count))) return 2;

            using var source = new MemoryStream(buffer, 0, count, writable: false);
            using var randomAccess = source.AsRandomAccessStream();
            var document = await PdfDocument.LoadFromStreamAsync(randomAccess);
            if (document.PageCount != PdfPageCount) return 2;

            using var output = Console.OpenStandardOutput();
            for (uint index = 0; index < PdfPageCount; index++)
            {
                using var page = document.GetPage(index);
                if (Math.Abs(page.Size.Width * 0.75 - PdfWidthPoints) > 0.05 ||
                    Math.Abs(page.Size.Height * 0.75 - PdfHeightPoints) > 0.05) return 2;
                using var rendered = new InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(rendered, new PdfPageRenderOptions
                {
                    DestinationWidth = PdfWidth,
                    BitmapEncoderId = BitmapEncoder.PngEncoderId
                });
                if (rendered.Size is 0 or > 4 * 1024 * 1024) return 2;
                rendered.Seek(0);
                using var png = rendered.AsStreamForRead();
                using var image = Image.FromStream(png, false, true);
                if (image.Width is <= 0 or > 2048 || image.Height is <= 0 or > 2048 ||
                    Math.Abs(image.Width / (double)image.Height - PdfWidth / (double)PdfHeight) > 0.01) return 2;
                using var pagePixels = new Bitmap(PdfWidth, PdfHeight, PixelFormat.Format24bppRgb);
                using (var graphics = Graphics.FromImage(pagePixels))
                {
                    graphics.Clear(System.Drawing.Color.White);
                    graphics.DrawImage(image, 0, 0, PdfWidth, PdfHeight);
                }
                WriteRgb(pagePixels, output);
            }
            return 0;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    static void WriteRgb(Bitmap bitmap, Stream output)
    {
        var area = new Rectangle(0, 0, PdfWidth, PdfHeight);
        var bits = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[PdfWidth * 3];
            for (int y = 0; y < PdfHeight; y++)
            {
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, row.Length);
                for (int i = 0; i < row.Length; i += 3) (row[i], row[i + 2]) = (row[i + 2], row[i]);
                output.Write(row);
            }
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
    }
}
