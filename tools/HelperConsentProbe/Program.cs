using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text.Json;
using UsbGuard.Core.Helper;
using Windows.Security.Credentials.UI;

namespace HelperConsentProbe;

// Lab executable. Windows policy is read-only; the optional transaction uses a simulated backend.
internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new ProbeForm());
    }
}

internal sealed class ProbeForm : Form
{
    readonly TextBox output = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
    readonly Button check = new() { Text = "Check Windows Hello", Dock = DockStyle.Top };
    readonly Button elevate = new() { Text = "Request UAC", Dock = DockStyle.Top };
    readonly Button transaction = new() { Text = "Test two factors (simulated policy)", Dock = DockStyle.Top };
    readonly string runId = Guid.NewGuid().ToString("N");
    const string LabTarget = @"USB\VID_0000&PID_0000\PROBE";

    public ProbeForm()
    {
        Text = "USB Guard Helper Consent Probe (read only)";
        Width = 680;
        Height = 420;
        Controls.Add(output);
        Controls.Add(check);
        Controls.Add(elevate);
        Controls.Add(transaction);
        check.Click += async (_, _) => await CheckAsync();
        elevate.Click += (_, _) => Elevate();
        transaction.Click += async (_, _) => await TestTransactionAsync();
        Shown += (_, _) => RecordIdentity();
    }

    static HelperElevatedContext ReadPrincipal()
    {
        using var identity = WindowsIdentity.GetCurrent();
        bool administrator = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        int session = Process.GetCurrentProcess().SessionId;
        return new(SessionSid(session) ?? "", identity.User?.Value ?? "", administrator, Guid.NewGuid());
    }

