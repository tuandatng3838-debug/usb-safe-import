using Microsoft.Win32;
using UsbGuard.Core.Helper;
using Windows.Security.Credentials.UI;

namespace UsbGuard.Helper;

internal sealed class HelperForm : Form
{
    readonly HelperElevatedContext principal;
    readonly SqliteHelperJournalStore journal;
    readonly ComboBox targets = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Thiết bị được duyệt" };
    readonly ComboBox transactions = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Giao dịch" };
    readonly TextBox output = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    readonly Button apply = new() { Text = "Áp dụng chặn USB", AutoSize = true };
    readonly Button verify = new() { Text = "Xác minh giao dịch", AutoSize = true };
    readonly Button rollback = new() { Text = "Hoàn tác giao dịch", AutoSize = true };
    readonly HelperAuthorization authorization = new(TimeProvider.System);
    bool operationInProgress;

    public HelperForm(HelperElevatedContext principal, string[] approved, string requestedTarget, SqliteHelperJournalStore journal)
    {
        this.principal = principal;
        this.journal = journal;
        Text = "USB Guard Helper — Chính sách Windows";
        Width = 880;
        Height = 440;
        StartPosition = FormStartPosition.CenterScreen;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        buttons.Controls.AddRange([apply, verify, rollback]);
        Controls.Add(output);
        Controls.Add(buttons);
        Controls.Add(transactions);
        Controls.Add(new Label { Text = "Giao dịch đã ghi", Dock = DockStyle.Top, AutoSize = true });
        Controls.Add(targets);
        Controls.Add(new Label { Text = "Ổ USB lưu trữ được duyệt", Dock = DockStyle.Top, AutoSize = true });
        targets.Items.AddRange(approved);
        targets.SelectedIndex = Math.Max(0, Array.FindIndex(approved,
            x => string.Equals(x, requestedTarget, StringComparison.OrdinalIgnoreCase)));
        apply.Click += async (_, _) => await RunAsync(HelperOperation.Apply);
        verify.Click += async (_, _) => await RunAsync(HelperOperation.Verify);
        rollback.Click += async (_, _) => await RunAsync(HelperOperation.Rollback);
        Shown += (_, _) => RaiseForConsent();
        FormClosing += (_, args) =>
        {
            if (operationInProgress) args.Cancel = true;
        };
        RefreshTransactions();
        Write("Mỗi thao tác yêu cầu Windows Hello và mật khẩu Helper. Đóng tệp trên USB trước khi áp dụng. Helper yêu cầu Windows gỡ đúng devnode lưu trữ để policy có hiệu lực khi gắn lại.");
    }

    sealed record TransactionItem(HelperJournalEntry Entry)
    {
        public override string ToString() => $"{Entry.Id:D} · {Entry.Target} · {Entry.Steps[0].Progress}";
    }

    void RefreshTransactions(Guid? selected = null)
    {
        transactions.Items.Clear();
        foreach (var entry in journal.ListEntries())
            transactions.Items.Add(new TransactionItem(entry));
        transactions.SelectedIndex = transactions.Items.Count == 0 ? -1 : 0;
        if (selected is Guid id)
            for (int i = 0; i < transactions.Items.Count; i++)
                if (transactions.Items[i] is TransactionItem item && item.Entry.Id == id) transactions.SelectedIndex = i;
    }

