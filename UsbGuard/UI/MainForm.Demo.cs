using System.Data;
using UsbGuard.Core;

namespace UsbGuard.UI;

public partial class MainForm
{
    enum DemoStep { Device, Files, Results }

    static readonly Color DemoTeal = Color.FromArgb(0, 98, 87);
    static readonly Color DemoWarning = Color.FromArgb(153, 83, 0);
    static readonly DemoFixtureId[] SimulatedFixtures =
        [DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare, DemoFixtureId.TextFake, DemoFixtureId.RasterPdf,
            DemoFixtureId.PlainDocx, DemoFixtureId.ValuesXlsx, DemoFixtureId.TextPptx];
    static readonly DeviceSnapshot SimulatedVolume = new(Guid.Empty, "SIMULATED-USB", null, null, null,
        @"simulation:\", true, "embedded-fixtures");
    readonly Panel _demoStart = new() { Dock = DockStyle.Fill };
    readonly Panel _demoChoose = new() { Dock = DockStyle.Fill };
    readonly Panel _demoShow = new() { Dock = DockStyle.Fill };
    readonly Label _demoHeading = new() { AutoSize = true };
    readonly Label _demoSource = new() { AutoSize = true };
    readonly Label _demoStatus = new() { AutoSize = true, Dock = DockStyle.Bottom, AccessibleName = "Trạng thái lượt nhập" };
    readonly Label[] _demoSteps = [new() { AutoSize = true }, new() { AutoSize = true }, new() { AutoSize = true }];
    readonly Button _demoUse = new() { Text = "Chỉ dùng lần này", AutoSize = true };
    readonly Button _demoAttach = new() { Text = "Cắm USB mô phỏng", AutoSize = true };
    readonly Button _demoDetach = new() { Text = "Mô phỏng rút USB", AutoSize = true };
    readonly Button _demoResume = new() { Text = "Xem kết quả gần nhất", AutoSize = true };
    readonly Button _demoCheck = new() { Text = "Kiểm tra tệp", AutoSize = true };
    readonly Button _demoCancelButton = new() { Text = "Hủy", AutoSize = true };
    readonly Button _demoOpen = new() { Text = "Mở 0 tệp", AutoSize = true };
    readonly EnvironmentReport _environment = EnvironmentCheck.Evaluate(WindowsEnvironmentProbe.Capture());
    readonly Button _demoCloseLease = new() { Text = "Xác nhận Sandbox đã đóng", AutoSize = true };
    readonly Button _demoChooseAgain = new() { Text = "Chọn tệp khác", AutoSize = true };
    readonly CheckedListBox _demoFiles = new() { Dock = DockStyle.Fill, CheckOnClick = true, AccessibleName = "Tệp có thể chọn" };
    readonly FlowLayoutPanel _demoResults = new()
    {
        Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false
    };
    readonly AttachmentSessions _simulationSessions = new();
    readonly Label _simulationDevice = new() { Dock = DockStyle.Top, AutoSize = true };
    DeviceSnapshot? _simulationAttachment;
    DemoStep _demoStep;
    DemoRepository? _demoStore;
    DemoRun? _demoRun;
    Guid? _demoLease;
    CancellationTokenSource? _demoOperation;
    CancellationTokenSource? _demoSandboxCheck;
    bool _closingDemo;
    string _demoStartError = "";

    TabPage BuildDemoTab()
    {
        try
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Path.IsPathFullyQualified(profile))
                throw new IOException("Không tìm thấy thư mục hồ sơ người dùng.");
            _demoStore = new DemoRepository(Path.Combine(AppPaths.Root, "Demo"),
                Path.Combine(AppPaths.Root, "usbguard.db"), Path.Combine(profile, "UsbSafeImportViews"));
            _demoRun = _demoStore.Latest();
            _demoLease = _demoStore.ActiveLeaseId();
        }
        catch (Exception ex)
        {
            _demoStore?.Dispose();
            _demoStore = null;
            _demoStartError = "Không thể tải phiên demo. Đóng bản USB Guard khác nếu đang chạy rồi thử mở lại.";
            Log("Không tải được dữ liệu demo. " + ex.Message);
        }

