using System.Diagnostics;
using UsbGuard.Core;

namespace UsbGuard.UI;

public class MainForm : Form
{
    readonly Database _db = new();
    readonly UsbMonitor _monitor = new();
    readonly Authenticator _auth;

    readonly ListView lvDevices = MakeList("Ổ đĩa", "Thiết bị", "Serial", "Tin cậy");
    readonly ListView lvResults = MakeList("Mức", "Tệp", "Lý do", "SHA-256");
    readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    readonly TextBox txtLog = new()
    {
        Multiline = true, ReadOnly = true, Dock = DockStyle.Bottom, Height = 110, ScrollBars = ScrollBars.Vertical
    };
    readonly Label lblSummary = new() { AutoSize = true, Padding = new Padding(8, 8, 0, 0) };
    readonly TabControl tabs = new() { Dock = DockStyle.Fill };

    UsbDriveInfo? _current;
    long _currentId;
    List<ScanResult> _results = new();
    CancellationTokenSource? _cts;

    public MainForm()
    {
        _auth = new Authenticator(_db);
        Text = "USB Guard - kiểm soát và mở file USB an toàn";
        Width = 980; Height = 640; StartPosition = FormStartPosition.CenterScreen;

        tabs.TabPages.Add(BuildDevicesTab());
        tabs.TabPages.Add(BuildResultsTab());
        tabs.TabPages.Add(BuildHistoryTab());
        tabs.TabPages.Add(BuildSettingsTab());
        Controls.Add(tabs);
        Controls.Add(txtLog);

        Shown += (_, _) => StartMonitoring();
        FormClosing += (_, _) => { _cts?.Cancel(); _monitor.Dispose(); };
    }

    // ---------------- UI ----------------
    static ListView MakeList(params string[] cols)
    {
        var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
        foreach (var c in cols) lv.Columns.Add(c, c == "SHA-256" ? 220 : 160);
        return lv;
    }

    TabPage BuildDevicesTab()
    {
        var tab = new TabPage("Thiết bị");
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        var btnScan = new Button { Text = "Quét ổ đã chọn", Width = 140 };
        var btnTrust = new Button { Text = "Tin cậy / Bỏ tin cậy", Width = 160 };
        btnScan.Click += async (_, _) => await SafeAsync(async () =>
        {
            if (_current == null) { Log("Chưa chọn ổ USB."); return; }
            if (await AuthenticateAsync()) await ScanDriveAsync(_current);
        });
        btnTrust.Click += (_, _) =>
        {
            if (_current == null) return;
            _db.SetTrusted(_currentId, !_db.IsTrusted(_currentId));
            RefreshDeviceRow(_current);
        };
        bar.Controls.AddRange(new Control[] { btnScan, btnTrust });
        lvDevices.SelectedIndexChanged += (_, _) =>
        {
            if (lvDevices.SelectedItems.Count == 0) return;
            _current = (UsbDriveInfo)lvDevices.SelectedItems[0].Tag!;
            _currentId = _db.UpsertDevice(_current.Model, _current.Serial);
        };
        tab.Controls.Add(lvDevices);
        tab.Controls.Add(bar);
        return tab;
    }

    TabPage BuildResultsTab()
    {
        var tab = new TabPage("Kết quả quét");
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        var btnClean = new Button { Text = "Làm sạch và mở an toàn", Width = 200 };
        btnClean.Click += async (_, _) => await SafeAsync(CleanAndOpenAsync);
        bar.Controls.Add(btnClean);
        bar.Controls.Add(lblSummary);
        tab.Controls.Add(lvResults);
        tab.Controls.Add(bar);
        return tab;
    }

    TabPage BuildHistoryTab()
    {
        var tab = new TabPage("Lịch sử");
        var btn = new Button { Text = "Tải lại", Dock = DockStyle.Top, Height = 30 };
        btn.Click += (_, _) => grid.DataSource = _db.GetScans();
        tab.Controls.Add(grid);
        tab.Controls.Add(btn);
        tab.Enter += (_, _) => grid.DataSource = _db.GetScans();
        return tab;
    }

