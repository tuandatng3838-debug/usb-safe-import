using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace UsbGuard.Core;

// This host accepts only a controlled lab fixture. A Job Object limits resources;
// the worker still runs as the caller and needs separate isolation before a pilot.
public static class LabPngWorkerHost
{
    public static async Task<byte[]> RunAsync(DemoFixture fixture, byte[] knownFixture, CancellationToken cancel)
    {
        fixture = DemoFixtureManifest.Get(fixture.Id);
        if (fixture.PixelHash is null || knownFixture.Length > LabPngSnapshot.MaxInputBytes ||
            !fixture.IsKnownInput(knownFixture)) throw new InvalidDataException();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var token = deadline.Token;
        token.ThrowIfCancellationRequested();
        using var job = CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid) throw new System.ComponentModel.Win32Exception();
        var limits = new ExtendedLimits();
        // Active process, process memory, kill on last job handle close.
        limits.Basic.Flags = 0x8 | 0x100 | 0x2000;
        limits.Basic.ActiveProcesses = 1;
        limits.ProcessMemory = (UIntPtr)(512u * 1024 * 1024);
        if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>()))
            throw new System.ComponentModel.Win32Exception();
        var config = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Worker", "UsbGuard.Worker.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        };
        config.ArgumentList.Add("--lab-png");
        config.ArgumentList.Add(fixture.Id.ToString());
        using var process = Process.Start(config) ?? throw new IOException("Cannot start worker.");
        try
        {
            // The fixed worker waits for stdin before parsing. Send bytes only after assignment.
            if (!AssignProcessToJobObject(job, process.SafeHandle)) throw new System.ComponentModel.Win32Exception();
            using var terminate = token.Register(() => Kill(process));
            using (var stdin = process.StandardInput.BaseStream)
                await stdin.WriteAsync(knownFixture.AsMemory(), token).ConfigureAwait(false);

            using var pixels = new MemoryStream(fixture.PixelByteCount);
            var buffer = new byte[4096];
            var stdout = process.StandardOutput.BaseStream;
            int count;
            while ((count = await stdout.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
            {
                if (pixels.Length + count > fixture.PixelByteCount) throw new InvalidDataException("Worker output exceeds quota.");
                pixels.Write(buffer, 0, count);
            }
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || pixels.Length != fixture.PixelByteCount)
                throw new InvalidDataException("Worker rejected lab PNG or returned incomplete pixels.");
            return pixels.ToArray();
        }
        finally { Kill(process); }
    }

    static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { } // Exited between check and termination.
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public UIntPtr MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcesses;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref ExtendedLimits info, int length);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
}