    void RecordIdentity()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = ReadPrincipal();
        int session = Process.GetCurrentProcess().SessionId;
        string processSid = principal.ElevatedSid;
        string sessionSid = principal.InitiatorSid;
        bool administrator = principal.AdministratorToken;
        var baseline = new HelperBaseline("probe-v1", [LabTarget], []);
        var gate = new HelperAuthorization(TimeProvider.System);
        var scope = new HelperScope(HelperOperation.Apply, LabTarget, baseline.Version);
        var issue = gate.Begin(scope, principal, baseline);
        Record("identity", new { identity.Name, processSid, sessionSid, administrator, session, build = Environment.OSVersion.Version.ToString(), decision = issue.Decision.ToString() });
        if (issue.Nonce is Guid nonce)
        {
            var decision = gate.Authorize(scope, principal, baseline, nonce, null, null);
            Record("missingFactors", new { decision = decision.ToString(), writes = 0 });
        }
    }

    async Task CheckAsync()
    {
        check.Enabled = false;
        try
        {
            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            Record("availability", new { result = availability.ToString() });
            if (availability != UserConsentVerifierAvailability.Available)
                return;
            // Use the desktop interop API so the native prompt belongs to this exact window.
            var result = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(Handle,
                "USB Guard lab: verify consent for read-only Helper probe");
            Record("hello", new { result = result.ToString(), writes = 0 });
        }
        catch (Exception error)
        {
            Record("helloError", new { type = error.GetType().Name, hresult = $"0x{error.HResult:X8}", writes = 0 });
        }
        finally { check.Enabled = true; }
    }

    async Task TestTransactionAsync()
    {
        transaction.Enabled = check.Enabled = elevate.Enabled = false;
        try
        {
            var principal = ReadPrincipal();
            var plan = new HelperPolicyPlan(LabTarget, "probe-v2", [new HelperMutation("LabOnly", new("deny"))]);
            var baseline = new HelperBaseline(plan.BaselineVersion, [LabTarget], [], [plan]);
            var scope = new HelperScope(HelperOperation.Apply, LabTarget, baseline.Version);
            var authorization = new HelperAuthorization(TimeProvider.System);
            var issue = authorization.Begin(scope, principal, baseline);
            Record("transactionChallenge", new { decision = issue.Decision.ToString(), scope.Target, scope.BaselineVersion, principal.ElevatedSid, principal.InitiatorSid, issue.Nonce });
            if (issue.Nonce is not Guid nonce) return;

            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            UserConsentVerificationResult? helloResult = availability == UserConsentVerifierAvailability.Available
                ? await UserConsentVerifierInterop.RequestVerificationForWindowAsync(Handle,
                    $"USB Guard lab: simulate Apply to {scope.Target}; baseline {scope.BaselineVersion}")
                : null;
            // For the lab, the token and active session SID were observed directly.
            // Cross-account consent cannot enter the challenge path.
            bool helloVerified = helloResult == UserConsentVerificationResult.Verified;
            bool passwordVerified = helloVerified && CheckLabPassword();
            var currentPrincipal = ReadPrincipal() with { ElevatedSession = principal.ElevatedSession };
            var hello = new HelperFactorEvidence(HelperFactor.WindowsHello, helloVerified, principal.ElevatedSid, principal.ElevatedSession, nonce);
            var password = new HelperFactorEvidence(HelperFactor.ApplicationPassword, passwordVerified, principal.ElevatedSid, principal.ElevatedSession, nonce);
            var backend = new ProbeBackend();
            using var journal = new SqliteHelperJournalStore(Path.Combine(AppContext.BaseDirectory, "lab-journal.sqlite"));
            var transactions = new HelperTransactions(authorization, backend, journal);
            var result = transactions.Execute(scope, currentPrincipal, baseline, nonce, hello, password);
            var replay = transactions.Execute(scope, currentPrincipal, baseline, nonce, hello, password);
            Record("transactionResult", new { availability = availability.ToString(), hello = helloResult?.ToString(), passwordVerified,
                decision = result.Authorization.ToString(), status = result.Status.ToString(), result.TransactionId,
                simulatedWrites = backend.Writes, replay = replay.Authorization.ToString(), windowsWrites = 0 });
        }
        catch (Exception error)
        {
            Record("transactionError", new { type = error.GetType().Name, hresult = $"0x{error.HResult:X8}", windowsWrites = 0 });
        }
        finally { transaction.Enabled = check.Enabled = elevate.Enabled = true; }
    }

    bool CheckLabPassword()
    {
        string[] parts = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "lab-password.verifier")).Trim().Split(':');
        if (parts is not [var saltText, var hashText]) return false;
        byte[] salt = Convert.FromBase64String(saltText);
        byte[] expected = Convert.FromBase64String(hashText);
        if (salt.Length != 16 || expected.Length != 32) return false;

        using var dialog = new Form { Text = "Lab application password", Width = 400, Height = 150, StartPosition = FormStartPosition.CenterParent };
        var password = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Top };
        var accept = new Button { Text = "Confirm", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom };
        dialog.Controls.Add(password);
        dialog.Controls.Add(accept);
        dialog.AcceptButton = accept;
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password.Text, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    sealed class ProbeBackend : IHelperPolicyBackend
    {
        HelperBackendEntry current = new(HelperPolicyValue.Absent, 0, null);
        public int Writes { get; private set; }
        public HelperBackendEntry Read(HelperPolicyAddress address) => current;

        public bool TryWrite(HelperPolicyAddress address, HelperBackendEntry expected, HelperPolicyValue value,
            Guid receipt, out HelperBackendEntry? written)
        {
            written = null;
            if (current != expected) return false;
            current = written = new(value, current.Revision + 1, receipt);
            Writes++;
            return true;
        }
    }
    void Elevate()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Record("uac", new { result = "Started", writes = 0 });
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            Record("uac", new { result = "Failed", error.NativeErrorCode, writes = 0 });
        }
    }

    void Record(string kind, object data)
    {
        string line = JsonSerializer.Serialize(new { runId, utc = DateTimeOffset.UtcNow, kind, data });
        output.AppendText(line + Environment.NewLine);
        using var current = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(current).IsInRole(WindowsBuiltInRole.Administrator);
        string directory = elevated ? AppContext.BaseDirectory : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string path = Path.Combine(directory,
            "UsbGuard-HelperConsentProbe-" + runId + ".jsonl");
        File.AppendAllText(path, line + Environment.NewLine);
    }

    static string? SessionSid(int session)
    {
        string? user = Query(session, 5);
        string? domain = Query(session, 7);
        if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(domain))
            return null;
        try { return ((SecurityIdentifier)new NTAccount(domain, user).Translate(typeof(SecurityIdentifier))).Value; }
        catch (IdentityNotMappedException) { return null; }
    }

    static string? Query(int session, int information)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, session, information, out IntPtr buffer, out _))
            return null;
        try { return Marshal.PtrToStringUni(buffer); }
        finally { WTSFreeMemory(buffer); }
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool WTSQuerySessionInformation(IntPtr server, int session, int information, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")]
    static extern void WTSFreeMemory(IntPtr buffer);
}
