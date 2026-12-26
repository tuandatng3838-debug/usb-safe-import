using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsbGuard.Core;

internal sealed record UsbRootFile(string Name, long Size);

internal static class UsbRootFiles
{
    const string VolumePrefix = @"\\?\Volume{";

    internal static IReadOnlyList<UsbRootFile> List(string volumeId, CancellationToken cancel, int maximumFiles = int.MaxValue)
    {
        ValidateVolumeId(volumeId);
        var files = new List<UsbRootFile>();
        foreach (var file in new DirectoryInfo(volumeId).EnumerateFiles())
        {
            cancel.ThrowIfCancellationRequested();
            if (files.Count >= maximumFiles) throw new InvalidDataException("Quá nhiều tệp trong thư mục gốc USB.");
            files.Add(new(file.Name, file.Length));
        }
        return files.OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static async Task<byte[]> ReadAsync(string volumeId, string name, Func<bool> sameAttachment, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (!sameAttachment()) throw new OperationCanceledException(cancel);
        using var stream = OpenVerifiedRead(volumeId, name, cancel);
        return await LabPngSnapshot.ReadAsync(stream, sameAttachment, cancel).ConfigureAwait(false);
    }

    internal static FileStream OpenVerifiedRead(string volumeId, string name, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        string expected = SelectedPath(volumeId, name);
        const uint genericRead = 0x80000000, shareRead = 1, openExisting = 3;
        const uint openReparsePoint = 0x00200000, overlapped = 0x40000000;
        var handle = CreateFileW(expected, genericRead, shareRead, IntPtr.Zero, openExisting,
            openReparsePoint | overlapped, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid)
                throw new IOException("Không mở được tệp trên volume đã chọn.", new Win32Exception(Marshal.GetLastWin32Error()));

            // FAT32 can reject FileAttributeTagInfo; only the handle attributes are needed.
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(handle);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new OperationCanceledException("Không xác minh được thuộc tính của tệp.", ex, cancel);
            }
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("Chỉ cho đọc tệp thường trong thư mục gốc USB.");

            var final = new StringBuilder(512);
            const uint normalizedVolumeGuidPath = 1;
            uint length = GetFinalPathNameByHandleW(handle, final, (uint)final.Capacity, normalizedVolumeGuidPath);
            if (length == 0 || length >= final.Capacity || !IsExpectedFile(expected, final.ToString(), attributes))
                throw new OperationCanceledException("Handle không khớp tệp gốc trên volume đã chọn.", cancel);

            return new FileStream(handle, FileAccess.Read, bufferSize: 65536, isAsync: true);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal static string SelectedPath(string volumeId, string name)
    {
        ValidateVolumeId(volumeId);
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith('.') || name.EndsWith(' ') ||
            name.IndexOfAny(['\\', '/', ':']) >= 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException("Chỉ cho chọn tên tệp trong thư mục gốc USB.");
        return volumeId + name;
    }

    internal static bool IsExpectedFile(string expected, string actual, FileAttributes attributes) =>
        (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 &&
        string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);

    static void ValidateVolumeId(string volumeId)
    {
        if (!volumeId.StartsWith(VolumePrefix, StringComparison.OrdinalIgnoreCase) ||
            !volumeId.EndsWith("}\\", StringComparison.Ordinal) ||
            !Guid.TryParseExact(volumeId.AsSpan(VolumePrefix.Length, volumeId.Length - VolumePrefix.Length - 2), "D", out _))
            throw new InvalidDataException("Thiếu định danh volume Windows đã xác minh.");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint capacity, uint flags);
}
