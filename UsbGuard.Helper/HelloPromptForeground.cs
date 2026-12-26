using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Timer = System.Windows.Forms.Timer;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace UsbGuard.Helper;

// Older Windows builds may create the consent broker as an unowned top-level
// window even when the owner HWND was supplied to UserConsentVerifierInterop.
internal sealed class HelloPromptForeground : IDisposable
{
    readonly IntPtr owner;
    readonly int session = Process.GetCurrentProcess().SessionId;
    readonly HashSet<IntPtr> existing;
    readonly Timer timer = new() { Interval = 150 };
    readonly Stopwatch elapsed = Stopwatch.StartNew();
    public string Outcome { get; private set; } = "not-observed";

    public HelloPromptForeground(IntPtr owner)
    {
        this.owner = owner;
        existing = CredentialWindows().ToHashSet();
        timer.Tick += RaiseNewPrompt;
        timer.Start();
    }

    void RaiseNewPrompt(object? sender, EventArgs args)
    {
        if (elapsed.Elapsed > TimeSpan.FromSeconds(10))
        {
            timer.Stop();
            return;
        }

        IntPtr foreground = GetForegroundWindow();
        IntPtr[] candidates = CredentialWindows().Where(window => !existing.Contains(window)).ToArray();
        if (candidates.Length != 1) return;
        IntPtr prompt = candidates[0];
        if (foreground == prompt)
        {
            if (Outcome != "raised") Outcome = "already-foreground";
            timer.Stop();
            return;
        }
        // Respect focus changes made by the user after starting consent.
        if (foreground != owner) return;
        Outcome = "attempted";
        BringWindowToTop(prompt);
        SetForegroundWindow(prompt);
        if (GetForegroundWindow() == prompt)
        {
            Outcome = "raised";
            timer.Stop();
        }
    }

    IEnumerable<IntPtr> CredentialWindows()
    {
        var windows = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window)) return true;
            var className = new StringBuilder(128);
            if (GetClassName(window, className, className.Capacity) == 0 ||
                className.ToString() != "Credential Dialog Xaml Host")
                return true;

            GetWindowThreadProcessId(window, out uint pid);
            try
            {
                using var process = Process.GetProcessById((int)pid);
                if (process.SessionId == session && string.Equals(process.MainModule?.FileName,
                    Path.Combine(Environment.SystemDirectory, "CredentialUIBroker.exe"), StringComparison.OrdinalIgnoreCase))
                    windows.Add(window);
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
            {
                // A broker may disappear as the window is enumerated.
            }
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    public void Dispose() => timer.Dispose();

    delegate bool EnumWindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool EnumWindows(EnumWindowCallback callback, IntPtr data);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool BringWindowToTop(IntPtr window);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetForegroundWindow(IntPtr window);
}