    async Task RunAsync(HelperOperation operation)
    {
        operationInProgress = true;
        apply.Enabled = verify.Enabled = rollback.Enabled = false;
        try
        {
            var (baseline, _) = HelperConfiguration.Read();
            HelperJournalEntry? entry = (transactions.SelectedItem as TransactionItem)?.Entry;
            string? target = operation == HelperOperation.Apply ? targets.SelectedItem as string : entry?.Target;
            if (target is null || operation != HelperOperation.Apply && entry is null) return;
            var scope = new HelperScope(operation, target, baseline.Version,
                operation == HelperOperation.Apply ? null : entry!.Id);
            if (operation == HelperOperation.Apply &&
                !await Task.Run(() => HelperConfiguration.IsPresentStorageTarget(target)))
            {
                Write("Thiết bị không hiện diện hoặc thuộc nhóm cần bảo vệ.");
                return;
            }
            if (operation == HelperOperation.Apply &&
                MessageBox.Show(this, "Đóng mọi tệp đang mở trên USB này. Helper sẽ áp chính sách và yêu cầu Windows gỡ đúng thiết bị lưu trữ. Tiếp tục?",
                    "Xác nhận chặn USB", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            var issue = authorization.Begin(scope, principal, baseline);
            Program.Audit("challenge", new { scope, principal.InitiatorSid, principal.ElevatedSid, issue.Decision, issue.Nonce });
            if (issue.Nonce is not Guid nonce)
            {
                Write(issue.Decision.ToString());
                return;
            }

            string message = $"{operation}: {target}\nBaseline: {baseline.Version}\nNonce: {nonce}";
            Write(message);
            RaiseForConsent();
            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            var helloResult = UserConsentVerificationResult.DeviceNotPresent;
            string helloForeground = "unavailable";
            if (availability == UserConsentVerifierAvailability.Available)
            {
                using var foreground = new HelloPromptForeground(Handle);
                helloResult = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(Handle, message);
                helloForeground = foreground.Outcome;
            }
            bool hello = helloResult == UserConsentVerificationResult.Verified;
            bool password = hello && AskPassword();
            var current = WindowsPrincipalContext.StillMatches(principal)
                ? principal : principal with { AdministratorToken = false };
            var helloEvidence = new HelperFactorEvidence(HelperFactor.WindowsHello, hello, principal.ElevatedSid, principal.ElevatedSession, nonce);
            var passwordEvidence = new HelperFactorEvidence(HelperFactor.ApplicationPassword, password, principal.ElevatedSid, principal.ElevatedSession, nonce);
            var result = await Task.Run(() =>
            {
                var (currentBaseline, _) = HelperConfiguration.Read();
                if (!hello || !password || !current.AdministratorToken)
                {
                    var decision = authorization.Authorize(scope, current, currentBaseline, nonce, helloEvidence, passwordEvidence);
                    return new HelperRunResult(decision, HelperRunStatus.Denied);
                }
                HelperConfiguration.RequireLocalPolicyEnvironment();
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var policySection = new GroupPolicySection();
                // Recheck the disk following consent to avoid approving a stale attachment.
                if (operation == HelperOperation.Apply && !HelperConfiguration.IsPresentStorageTarget(target))
                    return new HelperRunResult(HelperDecision.ProtectedTarget, HelperRunStatus.Denied);
                var backend = new WindowsDevicePolicyBackend(root, WindowsDevicePolicyBackend.PolicyPath, WindowsDevicePolicyBackend.ReceiptPath);
                return new HelperTransactions(authorization, backend, journal).Execute(scope, current, currentBaseline, nonce,
                    helloEvidence, passwordEvidence);
            });
            string? activation = null;
            string observation;
            try
            {
                if ((operation == HelperOperation.Apply && result.Status == HelperRunStatus.Applied) ||
                    (operation == HelperOperation.Rollback && result.Status == HelperRunStatus.RolledBack))
                    activation = await PnpActivation.RefreshApprovedDiskAsync(target, operation);
                observation = await Task.Run(() => HelperConfiguration.ObservePnp(target));
            }
            catch (Exception error)
            {
                observation = "Kiểm tra PnP chưa hoàn tất: " + error.Message;
            }
            Program.Audit("result", new { scope, nonce, principal.ElevatedSid, availability, helloResult, helloForeground, password, result, activation, observation });
            Write($"{operation}: {result.Authorization}/{result.Status} · {result.TransactionId}\r\n{activation}\r\n{observation}");
            RefreshTransactions(result.TransactionId);
        }
        catch (Exception error)
        {
            Write("Helper dừng thao tác. " + error.Message + " Kiểm tra nhật ký trước khi thử lại.");
        }
        finally
        {
            operationInProgress = false;
            apply.Enabled = verify.Enabled = rollback.Enabled = true;
        }
    }

    bool AskPassword()
    {
        RaiseForConsent();
        using var dialog = new Form
        {
            Text = "Mật khẩu ứng dụng Helper", Width = 400, Height = 150,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, TopMost = true,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        };
        var input = new TextBox { Dock = DockStyle.Top, UseSystemPasswordChar = true, MaxLength = 256 };
        var confirm = new Button { Text = "Xác nhận", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom };
        dialog.Controls.Add(input);
        dialog.Controls.Add(confirm);
        dialog.AcceptButton = confirm;
        dialog.Shown += (_, _) =>
        {
            dialog.Activate();
            input.Focus();
        };
        return dialog.ShowDialog(this) == DialogResult.OK && HelperConfiguration.CheckPassword(input.Text);
    }

    void RaiseForConsent()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        TopMost = true;
        BringToFront();
        Activate();
        TopMost = false;
    }

    void Write(string message) => output.AppendText(message + Environment.NewLine);
}