        _demoHeading.Font = new Font(Font.FontFamily, 18f, FontStyle.Bold);
        _demoHeading.Margin = new Padding(0, 2, 0, 12);
        _demoSource.Margin = new Padding(0, 10, 0, 0);
        _demoDrives.Items.Add(SimulatedDeviceOption);
        _demoDrives.SelectedIndex = 0;
        _demoStart.Controls.AddRange([_simulationDevice, _demoDrives, DemoButtons(_demoUse, _demoAttach, _demoRemember, _demoResume)]);
        _demoChoose.Controls.Add(_demoFiles);
        _demoChoose.Controls.Add(DemoButtons(_demoCheck, _demoCancelButton, _demoDetach));

        _demoShow.Controls.Add(_demoResults);
        _demoShow.Controls.Add(new Label
        {
            Text = "Tệp sẽ mở trong cửa sổ riêng.", Dock = DockStyle.Bottom, Height = 24
        });
        _demoShow.Controls.Add(DemoButtons(_demoOpen, _demoChooseAgain, _demoCloseLease));
        foreach (Button button in new[] { _demoUse, _demoAttach, _demoCheck, _demoOpen })
        {
            if (SystemInformation.HighContrast) continue;
            button.BackColor = DemoTeal;
            button.ForeColor = Color.White;
            button.FlatStyle = FlatStyle.Flat;
            button.Padding = new Padding(8, 3, 8, 3);
        }

        _demoDrives.SelectedIndexChanged += (_, _) =>
        {
            if (!_refreshingDemoDevices) UpdateDemoButtons();
        };
        _demoUse.Click += async (_, _) => await BeginDemoSelectionAsync(remember: false);
        _demoRemember.Click += async (_, _) => await BeginDemoSelectionAsync(remember: true);
        _demoAttach.Click += (_, _) => SetSimulatedAttachment(true);
        _demoDetach.Click += (_, _) => SetSimulatedAttachment(false);
        _demoResume.Click += (_, _) => ShowDemoStep(DemoStep.Results);
        _demoFiles.ItemCheck += (_, _) => BeginInvoke((Action)UpdateDemoButtons);
        _demoCheck.Click += async (_, _) => await CheckDemoAsync();
        _demoCancelButton.Click += (_, _) =>
        {
            if (_demoOperation is { } operation) operation.Cancel();
            else ReturnToDemoDevice();
        };
        _demoChooseAgain.Click += (_, _) => ReturnToDemoDevice();
        _demoOpen.Click += async (_, _) => await OpenDemoResultsAsync();
        _demoCloseLease.Click += async (_, _) => await ConfirmDemoClosedAsync();

