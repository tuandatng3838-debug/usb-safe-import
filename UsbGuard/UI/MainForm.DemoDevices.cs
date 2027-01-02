using UsbGuard.Core;

namespace UsbGuard.UI;

public partial class MainForm
{
    const string SimulatedDeviceOption = "USB mô phỏng · Bộ mẫu demo";
    readonly ComboBox _demoDrives = new()
    {
        Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Nguồn USB"
    };
    readonly Button _demoRemember = new() { Text = "Ghi nhớ", AutoSize = true };
    DeviceSnapshot? _demoWindowsAttachment;
    string? _demoWindowsName;
    string[] _demoFileNames = [];
    bool _refreshingDemoDevices;

    DeviceRow? SelectedWindowsDemoDevice => _demoDrives.SelectedItem as DeviceRow;

    void RefreshDemoDevices(IReadOnlyList<DeviceRow> rows)
    {
        if (_demoWindowsAttachment is { } drive && !_sessions.IsReadable(drive.SessionId))
            InvalidateDemoWindowsVolume(drive.VolumeRoot);

        var selected = SelectedWindowsDemoDevice;
        _refreshingDemoDevices = true;
        _demoDrives.BeginUpdate();
        try
        {
            _demoDrives.Items.Clear();
            _demoDrives.Items.Add(SimulatedDeviceOption);
            foreach (var row in rows) _demoDrives.Items.Add(row);
            var retained = selected is null ? null : rows.FirstOrDefault(row =>
                row.Device.SessionId == selected.Device.SessionId && row.Device.PnpInstanceId == selected.Device.PnpInstanceId);
            _demoDrives.SelectedIndex = retained is null ? 0 : _demoDrives.Items.IndexOf(retained);
        }
        finally
        {
            _demoDrives.EndUpdate();
            _refreshingDemoDevices = false;
        }
        UpdateDemoButtons();
    }

    void InvalidateDemoWindowsVolume(string? root)
    {
        if (_demoWindowsAttachment is not { VolumeRoot: string selected } ||
            (root is not null && !string.Equals(root.TrimEnd('\\'), selected.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
            return;
        _demoWindowsAttachment = null;
        _demoWindowsName = null;
        _demoOperation?.Cancel();
        if (_demoStep == DemoStep.Files)
        {
            ShowDemoStep(DemoStep.Device);
            _demoStatus.Text = "Ổ USB đã thay đổi. Chọn lại ổ USB.";
        }
    }

    void ShowDemoFiles(IEnumerable<UsbRootFile> files, bool simulated)
    {
        _demoFiles.Items.Clear();
        var visible = files.ToArray();
        _demoFileNames = visible.Select(file => file.Name).ToArray();
        foreach (var file in visible)
        {
            bool selected = simulated ? file.Name is "gold-circle.png" or "text-fake.png" : false;
            _demoFiles.Items.Add($"{file.Name}   ({file.Size:N0} byte)", selected);
        }
        ShowDemoStep(DemoStep.Files);
        if (visible.Length == 0) _demoStatus.Text = "Thư mục gốc của USB này chưa có tệp.";
    }

    async Task BeginDemoSelectionAsync(bool remember)
    {
        if (_demoOperation is not null || _demoSandboxCheck is not null) return;
        if (SelectedWindowsDemoDevice is not { } row)
        {
            if (_simulationAttachment is not { } example || !_simulationSessions.AllowOnce(example.SessionId)) return;
            ShowDemoFiles(SimulatedFixtures.Select(id => new UsbRootFile(DemoFixtures.Get(id).Name, DemoFixtures.EmbeddedSize(id))),
                simulated: true);
            return;
        }
        if (row.Device is not { VolumeId: string volumeId, VolumeReadable: true }) return;

        using var stop = new CancellationTokenSource();
        _demoOperation = stop;
        _demoWindowsAttachment = row.Device;
        _demoWindowsName = row.ToString();
        _demoStatus.Text = "Đang đọc danh sách tệp USB…";
        UpdateDemoButtons();
        try
        {
            var drive = await RevalidateVolumeAsync(row.Device);
            stop.Token.ThrowIfCancellationRequested();
            if (drive is null) throw new OperationCanceledException();
            var files = await Task.Run(() => UsbRootFiles.List(volumeId, stop.Token));
            if (await RevalidateVolumeAsync(drive) is null) throw new OperationCanceledException();
            stop.Token.ThrowIfCancellationRequested();

            if (remember && drive.IdentityKey is not null)
            {
                _deviceTrust.SetRemembered(drive, true);
                _sessions.ConsumeAllowance(drive.SessionId);
            }
            else if (!_deviceTrust.IsRemembered(drive))
            {
                _sessions.AllowOnce(drive.SessionId);
            }
            UpdateApprovalLabels();
            ShowDemoFiles(files, simulated: false);
        }
        catch (OperationCanceledException)
        {
            ReturnToDemoDevice();
            _demoStatus.Text = "Ổ USB đã thay đổi. Chọn lại ổ USB.";
        }
        catch (Exception ex)
        {
            ReturnToDemoDevice();
            _demoStatus.Text = "Không đọc được danh sách tệp USB. Kiểm tra ổ rồi thử lại.";
            Log("Đọc danh sách tệp USB. " + ex.Message);
        }
        finally
        {
            _demoOperation = null;
            if (_closingDemo) Close();
            else
            {
                UpdateDemoButtons();
                if (_demoStep == DemoStep.Files) _demoFiles.Select();
            }
        }
    }

    bool IsWindowsAttachmentCurrent(DeviceSnapshot device, (long Unknown, long Root) revision)
    {
        if (!_deviceSource.CanObserveVolumeChanges ||
            device is not { VolumeRoot: string root, VolumeId: string volumeId } ||
            Volatile.Read(ref _demoWindowsAttachment)?.SessionId != device.SessionId ||
            revision != VolumeRevision(root))
            return false;
        return string.Equals(volumeId, UsbMonitor.GetVolumeId(root), StringComparison.OrdinalIgnoreCase) &&
            _deviceSource.CanObserveVolumeChanges && revision == VolumeRevision(root);
    }
}
