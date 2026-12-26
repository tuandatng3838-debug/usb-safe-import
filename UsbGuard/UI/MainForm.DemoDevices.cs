using UsbGuard.Core;

namespace UsbGuard.UI;

public partial class MainForm
{
    const string SimulatedDeviceOption = "USB mô phỏng · Bộ mẫu demo";
    const string ServiceDeviceOption = "USB qua dịch vụ nhập được quản trị viên duyệt";
    readonly ComboBox _demoDrives = new()
    {
        Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Nguồn USB"
    };
    readonly Button _demoRemember = new() { Text = "Ghi nhớ", AutoSize = true };
    DeviceSnapshot? _demoWindowsAttachment;
    string? _demoWindowsName;
    string[] _demoFileNames = [];
    bool _refreshingDemoDevices;
    ImportServiceClient? _demoService;
    ImportFile[] _demoServiceFiles = [];

    DeviceRow? SelectedWindowsDemoDevice => _demoDrives.SelectedItem as DeviceRow;
    bool ServiceDeviceSelected => Equals(_demoDrives.SelectedItem, ServiceDeviceOption);

    void RefreshDemoDevices(IReadOnlyList<DeviceRow> rows)
    {
        if (_demoWindowsAttachment is { } drive && !_sessions.IsReadable(drive.SessionId))
            InvalidateDemoWindowsVolume(drive.VolumeRoot);

        var selected = SelectedWindowsDemoDevice;
        bool selectedService = ServiceDeviceSelected;
        _refreshingDemoDevices = true;
        _demoDrives.BeginUpdate();
        try
        {
            _demoDrives.Items.Clear();
            _demoDrives.Items.Add(SimulatedDeviceOption);
            if (ImportServiceClient.IsRunning) _demoDrives.Items.Add(ServiceDeviceOption);
            foreach (var row in rows) _demoDrives.Items.Add(row);
            var retained = selected is null ? null : rows.FirstOrDefault(row =>
                row.Device.SessionId == selected.Device.SessionId && row.Device.PnpInstanceId == selected.Device.PnpInstanceId);
            _demoDrives.SelectedIndex = selectedService && _demoDrives.Items.Contains(ServiceDeviceOption)
                ? _demoDrives.Items.IndexOf(ServiceDeviceOption) : retained is null ? 0 : _demoDrives.Items.IndexOf(retained);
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
            _demoFiles.Items.Add(file.Size < 0 ? file.Name : $"{file.Name}   ({file.Size:N0} byte)", selected);
        }
        ShowDemoStep(DemoStep.Files);
        if (visible.Length == 0) _demoStatus.Text = "Thư mục gốc của USB này chưa có tệp.";
    }

    async Task BeginDemoSelectionAsync(bool remember)
    {
        if (_demoOperation is not null || _demoSandboxCheck is not null) return;
        if (ServiceDeviceSelected)
        {
            await BeginServiceSelectionAsync();
            return;
        }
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

    async Task BeginServiceSelectionAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        _demoOperation = stop;
        _demoStatus.Text = "Đang kết nối dịch vụ nhập USB…";
        UpdateDemoButtons();
        try
        {
            CloseServiceSelection();
            _demoService = new ImportServiceClient();
            _demoServiceFiles = await _demoService.ListAsync(stop.Token);
            _demoWindowsName = "USB qua dịch vụ";
            ShowDemoFiles(_demoServiceFiles.Select(file => new UsbRootFile(file.Name, -1)), simulated: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException)
        {
            ReturnToDemoDevice();
            _demoStatus.Text = "Không đọc được danh sách tệp qua dịch vụ nhập USB.";
            Log("Dịch vụ nhập USB. " + ex.Message);
        }
        finally
        {
            _demoOperation = null;
            if (_closingDemo) Close();
            else UpdateDemoButtons();
        }
    }

    void CloseServiceSelection()
    {
        _demoService?.Dispose();
        _demoService = null;
        _demoServiceFiles = [];
    }

    bool IsWindowsAttachmentCurrent(DeviceSnapshot device, (long Unknown, long Root) revision) =>
        Volatile.Read(ref _demoWindowsAttachment)?.SessionId == device.SessionId &&
        _sessions.IsCurrentVolume(device, revision, _deviceSource);
}