    TabPage BuildSettingsTab()
    {
        var tab = new TabPage("Cài đặt");
        var p = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12) };

        var chkWp = new CheckBox { Text = "Ổ USB chỉ đọc (WriteProtect) - áp dụng cho lần cắm sau", AutoSize = true };
        var chkAr = new CheckBox { Text = "Tắt AutoRun/AutoPlay mọi ổ", AutoSize = true };
        try { chkWp.Checked = Policy.GetUsbWriteProtect(); chkAr.Checked = Policy.GetAutoRunDisabled(); } catch { }
        chkWp.CheckedChanged += (_, _) => SafeSync(() => Policy.SetUsbWriteProtect(chkWp.Checked));
        chkAr.CheckedChanged += (_, _) => SafeSync(() => Policy.SetAutoRunDisabled(chkAr.Checked));

        var cmbAuth = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320 };
        cmbAuth.Items.AddRange(new object[] { "Tắt xác thực", "Windows Hello (vân tay), dự phòng mật khẩu", "Chỉ mật khẩu" });
        cmbAuth.SelectedIndex = (_db.GetSetting("auth_mode") ?? "off") switch { "hello" => 1, "password" => 2, _ => 0 };
        cmbAuth.SelectedIndexChanged += (_, _) =>
            _db.SetSetting("auth_mode", cmbAuth.SelectedIndex switch { 1 => "hello", 2 => "password", _ => "off" });

        var btnPwd = new Button { Text = "Đặt mật khẩu dự phòng", Width = 200 };
        btnPwd.Click += (_, _) =>
        {
            var pw = Prompt("Mật khẩu", "Nhập mật khẩu mới:", true);
            if (!string.IsNullOrEmpty(pw)) { _auth.SetPassword(pw); Log("Đã đặt mật khẩu."); }
        };

        var txtVt = new TextBox { Width = 320, Text = _db.GetSetting("vt_key") ?? "", UseSystemPasswordChar = true };
        var btnVt = new Button { Text = "Lưu VirusTotal API key", Width = 200 };
        btnVt.Click += (_, _) => { _db.SetSetting("vt_key", txtVt.Text.Trim()); Log("Đã lưu API key."); };

        p.Controls.AddRange(new Control[]
        {
            chkWp, chkAr, new Label { Text = "Xác thực (Lớp 0):", AutoSize = true, Padding = new Padding(0, 12, 0, 0) },
            cmbAuth, btnPwd, new Label { Text = "VirusTotal (tuỳ chọn):", AutoSize = true, Padding = new Padding(0, 12, 0, 0) },
            txtVt, btnVt
        });
        tab.Controls.Add(p);
        return tab;
    }

    // ---------------- Giám sát ----------------
    void StartMonitoring()
    {
        try
        {
            _monitor.DriveArrived += d => BeginInvoke(new Action(async () => await SafeAsync(() => OnArrivalAsync(d))));
            _monitor.DriveRemoved += d => BeginInvoke(new Action(() => Log($"Đã rút {d}")));
            _monitor.KeyboardDetected += (name, id, vp) => BeginInvoke(new Action(() => OnKeyboard(name, id, vp)));
            _monitor.Start();
            Log("Đang theo dõi USB...");
        }
        catch (Exception ex) { Log("Không khởi động được giám sát: " + ex.Message); }
    }

    void OnKeyboard(string name, string deviceId, string vidPid)
    {
        var trusted = (_db.GetSetting("trusted_hid") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (trusted.Contains(vidPid)) return;
        Log($"CẢNH BÁO: bàn phím USB lạ {name} [{vidPid}]");
        var ans = MessageBox.Show(
            $"Phát hiện thiết bị bàn phím USB mới:\n{name}\nVID:PID {vidPid}\n\nĐây có phải bàn phím của bạn?\n" +
            "Chọn 'Không' để vô hiệu hoá thiết bị (chống BadUSB).",
            "USB Guard - nghi ngờ BadUSB", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (ans == DialogResult.Yes)
            _db.SetSetting("trusted_hid", string.Join(';', trusted.Append(vidPid)));
        else
        {
            SafeSync(() => UsbMonitor.DisableDevice(deviceId));
            Log("Đã gửi lệnh vô hiệu hoá thiết bị.");
        }
    }

    async Task OnArrivalAsync(UsbDriveInfo d)
    {
        Log($"Phát hiện USB {d.Letter} - {d.Model}");
        _currentId = _db.UpsertDevice(d.Model, d.Serial);
        _current = d;
        AddOrUpdateDevice(d);
        bool trusted = _db.IsTrusted(_currentId);
        if (!trusted && !await AuthenticateAsync()) { Log("Xác thực thất bại: không truy cập USB."); return; }
        await ScanDriveAsync(d);
    }

    void AddOrUpdateDevice(UsbDriveInfo d)
    {
        var item = lvDevices.Items.Cast<ListViewItem>().FirstOrDefault(i => ((UsbDriveInfo)i.Tag!).Letter == d.Letter);
        if (item == null)
        {
            item = new ListViewItem(new[] { d.Letter, d.Model, d.Serial, "" }) { Tag = d };
            lvDevices.Items.Add(item);
        }
        item.Tag = d;
        RefreshDeviceRow(d);
    }

    void RefreshDeviceRow(UsbDriveInfo d)
    {
        var item = lvDevices.Items.Cast<ListViewItem>().First(i => ((UsbDriveInfo)i.Tag!).Letter == d.Letter);
        long id = _db.UpsertDevice(d.Model, d.Serial);
        item.SubItems[3].Text = _db.IsTrusted(id) ? "Có" : "Không";
    }

    // ---------------- Xác thực ----------------
    async Task<bool> AuthenticateAsync()
    {
        string mode = _db.GetSetting("auth_mode") ?? "off";
        if (mode == "off") return true;
        if (mode == "hello")
        {
            if (await _auth.WindowsHelloAsync("USB Guard: xác thực để truy cập USB")) return true;
            Log("Windows Hello không khả dụng hoặc thất bại, chuyển sang mật khẩu.");
        }
        if (!_auth.HasPassword) { Log("Chưa đặt mật khẩu dự phòng (tab Cài đặt)."); return false; }
        for (int i = 1; i <= 3; i++)
        {
            var pw = Prompt("Xác thực", "Nhập mật khẩu:", true);
            if (pw == null) return false;
            if (_auth.CheckPassword(pw)) return true;
            Log($"Sai mật khẩu ({i}/3)");
        }
        Log("Sai 3 lần: khoá.");
        return false;
    }

    // ---------------- Quét ----------------
    async Task ScanDriveAsync(UsbDriveInfo d)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        lvResults.Items.Clear();
        lblSummary.Text = "Đang quét...";
        tabs.SelectedIndex = 1;

        var scanner = new Scanner { VtKey = _db.GetSetting("vt_key") };
        _results = await scanner.ScanAsync(d.Letter, new Progress<string>(s => Log(s)), _cts.Token);

        foreach (var r in _results)
        {
            var item = new ListViewItem(new[]
            {
                r.Verdict switch { Verdict.Safe => "An toàn", Verdict.Suspicious => "Nghi ngờ", _ => "Nguy hiểm" },
                Path.GetRelativePath(d.Letter, r.Path), r.Reason, r.Sha256
            })
            {
                BackColor = r.Verdict switch
                {
                    Verdict.Safe => Color.FromArgb(220, 245, 220),
                    Verdict.Suspicious => Color.FromArgb(255, 245, 200),
                    _ => Color.FromArgb(255, 215, 215)
                }
            };
            lvResults.Items.Add(item);
            _db.AddScan(_currentId, r, "Quét");
        }
        int safe = _results.Count(r => r.Verdict == Verdict.Safe);
        int sus = _results.Count(r => r.Verdict == Verdict.Suspicious);
        int bad = _results.Count(r => r.Verdict == Verdict.Dangerous);
        lblSummary.Text = $"{_results.Count} file: {safe} an toàn, {sus} nghi ngờ, {bad} nguy hiểm";
        Log("Quét xong. " + lblSummary.Text);
    }

    // ---------------- Làm sạch + mở trong sandbox ----------------
    async Task CleanAndOpenAsync()
    {
        if (_current == null || _results.Count == 0) { Log("Chưa có kết quả quét."); return; }
        string outDir = Path.Combine(AppPaths.Clean, DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(outDir);
        int ok = 0, skipped = 0;

        foreach (var r in _results)
        {
            if (r.Verdict == Verdict.Dangerous)
            {
                _db.AddScan(_currentId, r, "Cách ly (không sao chép)");
                skipped++; continue;
            }
            string rel = Path.GetRelativePath(_current.Letter, r.Path);
            string targetDir = Path.Combine(outDir, Path.GetDirectoryName(rel) ?? "");
            var (path, note) = await Cdr.SanitizeAsync(r.Path, targetDir);
            _db.AddScan(_currentId, r, path != null ? "CDR: " + note : "Cách ly: " + note);
            if (path != null) ok++; else skipped++;
            Log($"{rel}: {note}");
        }
        Log($"Hoàn tất: {ok} file sạch, {skipped} file bị cách ly.");

        if (SandboxLauncher.IsAvailable) SandboxLauncher.Launch(outDir);
        else
        {
            Log("Máy không có Windows Sandbox (Home?), mở thư mục file sạch.");
            Process.Start(new ProcessStartInfo("explorer.exe", outDir) { UseShellExecute = true });
        }
    }

    // ---------------- Tiện ích ----------------
    void Log(string s)
    {
        if (InvokeRequired) { BeginInvoke(new Action(() => Log(s))); return; }
        txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {s}{Environment.NewLine}");
    }

    async Task SafeAsync(Func<Task> f)
    {
        try { await f(); }
        catch (OperationCanceledException) { Log("Đã huỷ."); }
        catch (Exception ex) { Log("Lỗi: " + ex.Message); }
    }

    void SafeSync(Action a)
    {
        try { a(); } catch (Exception ex) { Log("Lỗi: " + ex.Message); }
    }

    static string? Prompt(string title, string label, bool password)
    {
        using var f = new Form
        {
            Text = title, Width = 360, Height = 160, StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        };
        var l = new Label { Text = label, Left = 12, Top = 12, Width = 320 };
        var t = new TextBox { Left = 12, Top = 36, Width = 320, UseSystemPasswordChar = password };
        var ok = new Button { Text = "OK", Left = 252, Top = 70, DialogResult = DialogResult.OK };
        f.Controls.AddRange(new Control[] { l, t, ok });
        f.AcceptButton = ok;
        return f.ShowDialog() == DialogResult.OK ? t.Text : null;
    }
}
