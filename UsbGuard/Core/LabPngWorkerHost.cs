using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsbGuard.Core;

// Only pinned lab fixtures reach the no-capability AppContainer. The host owns staging and publication.
public static class LabPngWorkerHost
{
    internal const string IsolationProbeArgument = "--lab-isolation-probe";

    public static async Task<byte[]> RunAsync(DemoFixture fixture, byte[] knownFixture, CancellationToken cancel)
    {
        fixture = DemoFixtureManifest.Get(fixture.Id);
        int limit = DemoFixtures.InputLimit(fixture);
        if (!fixture.CanSanitize || knownFixture.Length > limit ||
            !fixture.IsKnownInput(knownFixture)) throw new InvalidDataException();
        cancel.ThrowIfCancellationRequested();
        using var scope = new WorkerAppContainer(probe: false);
        var (arguments, outputLength) = fixture.Id switch
        {
            DemoFixtureId.RasterPdf => ("--lab-pdf", DemoFixtureManifest.PdfPayloadLength),
            DemoFixtureId.PlainDocx => ("--lab-docx", DemoOfficePackage.MaxPayload),
            DemoFixtureId.ValuesXlsx => ("--lab-xlsx", DemoOfficePackage.MaxPayload),
            DemoFixtureId.TextPptx => ("--lab-pptx", DemoOfficePackage.MaxPayload),
            _ => ($"--lab-png {fixture.Id}", fixture.PixelByteCount)
        };
        byte[] pixels = await RunInContainerAsync(scope, arguments, knownFixture, outputLength, cancel).ConfigureAwait(false);
        if (!fixture.IsOffice && pixels.Length != outputLength) throw new InvalidDataException("Worker returned incomplete pixels.");
        return pixels;
    }

    internal static async Task<string> RunIsolationProbeAsync(WorkerAppContainer scope, ushort loopbackPort,
        CancellationToken cancel)
    {
        if (loopbackPort == 0) throw new ArgumentOutOfRangeException(nameof(loopbackPort));
        string port = loopbackPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        byte[] report = await RunInContainerAsync(scope, $"{IsolationProbeArgument} {port}", [], 512,
            cancel).ConfigureAwait(false);
        scope.VerifyHostCanReadSentinel();
        return Encoding.ASCII.GetString(report).TrimEnd('\r', '\n');
    }

    static async Task<byte[]> RunInContainerAsync(WorkerAppContainer scope, string arguments, byte[] source,
        int outputLimit, CancellationToken cancel)
    {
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
        using var input = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
        using var output = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        token.ThrowIfCancellationRequested();
        using var process = scope.Start(arguments, input, output, attached =>
        {
            if (!AssignProcessToJobObject(job, attached)) throw new System.ComponentModel.Win32Exception();
        });
        try
        {
            using var terminate = token.Register(() => WorkerAppContainer.Stop(process));
            await input.WriteAsync(source.AsMemory(), token).ConfigureAwait(false);
            input.Close();

            using var pixels = new MemoryStream(outputLimit);
            var buffer = new byte[4096];
            int count;
            while ((count = await output.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
            {
                if (pixels.Length + count > outputLimit) throw new InvalidDataException("Worker output exceeds quota.");
                pixels.Write(buffer, 0, count);
            }
            uint exit = await Task.Run(() => WorkerAppContainer.WaitForExit(process), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if ((arguments is "--lab-docx" or "--lab-xlsx" or "--lab-pptx") && exit is >= (uint)OfficeFailure.Invalid and <= (uint)OfficeFailure.Unsupported)
                throw new OfficeFormatException((OfficeFailure)exit);
            if (exit != 0) throw new InvalidDataException($"AppContainer Worker exited with 0x{exit:X8}.");
            return pixels.ToArray();
        }
        finally { WorkerAppContainer.Stop(process); }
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
