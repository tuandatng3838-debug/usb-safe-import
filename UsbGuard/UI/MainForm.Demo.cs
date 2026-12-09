using System.Data;
using UsbGuard.Core;

namespace UsbGuard.UI;

public partial class MainForm
{
    enum DemoStep { Device, Files, Results }

    readonly Panel _demoStart = new() { Dock = DockStyle.Fill };
    readonly Panel _demoChoose = new() { Dock = DockStyle.Fill };
    readonly Panel _demoShow = new() { Dock = DockStyle.Fill };
    readonly Label _demoHeading = new() { Dock = DockStyle.Top, Height = 36, AutoEllipsis = true };
    readonly Label _demoStatus = new() { Dock = DockStyle.Bottom, Height = 46, AutoEllipsis = true };
    readonly Button _demoUse = new() { Text = "Dùng USB mẫu", AutoSize = true };
    readonly Button _demoResume = new() { Text = "Xem kết quả gần nhất", AutoSize = true };
    readonly Button _demoCheck = new() { Text = "Kiểm tra tệp", AutoSize = true };
    readonly Button _demoCancelButton = new() { Text = "Hủy", AutoSize = true };
    readonly Button _demoOpen = new() { Text = "Mở 0 tệp", AutoSize = true };
    readonly Button _demoCloseLease = new() { Text = "Xác nhận Sandbox đã đóng", AutoSize = true };
    readonly Button _demoChooseAgain = new() { Text = "Chọn tệp khác", AutoSize = true };
    readonly CheckedListBox _demoFiles = new() { Dock = DockStyle.Fill, CheckOnClick = true };
    readonly ListView _demoResults = MakeList("Tệp", "Kết quả", "Lý do");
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

        _demoHeading.Font = new Font(Font, FontStyle.Bold);
        _demoStart.Controls.Add(new Label
        {
            Text = "USB mẫu gồm hai PNG, một PDF hai trang, một DOCX, một XLSX, một PPTX và một tệp giả đuôi PNG.", Dock = DockStyle.Top, Height = 32
        });
        _demoStart.Controls.Add(DemoButtons(_demoUse, _demoResume));
        foreach (var id in Enum.GetValues<DemoFixtureId>())
            _demoFiles.Items.Add(DemoFixtures.Get(id).Name, true);
        _demoChoose.Controls.Add(_demoFiles);
        _demoChoose.Controls.Add(DemoButtons(new Label { Text = "USB mẫu", AutoSize = true }, _demoCheck, _demoCancelButton));

        _demoResults.Columns[0].Width = 170;
        _demoResults.Columns[1].Width = 140;
        _demoResults.Columns[2].Width = 485;
        _demoShow.Controls.Add(_demoResults);
        _demoShow.Controls.Add(new Label
        {
            Text = "Tệp sẽ mở trong cửa sổ riêng.", Dock = DockStyle.Bottom, Height = 24
        });
        _demoShow.Controls.Add(DemoButtons(_demoOpen, _demoChooseAgain, _demoCloseLease));

