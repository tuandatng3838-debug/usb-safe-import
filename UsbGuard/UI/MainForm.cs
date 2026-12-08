using UsbGuard.Core;

namespace UsbGuard.UI;

public partial class MainForm : Form
{
    readonly Database _db = new();
    readonly Authenticator _auth;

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

    public MainForm()
    {
        _auth = new Authenticator(_db);
        _deviceTrust = new DeviceTrustStore(Path.Combine(AppPaths.Root, "usbguard.db"));
        Text = "USB Guard - kiểm soát và mở file USB an toàn";
        Width = 980; Height = 640; StartPosition = FormStartPosition.CenterScreen;

        tabs.TabPages.Add(BuildDevicesTab());
        tabs.TabPages.Add(BuildResultsTab());
        tabs.TabPages.Add(BuildHistoryTab());
        tabs.TabPages.Add(BuildSettingsTab());
        Controls.Add(tabs);
        Controls.Add(txtLog);

        Shown += async (_, _) => await StartMonitoringAsync();
        FormClosing += (_, _) => StopDeviceMonitoring();
    }

    // ---------------- UI ----------------
    static ListView MakeList(params string[] cols)
    {
        var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
        foreach (var c in cols) lv.Columns.Add(c, c == "SHA-256" ? 220 : 160);
        return lv;
    }

    TabPage BuildResultsTab()
    {
        var tab = new TabPage("Kết quả quét");
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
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

        var policyStatus = new Label { Text = "Chính sách Windows do quản trị viên thiết lập ngoài ứng dụng.", AutoSize = true };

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
            policyStatus, new Label { Text = "Xác thực (Lớp 0):", AutoSize = true, Padding = new Padding(0, 12, 0, 0) },
            cmbAuth, btnPwd, new Label { Text = "VirusTotal (tuỳ chọn):", AutoSize = true, Padding = new Padding(0, 12, 0, 0) },
            txtVt, btnVt
        });
        tab.Controls.Add(p);
        return tab;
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
