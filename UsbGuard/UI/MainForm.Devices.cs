using System.Collections.Concurrent;
using UsbGuard.Core;

namespace UsbGuard.UI;

public partial class MainForm
{
    readonly IUsbDeviceSource _deviceSource;
    readonly AttachmentSessions _sessions = new();
    readonly ConcurrentQueue<string?> _volumeChanges = new();
    readonly ConcurrentDictionary<string, long> _rootRevisions = new(StringComparer.OrdinalIgnoreCase);
    readonly System.Windows.Forms.Timer _refreshTimer = new() { Interval = 800 };
    readonly ListView _devices = MakeList("Ổ USB", "Thiết bị", "Quyết định của ứng dụng", "Trạng thái Windows");
    readonly Button _allowOnce = new() { Text = "Chỉ dùng lần này", AutoSize = true };
    readonly Button _remember = new() { Text = "Ghi nhớ ổ USB này", AutoSize = true };
    readonly Button _forget = new() { Text = "Bỏ ghi nhớ", AutoSize = true };
    readonly Button _rescan = new() { Text = "Dò lại", AutoSize = true };
    readonly Label _deviceHint = new() { AutoSize = true, Dock = DockStyle.Fill };
    readonly TextBox _pnpInstance = new() { ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "Mã thiết bị PnP" };
    readonly DeviceTrustStore _deviceTrust;
    long _volumeRevision;
    long _unknownRootRevision;
    bool _refreshingDevices;
    bool _refreshAgain;
    bool _hasDeviceInventory;
    bool _rebuildingDevices;
    bool _approvalInProgress;
    bool _deviceMonitoringClosed;

    sealed record DeviceRow(DeviceSnapshot Device, string Name, uint? ConfigurationError = null, long? Capacity = null)
    {
        public override string ToString()
        {
            string name = Device.VolumeRoot is { } root ? $"{Name} ({root.TrimEnd('\\')})" : Name;
            return Capacity is long size ? $"{name} · {size / 1_000_000_000d:0.##} GB" : name;
        }
    }
    enum ApprovalChange { AllowOnce, Remember, Forget }