        _demoUse.Click += (_, _) => ShowDemoStep(DemoStep.Files);
        _demoResume.Click += (_, _) => ShowDemoStep(DemoStep.Results);
        _demoFiles.ItemCheck += (_, _) => BeginInvoke((Action)UpdateDemoButtons);
        _demoCheck.Click += async (_, _) => await CheckDemoAsync();
        _demoCancelButton.Click += (_, _) => _demoOperation?.Cancel();
        _demoChooseAgain.Click += (_, _) => ShowDemoStep(DemoStep.Files);
        _demoOpen.Click += async (_, _) => await OpenDemoResultsAsync();
        _demoCloseLease.Click += async (_, _) => await ConfirmDemoClosedAsync();

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.AddRange([_demoStart, _demoChoose, _demoShow]);
        var tab = new TabPage("Demo an toàn") { Padding = new Padding(12) };
        tab.Controls.AddRange([body, _demoHeading, _demoStatus]);
        ShowDemoStep(DemoStep.Device);
        return tab;
    }

    static FlowLayoutPanel DemoButtons(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        row.Controls.AddRange(controls);
        return row;
    }

    void ShowDemoStep(DemoStep step)
    {
        _demoStart.Visible = step == DemoStep.Device;
        _demoChoose.Visible = step == DemoStep.Files;
        _demoShow.Visible = step == DemoStep.Results;
        _demoHeading.Text = step switch
        {
            DemoStep.Device => "Chọn ổ USB",
            DemoStep.Files => "Chọn tệp mẫu",
            _ => "Tệp nào có thể mở?"
        };
        _demoStatus.Text = step switch
        {
            DemoStep.Device => _demoStartError,
            DemoStep.Results when _demoLease is not null =>
                "Đóng Windows Sandbox và xác nhận đã đóng trước khi yêu cầu mở lần nữa.",
            _ => ""
        };
        if (step == DemoStep.Results) RenderDemoResults();
        UpdateDemoButtons();
    }

    void RenderDemoResults()
    {
        _demoResults.Items.Clear();
        if (_demoRun is null) return;
        foreach (var item in _demoRun.Results)
        {
            _demoResults.Items.Add(new ListViewItem(new[]
            {
                item.Name, item.CanOpen ? "Có thể mở" : "Không thể mở", item.Reason
            }));
        }
    }

    void UpdateDemoButtons()
    {
        int count = _demoRun?.Results.Count(item => item.CanOpen) ?? 0;
        bool ready = _demoStore is not null && _demoOperation is null && _demoSandboxCheck is null;
        _demoUse.Enabled = ready;
        _demoResume.Enabled = ready && _demoRun is not null;
        _demoFiles.Enabled = ready;
        _demoCheck.Enabled = ready && _demoFiles.CheckedIndices.Count > 0;
        _demoCancelButton.Enabled = _demoOperation is not null && !_closingDemo;
        _demoOpen.Text = $"Mở {count} tệp";
        _demoOpen.Enabled = ready && count > 0 && _demoLease is null;
        _demoCloseLease.Visible = _demoLease is not null;
        _demoCloseLease.Enabled = ready;
        _demoChooseAgain.Enabled = ready;
    }

    async Task CheckDemoAsync()
    {
        if (_demoStore is null || _demoOperation is not null || _demoSandboxCheck is not null) return;
        var selection = _demoFiles.CheckedIndices.Cast<int>().Select(index => (DemoFixtureId)index).ToArray();
        if (selection.Length == 0) return;
        using var stop = new CancellationTokenSource();
        _demoOperation = stop;
        _demoStatus.Text = "Đang kiểm tra tệp mẫu…";
        UpdateDemoButtons();
        try
        {
            var vt = _db.GetVirusTotalSettings();
            var import = new DemoImport(_demoStore, LabPngWorkerHost.RunAsync, VirusTotalLookup.FromSettings(vt.Mode, vt.ApiKey),
                new FixtureScanEngine(), new DefenderScanEngine());
            _demoRun = await Task.Run(() => import.RunAsync(selection, stop.Token));
            ShowDemoStep(DemoStep.Results);
        }
        catch (OperationCanceledException)
        {
            _demoStatus.Text = "Đã hủy lượt kiểm tra. Bạn có thể chọn tệp và thử lại.";
        }
        catch (Exception ex)
        {
            _demoStatus.Text = "Không lưu được kết quả kiểm tra. Chọn Kiểm tra tệp để thử lại.";
            Log("Lỗi kiểm tra demo. " + ex.Message);
        }
        finally
        {
            _demoOperation = null;
            if (_closingDemo) Close();
            else UpdateDemoButtons();
        }
    }

    async Task OpenDemoResultsAsync()
    {
        if (_demoStore is null || _demoRun is null || _demoLease is not null ||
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
        return true;
    }
}
