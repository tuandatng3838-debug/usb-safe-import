using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using UsbGuard.Core.Helper;

namespace UsbGuard.Helper;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            if (!string.Equals(Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'),
                HelperConfiguration.InstallDirectory, StringComparison.OrdinalIgnoreCase) ||
                args is not [var pipeName] || !HelperIpc.ValidPipeName(pipeName))
                throw new IOException("Helper must be installed and opened from USB Guard.");

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous,
                TokenImpersonationLevel.Identification);
            Audit("startup", new { stage = "connecting", pid = Environment.ProcessId });
            pipe.ConnectAsync(timeout.Token).GetAwaiter().GetResult();
            Audit("startup", new { stage = "connected", pid = Environment.ProcessId });
            var principal = WindowsPrincipalContext.Read(pipe);
            string target = HelperIpc.ReadAsync(pipe, timeout.Token).GetAwaiter().GetResult();
            Audit("startup", new { stage = "request", principal.InitiatorSid, principal.ElevatedSid, target });
            if (!principal.AdministratorToken || principal.ElevatedSid != principal.InitiatorSid)
            {
                Audit("identityDenied", new { principal.InitiatorSid, principal.ElevatedSid, principal.AdministratorToken });
                HelperIpc.WriteAsync(pipe, "cross-account", timeout.Token).GetAwaiter().GetResult();
                MessageBox.Show("Helper từ chối nâng quyền khác tài khoản.", "USB Guard Helper");
                return;
            }
            var (baseline, targets) = HelperConfiguration.Read();
            if (target.Length != 0 && !baseline.Contains(target))
            {
                HelperIpc.WriteAsync(pipe, "denied", timeout.Token).GetAwaiter().GetResult();
                return;
            }
            using var journal = new SqliteHelperJournalStore(HelperConfiguration.JournalPath);
            using var form = new HelperForm(principal, targets, target, journal);
            HelperIpc.WriteAsync(pipe, "ready", timeout.Token).GetAwaiter().GetResult();
            Audit("startup", new { stage = "ready" });
            pipe.Dispose();
            Application.Run(form);
        }
        catch (Exception error)
        {
            MessageBox.Show("Không thể mở Helper: " + error.Message, "USB Guard Helper");
        }
    }

    internal static void Audit(string kind, object details)
    {
        string line = JsonSerializer.Serialize(new { utc = DateTimeOffset.UtcNow, kind, details });
        File.AppendAllText(HelperConfiguration.AuditPath, line + Environment.NewLine);
    }
}