    TabPage BuildDevicesTab()
    {
        _devices.MultiSelect = false;
        _devices.HideSelection = false;
        _devices.Columns[0].Width = 90;
        _devices.Columns[1].Width = 220;
        _devices.Columns[2].Width = 225;
        _devices.Columns[3].Width = 350;
        _devices.SelectedIndexChanged += (_, _) =>
        {
            if (!_rebuildingDevices) UpdateDeviceControls();
        };
        _allowOnce.Click += async (_, _) => await SafeAsync(() => ChangeApprovalAsync(ApprovalChange.AllowOnce));
        _remember.Click += async (_, _) => await SafeAsync(() => ChangeApprovalAsync(ApprovalChange.Remember));
        _forget.Click += async (_, _) => await SafeAsync(() => ChangeApprovalAsync(ApprovalChange.Forget));
        _rescan.Click += async (_, _) => await RefreshDevicesAsync();
        _refreshTimer.Tick += async (_, _) =>
        {
            _refreshTimer.Stop();
            await RefreshDevicesAsync();
        };

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([_allowOnce, _remember, _forget, _rescan]);
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8)
        };
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(buttons, 0, 0);
        content.Controls.Add(_devices, 0, 1);
        content.Controls.Add(_deviceHint, 0, 2);
        content.Controls.Add(_pnpInstance, 0, 3);
        var tab = new TabPage("Quản lý USB");
        tab.Controls.Add(content);
        UpdateDeviceControls();
        return tab;
    }

    async Task StartMonitoringAsync()
    {
        _deviceSource.VolumeChanged += OnVolumeChanged;
        _deviceSource.DevicesChanged += QueueDeviceRefresh;
        try
        {
            _deviceSource.Start();
            Log("Đang theo dõi USB.");
        }
        catch (Exception ex)
        {
            Log("Giám sát USB tự động gặp lỗi. Chọn Dò lại sau khi cắm hoặc rút USB. " + ex.Message);
        }
        await RefreshDevicesAsync();
    }

    void StopDeviceMonitoring()
    {
        _deviceMonitoringClosed = true;
        _refreshTimer.Dispose();
        _deviceSource.VolumeChanged -= OnVolumeChanged;
        _deviceSource.DevicesChanged -= QueueDeviceRefresh;
        _deviceSource.Dispose();
    }

    void OnVolumeChanged(string? root)
    {
        if (root is null) Interlocked.Increment(ref _unknownRootRevision);
        else _rootRevisions.AddOrUpdate(root.TrimEnd('\\'), 1, static (_, previous) => previous + 1);
        _volumeChanges.Enqueue(root);
        Interlocked.Increment(ref _volumeRevision);
        QueueDeviceRefresh();
    }

    (long Unknown, long Root) VolumeRevision(string root) =>
        (Interlocked.Read(ref _unknownRootRevision), _rootRevisions.GetValueOrDefault(root.TrimEnd('\\')));

    void QueueDeviceRefresh()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke((Action)(() =>
            {
                if (_deviceMonitoringClosed) return;
                if (ApplyVolumeChanges()) UpdateDeviceControls();
                _refreshTimer.Stop();
                _refreshTimer.Start();
            }));
        }
        catch (InvalidOperationException) when (IsDisposed || Disposing || !IsHandleCreated) { }
    }

    bool ApplyVolumeChanges()
    {
        bool changed = false;
        while (_volumeChanges.TryDequeue(out string? root))
        {
            _sessions.Invalidate(root);
            InvalidateDemoWindowsVolume(root);
            foreach (ListViewItem item in _devices.Items.Cast<ListViewItem>().ToArray())
            {
                if (item.Tag is DeviceRow { Device.VolumeRoot: string mountedRoot } &&
                    (root is null || string.Equals(root.TrimEnd('\\'), mountedRoot.TrimEnd('\\'),
                        StringComparison.OrdinalIgnoreCase)))
                    item.Remove();
            }
            changed = true;
        }
        return changed;
    }

    async Task RefreshDevicesAsync()
    {
        if (_deviceMonitoringClosed) return;
        if (_refreshingDevices)
        {
            _refreshAgain = true;
            return;
        }
        _refreshingDevices = true;
        try
        {
            do
            {
                _refreshAgain = false;
                long revision = Interlocked.Read(ref _volumeRevision);
                ApplyVolumeChanges();
                var inventory = await Task.Run(_deviceSource.Enumerate);
                if (_deviceMonitoringClosed) return;
                if (ApplyVolumeChanges() || revision != Interlocked.Read(ref _volumeRevision))
                {
                    _refreshAgain = true;
                    continue;
                }

                var volumes = _sessions.Refresh(inventory.Drives.Select(drive => drive.Device))
                    .ToDictionary(volume => volume.VolumeRoot!, StringComparer.OrdinalIgnoreCase);
                var mounted = inventory.Drives.Select(drive =>
                    new DeviceRow(volumes[drive.Device.VolumeRoot!], string.IsNullOrWhiteSpace(drive.Label)
                        ? drive.Model : $"{drive.Label} ({drive.Model})", Capacity: drive.Capacity));
                var unmounted = inventory.NodesWithoutVolume.Select(node =>
                    new DeviceRow(new DeviceSnapshot(Guid.Empty, node.PnpInstanceId, null, null, null, null, false),
                        node.Name, node.ConfigurationError));
                _hasDeviceInventory = true;
                RenderDevices(mounted.Concat(unmounted));
            } while (_refreshAgain);
        }
        catch (Exception ex)
        {
            if (_deviceMonitoringClosed) return;
            _sessions.Invalidate(null);
            InvalidateDemoWindowsVolume(null);
            RenderDevices([]);
            _deviceHint.Text = "Không đọc được danh sách thiết bị Windows. Chọn Dò lại.";
            Log("Không đọc được danh sách thiết bị Windows. " + ex.Message);
        }
        finally
        {
            _refreshingDevices = false;
        }
    }

    DeviceSnapshot? SelectedAttachment => SelectedRow?.Device;
    DeviceRow? SelectedRow => _devices.SelectedItems.Count == 0
        ? null : (DeviceRow)_devices.SelectedItems[0].Tag!;

    void RenderDevices(IEnumerable<DeviceRow> rows)
    {
        var current = rows.ToArray();
        var selected = SelectedAttachment;
        _rebuildingDevices = true;
        _devices.BeginUpdate();
        try
        {
            _devices.Items.Clear();
            foreach (var row in current)
            {
                var device = row.Device;
                var item = new ListViewItem(new[] { device.VolumeRoot ?? "—", row.Name,
                    AppDecisionText(GetDeviceDecision(device)), WindowsStatusText(row) }) { Tag = row };
                _devices.Items.Add(item);
                if (selected is not null && device.SessionId == selected.SessionId &&
                    string.Equals(device.PnpInstanceId, selected.PnpInstanceId, StringComparison.OrdinalIgnoreCase))
                    item.Selected = true;
            }
        }
        finally
        {
            _devices.EndUpdate();
            _rebuildingDevices = false;
        }
        RefreshDemoDevices(current);
        UpdateDeviceControls();
    }

    DeviceDecision GetDeviceDecision(DeviceSnapshot device) =>
        DevicePolicy.Evaluate(device, new(_deviceTrust.IsRemembered(device),
            _sessions.HasAllowance(device.SessionId) ? device.SessionId : null));

    static string AppDecisionText(DeviceDecision decision) => decision.Reason switch
    {
        DecisionReason.Remembered => "USB quen — được phép nhập",
        DecisionReason.AllowedOnce => "Được phép nhập một lần",
        DecisionReason.UnknownDevice => "USB lạ — ứng dụng chưa cho nhập",
        _ => "Chưa thể nhập"
    };

    static string WindowsStatusText(DeviceRow row)
    {
        if (row.Device.VolumeReadable) return "Windows đã cung cấp ổ có thể đọc";
        string status = row.Device.VolumeRoot is null
            ? "Windows chưa cấp ổ đọc được"
            : "Ứng dụng chưa mở được ổ để đọc";
        return row.ConfigurationError is > 0 ? $"{status} (PnP {row.ConfigurationError})" : status;
    }

    void UpdateDeviceControls()
    {
        var row = SelectedRow;
        bool canApprove = !_approvalInProgress && _deviceSource.CanObserveVolumeChanges && row?.Device.VolumeReadable == true;
        var decision = row is null ? null : GetDeviceDecision(row.Device);
        _allowOnce.Enabled = canApprove && decision?.Reason == DecisionReason.UnknownDevice;
        _remember.Enabled = canApprove && row?.Device.IdentityKey is not null &&
            decision?.Reason != DecisionReason.Remembered;
        _forget.Enabled = !_approvalInProgress && row is not null && _deviceTrust.IsRemembered(row.Device);
        _pnpInstance.Visible = row is not null;
        _pnpInstance.Text = row?.Device.PnpInstanceId ?? "";
        _deviceHint.Text = row switch
        {
            null when !_hasDeviceInventory => "Đang dò thiết bị USB…",
            null when _devices.Items.Count == 0 => "Chưa thấy ổ USB có thể chọn. Cắm ổ USB để bắt đầu.",
            null => "Chọn một thiết bị USB.",
            { Device.VolumeReadable: false } =>
                "Chính sách Windows chưa được xác minh. Gửi mã PnP cho quản trị viên kiểm tra rồi chọn Dò lại.",
            _ when !_deviceSource.CanObserveVolumeChanges => "Không theo dõi được cắm/rút USB. Khởi động lại ứng dụng để thử lại.",
            { Device.IdentityKey: null } => "USB thiếu định danh ổn định. Có thể cho nhập một lần.",
            _ => WindowsStatusText(row)
        };
    }

    void UpdateApprovalLabels()
    {
        foreach (ListViewItem item in _devices.Items)
            item.SubItems[2].Text = AppDecisionText(GetDeviceDecision(((DeviceRow)item.Tag!).Device));
        UpdateDeviceControls();
        UpdateDemoButtons();
    }

    async Task ChangeApprovalAsync(ApprovalChange change)
    {
        var selected = SelectedAttachment;
        if (selected is null || _approvalInProgress) return;
        _approvalInProgress = true;
        try
        {
            UpdateDeviceControls();
            if (change == ApprovalChange.Forget)
            {
                if (_deviceTrust.IsRemembered(selected))
                {
                    _deviceTrust.SetRemembered(selected, false);
                    _sessions.ConsumeAllowance(selected.SessionId);
                }
                return;
            }

            var mounted = await RevalidateSelectedVolumeAsync(selected.SessionId);
            if (mounted is null)
            {
                Log("Ổ USB đã thay đổi hoặc Windows chưa cung cấp ổ có thể đọc. Chọn lại ổ USB.");
                return;
            }
            if (change == ApprovalChange.AllowOnce)
                _sessions.AllowOnce(mounted.SessionId);
            else if (mounted.IdentityKey is not null)
            {
                _deviceTrust.SetRemembered(mounted, true);
                _sessions.ConsumeAllowance(mounted.SessionId);
            }
        }
        finally
        {
            _approvalInProgress = false;
            if (!_deviceMonitoringClosed) UpdateApprovalLabels();
        }
    }

    async Task<DeviceSnapshot?> RevalidateSelectedVolumeAsync(Guid session)
    {
        if (SelectedAttachment is not { } selected || selected.SessionId != session) return null;
        var device = await RevalidateVolumeAsync(selected);
        return SelectedAttachment?.SessionId == session ? device : null;
    }

    async Task<DeviceSnapshot?> RevalidateVolumeAsync(DeviceSnapshot device)
    {
        ApplyVolumeChanges();
        if (!_deviceSource.CanObserveVolumeChanges ||
            device is not { VolumeRoot: string root, VolumeReadable: true } || !_sessions.IsReadable(device.SessionId))
            return null;

        var revision = VolumeRevision(root);
        UsbDriveInfo? observed = await Task.Run(() => _deviceSource.GetDriveInfo(root));
        if (_deviceMonitoringClosed) return null;
        ApplyVolumeChanges();
        if (!_deviceSource.CanObserveVolumeChanges || !_sessions.IsReadable(device.SessionId) || revision != VolumeRevision(root))
            return null;
        if (observed is not null && AttachmentSessions.Matches(device, observed.Device)) return device;

        OnVolumeChanged(root);
        ApplyVolumeChanges();
        UpdateDeviceControls();
        return null;
    }

    // The import entry point consumes one-time approval after revalidating the selected volume.
    async Task<DeviceSnapshot?> AcquireSelectedImportAsync(Guid session)
    {
        var device = await RevalidateSelectedVolumeAsync(session);
        if (device is null) return null;
        if (_sessions.BeginImport(device.SessionId, _deviceTrust.IsRemembered(device), _deviceSource.CanObserveVolumeChanges) is null)
            return null;
        UpdateApprovalLabels();
        return device;
    }
}