        var steps = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Top };
        steps.Controls.AddRange(_demoSteps);
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 3 };
        header.Controls.Add(steps, 0, 0);
        header.Controls.Add(_demoSource, 0, 1);
        header.Controls.Add(_demoHeading, 0, 2);
        var body = new Panel { Dock = DockStyle.Fill, TabIndex = 0 };
        body.Controls.AddRange([_demoStart, _demoChoose, _demoShow]);
        var tab = new TabPage("Nhập tệp an toàn") { Padding = new Padding(24, 16, 24, 12) };
        tab.Controls.AddRange([body, header, _demoStatus]);
        SetSimulatedAttachment(true);
        return tab;
    }

    void SetSimulatedAttachment(bool attached)
    {
        _simulationSessions.Invalidate(SimulatedVolume.VolumeRoot);
        _simulationAttachment = _simulationSessions.Refresh(attached ? [SimulatedVolume] : []).SingleOrDefault();
        if (!attached) _demoOperation?.Cancel();
        ShowDemoStep(DemoStep.Device);
    }

    void ReturnToDemoDevice()
    {
        if (_simulationAttachment is { } drive) _simulationSessions.ConsumeAllowance(drive.SessionId);
        if (_demoWindowsAttachment is { } windows) _sessions.ConsumeAllowance(windows.SessionId);
        _demoWindowsAttachment = null;
        _demoWindowsName = null;
        CloseServiceSelection();
        ShowDemoStep(DemoStep.Device);
    }

    static FlowLayoutPanel DemoButtons(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        row.Controls.AddRange(controls);
        return row;
    }

    void ShowDemoStep(DemoStep step)
    {
        _demoStep = step;
        _demoStart.Visible = step == DemoStep.Device;
        _demoChoose.Visible = step == DemoStep.Files;
        _demoShow.Visible = step == DemoStep.Results;
        _demoHeading.Text = step switch
        {
            DemoStep.Device => "Chọn ổ USB",
            DemoStep.Files => "Chọn tệp cần kiểm tra",
            _ => "Tệp nào có thể mở?"
        };
        _demoSource.Text = step == DemoStep.Results ? _demoRun?.Origin?.Label ?? "Lịch sử cũ"
            : step == DemoStep.Files && _demoWindowsName is { } name ? $"Ổ USB đang dùng: {name}" : "USB mô phỏng";
        string[] steps = ["1 Chọn ổ USB", "2 Chọn tệp", "3 Kiểm tra và mở"];
        for (int i = 0; i < steps.Length; i++)
        {
            bool active = i == (int)step;
            var label = _demoSteps[i];
            label.Padding = new Padding(8, 5, 8, 5);
            label.Text = i < (int)step ? "✓ " + steps[i] : steps[i];
            label.BackColor = active && !SystemInformation.HighContrast ? DemoTeal : SystemColors.Control;
            label.ForeColor = active && !SystemInformation.HighContrast ? Color.White : SystemColors.ControlText;
        }
        _demoStatus.Text = step switch
        {
            DemoStep.Device => _demoStartError,
            DemoStep.Results when _demoLease is not null =>
                "Đóng Windows Sandbox và xác nhận đã đóng trước khi yêu cầu mở lần nữa.",
            _ => ""
        };
        if (step == DemoStep.Results) RenderDemoResults();
        UpdateDemoButtons();
        if (Visible)
        {
            if (step == DemoStep.Files) _demoFiles.Select();
            else if (step == DemoStep.Results && _demoOpen.Enabled) _demoOpen.Select();
            else if (step == DemoStep.Device) _demoDrives.Select();
        }
    }

    void RenderDemoResults()
    {
        while (_demoResults.Controls.Count != 0) _demoResults.Controls[0].Dispose();
        if (_demoRun is null) return;
        foreach (var item in _demoRun.Results)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Padding = new Padding(4, 8, 4, 8), Margin = new Padding(0, 0, 0, 4)
            };
            int engineDetails = item.Reason.LastIndexOf(" [", StringComparison.Ordinal);
            row.Controls.Add(new Label { Text = item.Name, AutoSize = true });
            row.Controls.Add(new Label
            {
                Text = item.CanOpen ? "✓ Có thể mở" : "! Không thể mở", AutoSize = true,
                ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : item.CanOpen ? DemoTeal : DemoWarning
            });
            row.Controls.Add(new Label { Text = engineDetails < 0 ? item.Reason : item.Reason[..engineDetails], AutoSize = true });
            _demoResults.Controls.Add(row);
        }
    }

    void UpdateDemoButtons()
    {
        int count = _demoRun?.Results.Count(item => item.CanOpen) ?? 0;
        bool ready = _demoStore is not null && _demoOperation is null && _demoSandboxCheck is null;
        var windows = SelectedWindowsDemoDevice;
        bool service = ServiceDeviceSelected;
        bool simulation = windows is null && !service;
        bool readable = windows is not null && _deviceSource.CanObserveVolumeChanges && _sessions.IsReadable(windows.Device.SessionId);
        var decision = windows is null ? null : GetDeviceDecision(windows.Device);
        if (_demoStep == DemoStep.Device)
            _demoSource.Text = service ? "USB qua dịch vụ" : simulation ? "USB mô phỏng" : "USB Windows";
        _simulationDevice.Text = service ? "Dịch vụ kiểm tra và chỉ trả đầu ra đã được duyệt." : simulation
            ? _simulationAttachment is null ? "USB mô phỏng đã rút. Cắm lại để bắt đầu phiên mới."
                : "Bộ mẫu demo · USB lạ\nỨng dụng chưa cho nhập. Chọn Chỉ dùng lần này để tiếp tục."
            : !_deviceSource.CanObserveVolumeChanges
                ? $"{WindowsStatusText(windows!)}\nKhông theo dõi được cắm/rút USB. Khởi động lại ứng dụng để thử lại."
                : $"{WindowsStatusText(windows!)}\n{AppDecisionText(decision!)}";
        _demoDrives.Enabled = ready;
        _demoUse.Text = service || decision?.Action == ImportAction.Allow ? "Chọn tệp" : "Chỉ dùng lần này";
        _demoUse.Visible = !simulation || _simulationAttachment is not null;
        _demoUse.Enabled = ready && (service ? ImportServiceClient.IsRunning : simulation ? _simulationAttachment is not null : readable);
        _demoAttach.Visible = simulation && _simulationAttachment is null;
        _demoAttach.Enabled = ready;
        _demoRemember.Visible = readable && windows?.Device.IdentityKey is not null && decision?.Reason != DecisionReason.Remembered;
        _demoRemember.Enabled = ready;
        _demoDetach.Visible = _demoWindowsAttachment is null && _demoService is null;
        _demoResume.Enabled = ready && _demoRun is not null;
        _demoFiles.Enabled = ready;
        _demoCheck.Enabled = ready && _demoFiles.CheckedIndices.Count > 0;
        _demoCancelButton.Enabled = !_closingDemo;
        _demoOpen.Text = _environment.SandboxReady ? $"Mở {count} tệp" : "Không mở được: thiếu Windows Sandbox";
        _demoOpen.Enabled = _environment.SandboxReady && ready && count > 0 && _demoLease is null;
        _demoCloseLease.Visible = _demoLease is not null;
        _demoCloseLease.Enabled = ready;
        _demoChooseAgain.Enabled = ready;
    }

    async Task CheckDemoAsync()
    {
        if (_demoStore is null || _demoStep != DemoStep.Files || _demoOperation is not null || _demoSandboxCheck is not null) return;
        var selection = _demoFiles.CheckedIndices.Cast<int>().Select(index => _demoFileNames[index]).ToArray();
        if (selection.Length == 0) return;
        var windows = _demoWindowsAttachment;
        using var stop = new CancellationTokenSource();
        _demoOperation = stop;
        _demoStatus.Text = "Đang kiểm tra tệp…";
        UpdateDemoButtons();
        try
        {
            var vt = _db.GetVirusTotalSettings();
            var import = new DemoImport(_demoStore, LabPngWorkerHost.RunAsync, VirusTotalLookup.FromSettings(vt.Mode, vt.ApiKey),
                new FixtureScanEngine(), new DefenderScanEngine());
            DemoRun run;
            if (_demoService is { } service)
            {
                var ids = _demoFiles.CheckedIndices.Cast<int>().Select(index => _demoServiceFiles[index].Id).ToArray();
                stop.CancelAfter(TimeSpan.FromMinutes(2));
                var response = await service.ImportAsync(ids, stop.Token);
                await Task.Run(() => _demoStore.AcceptApprovedServiceRun(response, stop.Token));
                run = response.Run;
                CloseServiceSelection();
            }
            else if (windows is { VolumeRoot: string root, VolumeId: string volumeId })
            {
                var revision = _sessions.VolumeRevision(root);
                if (await RevalidateVolumeAsync(windows) is null ||
                    revision != _sessions.VolumeRevision(root) ||
                    _sessions.BeginImport(windows.SessionId, _deviceTrust.IsRemembered(windows),
                        _deviceSource.CanObserveVolumeChanges) is not { } decision)
                    throw new OperationCanceledException();

                UpdateApprovalLabels();
                bool SameAttachment() => IsWindowsAttachmentCurrent(windows, revision);
                var origin = new DemoOrigin(Simulated: false, windows.SessionId, decision);
                run = await Task.Run(() => import.RunUsbPngAsync(selection,
                    (name, token) => UsbRootFiles.ReadAsync(volumeId, name, SameAttachment, token),
                    SameAttachment, origin, stop.Token));
            }
            else
            {
                if (_simulationAttachment is not { } drive ||
                    _simulationSessions.BeginImport(drive.SessionId, remembered: false) is not { } decision)
                    throw new OperationCanceledException();

                var origin = new DemoOrigin(Simulated: true, drive.SessionId, decision);
                var fixtures = SimulatedFixtures.Where(id => selection.Contains(DemoFixtures.Get(id).Name, StringComparer.Ordinal));
                run = await Task.Run(() => import.RunSimulatedAsync(fixtures, origin,
                    () => Volatile.Read(ref _simulationAttachment)?.SessionId == drive.SessionId, stop.Token));
            }
            if (_demoStep != DemoStep.Files || stop.IsCancellationRequested) return;
            _demoRun = run;
            _demoWindowsAttachment = null;
            _demoWindowsName = null;
            ShowDemoStep(DemoStep.Results);
        }
        catch (OperationCanceledException)
        {
            ReturnToDemoDevice();
            _demoStatus.Text = windows is not null
                ? "Đã hủy lượt kiểm tra USB. Chọn lại ổ để thử lại."
                : _simulationAttachment is null
                ? "Đã hủy lượt kiểm tra vì USB mô phỏng đã rút."
                : "Đã hủy lượt kiểm tra. Chọn lại USB để thử lại.";
        }
        catch (Exception ex)
        {
            ReturnToDemoDevice();
            _demoStatus.Text = "Không lưu được kết quả kiểm tra. Chọn lại USB để thử lại.";
            Log("Lỗi kiểm tra demo. " + ex.Message);
        }
        finally
        {
            _demoOperation = null;
            if (_closingDemo) Close();
            else
            {
                UpdateDemoButtons();
                if (_demoStep == DemoStep.Results && _demoOpen.Enabled) _demoOpen.Select();
                if (_demoStep == DemoStep.Device) _demoDrives.Select();
            }
        }
    }

    async Task OpenDemoResultsAsync()
    {
        if (!_environment.SandboxReady || _demoStore is null || _demoRun is null || _demoLease is not null ||
            _demoOperation is not null || _demoSandboxCheck is not null) return;
        using var stop = new CancellationTokenSource();
        _demoSandboxCheck = stop;
        _demoStatus.Text = "Đang kiểm tra phiên Windows Sandbox…";
        UpdateDemoButtons();
        try
        {
            var initialState = await SandboxSessionProbe.CheckAsync();
            stop.Token.ThrowIfCancellationRequested();
            if (initialState != SandboxSessionState.NoRunning)
            {
                _demoStatus.Text = WaitingForSandbox(initialState);
                return;
            }
            var lease = _demoStore.PrepareView(_demoRun);
            _demoLease = lease.Id;
            try
            {
                var state = await SandboxLauncher.LaunchWhenIdleAsync(lease, stop.Token);
                if (state != SandboxSessionState.NoRunning)
                {
                    _demoStatus.Text = WaitingForSandbox(state) + " Thư mục phiên xem được giữ lại.";
                    return;
                }
            }
            catch
            {
                _demoStore.RecordLaunchFailed(lease.Id);
                _demoLease = null;
                throw;
            }
            _demoStore.RecordLaunchRequested(lease.Id);
            _demoStatus.Text = "Đã yêu cầu mở trong Windows Sandbox. Đóng phiên xem khi hoàn tất.";
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_demoLease is null)
            {
                try
                {
                    _demoRun = _demoStore.Reload(_demoRun.Id);
                    RenderDemoResults();
                }
                catch (Exception reloadError)
                {
                    Log("Không tải lại được kết quả đã lưu. " + reloadError.Message);
                }
                _demoStatus.Text = "Chưa gửi được yêu cầu mở. Kiểm tra Windows Sandbox rồi thử lại.";
            }
            else
            {
                _demoStatus.Text = "Chưa xác nhận được trạng thái Windows Sandbox. Phiên xem được giữ lại.";
            }
            Log("Windows Sandbox. " + ex.Message);
        }
        finally
        {
            FinishSandboxCheck();
        }
    }

    async Task ConfirmDemoClosedAsync()
    {
        if (_demoStore is null || _demoLease is not Guid lease || _demoOperation is not null || _demoSandboxCheck is not null)
            return;
        using var stop = new CancellationTokenSource();
        _demoSandboxCheck = stop;
        _demoStatus.Text = "Đang kiểm tra phiên Windows Sandbox…";
        UpdateDemoButtons();
        try
        {
            var state = await SandboxSessionProbe.CheckAsync();
            stop.Token.ThrowIfCancellationRequested();
            if (state != SandboxSessionState.NoRunning)
            {
                _demoStatus.Text = WaitingForSandbox(state);
                return;
            }
            if (!_demoStore.TryConfirmViewClosed(lease, state, DateTimeOffset.UtcNow))
            {
                _demoStatus.Text = "Chưa xác nhận được phiên xem đã đóng. Chờ một lát rồi thử lại.";
                return;
            }
            _demoLease = null;
            _demoStatus.Text = "Đã xác nhận đóng phiên xem.";
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _demoStatus.Text = "Chưa xác nhận được phiên xem đã đóng.";
            Log("Lỗi xác nhận đóng Windows Sandbox. " + ex.Message);
        }
        finally
        {
            FinishSandboxCheck();
        }
    }

    static string WaitingForSandbox(SandboxSessionState state) => state == SandboxSessionState.Running
        ? "Windows Sandbox đang chạy. Đóng cửa sổ rồi thử lại."
        : "Chưa xác minh được trạng thái Windows Sandbox. Đóng cửa sổ Sandbox rồi thử lại.";

    void FinishSandboxCheck()
    {
        _demoSandboxCheck = null;
        if (_closingDemo) Close();
        else UpdateDemoButtons();
    }

    TabPage BuildDemoHistoryTab()
    {
        var tab = new TabPage("Lịch sử demo");
        var history = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, TabIndex = 1
        };
        var verify = new Button { Text = "Kiểm tra nhật ký", AutoSize = true, AccessibleName = "Kiểm tra chuỗi băm lịch sử demo" };
        var export = new Button { Text = "Xuất báo cáo PDF", AutoSize = true, Enabled = false };
        var auditStatus = new Label { AutoSize = true, AccessibleName = "Kết quả kiểm tra nhật ký", Padding = new Padding(4, 6, 0, 0) };
        var auditBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, TabIndex = 0 };
        auditBar.Controls.AddRange([verify, export, auditStatus]);
        tab.Controls.Add(history);
        tab.Controls.Add(auditBar);
        verify.Enabled = _demoStore is not null;
        bool exporting = false;
        Guid? SelectedRun() => history.CurrentRow?.DataBoundItem is DataRowView row &&
            Guid.TryParseExact(row["Phiên"] as string, "N", out var id) ? id : null;
        void RefreshExport() => export.Enabled = !exporting && _demoStore is not null && SelectedRun() is not null;
        history.SelectionChanged += (_, _) => RefreshExport();
        export.Click += async (_, _) =>
        {
            if (exporting || _demoStore is not { } store || SelectedRun() is not Guid id) return;
            using var dialog = new SaveFileDialog
            {
                Title = "Xuất báo cáo phiên đã chọn",
                Filter = "Báo cáo PDF (*.pdf)|*.pdf",
                DefaultExt = "pdf",
                FileName = $"USB-Safe-Import-{id:N}.pdf",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            exporting = true;
            RefreshExport();
            auditStatus.Text = "Đang đối chiếu và xuất báo cáo…";
            try
            {
                string target = dialog.FileName;
                await Task.Run(() => DemoReportPdf.Save(store.ReadReport(id), target));
                if (!IsDisposed) auditStatus.Text = "Đã lưu báo cáo phiên đã chọn.";
            }
            catch (InvalidDataException ex)
            {
                if (!IsDisposed) auditStatus.Text = ex.Message;
            }
            catch (Exception)
            {
                if (!IsDisposed) auditStatus.Text = "Không lưu được báo cáo PDF.";
            }
            finally
            {
                exporting = false;
                if (!IsDisposed) RefreshExport();
            }
        };
        verify.Click += async (_, _) =>
        {
            if (_demoStore is not { } store) return;
            verify.Enabled = false;
            auditStatus.Text = "Đang kiểm tra chuỗi băm…";
            try
            {
                var check = await Task.Run(store.VerifyAudit);
                if (IsDisposed) return;
                auditStatus.Text = check.Valid
                    ? $"{check.Events} sự kiện khớp chuỗi và dữ liệu lịch sử hiện có."
                    : check.Issue switch
                    {
                        "unavailable" => "Không đọc được nhật ký kiểm toán. Thử lại.",
                        "unaudited-source" => "Có dữ liệu lịch sử chưa được ghi vào chuỗi kiểm toán.",
                        _ when check.Sequence is long sequence => $"Nhật ký không khớp tại sự kiện {sequence}.",
                        _ => "Không xác minh được chuỗi băm lịch sử."
                    };
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    auditStatus.Text = "Không xác minh được chuỗi băm lịch sử.";
                    Log("Lỗi đọc nhật ký kiểm toán. " + ex.Message);
                }
            }
            finally
            {
                if (!IsDisposed) verify.Enabled = true;
            }
        };
        tab.Enter += (_, _) =>
        {
            try { history.DataSource = _demoStore?.GetHistory(); }
            catch (Exception ex) { Log("Không đọc được lịch sử demo. " + ex.Message); }
            RefreshExport();
        };
        return tab;
    }

    bool StopDemo()
    {
        if (_demoOperation is not null || _demoSandboxCheck is not null)
        {
            _closingDemo = true;
            _demoOperation?.Cancel();
            _demoSandboxCheck?.Cancel();
            return false;
        }
        _demoStore?.Dispose();
        CloseServiceSelection();
        return true;
    }

    void ShowEnvironmentReport()
    {
        MessageBox.Show(this, _environment.ToText(), "Kiểm tra môi trường", MessageBoxButtons.OK,
            _environment.HasFailures ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }
}
