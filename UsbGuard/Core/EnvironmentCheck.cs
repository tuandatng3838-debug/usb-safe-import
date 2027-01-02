using System.Text;

namespace UsbGuard.Core;

public enum CheckState { Pass, Warn, Fail }

public sealed record CheckItem(string Id, string Title, CheckState State, string Detail);

/// <summary>Kết quả đo của máy hiện tại. Tách khỏi Windows API để kiểm thử được.</summary>
public sealed record EnvironmentSnapshot(
    Version OsVersion,
    string Architecture,
    string? EditionId,
    bool SandboxInstalled,
    bool DefenderFound,
    bool WorkerFilesPresent,
    bool WorkerRuntimeFound,
    bool DataFoldersWritable);

public sealed class EnvironmentReport
{
    internal EnvironmentReport(IReadOnlyList<CheckItem> items) => Items = items;

    public IReadOnlyList<CheckItem> Items { get; }

    public bool HasIssues => Items.Any(item => item.State != CheckState.Pass);
    public bool HasFailures => Items.Any(item => item.State == CheckState.Fail);

    /// <summary>Chỉ khi Windows Sandbox sẵn sàng thì mới cho mở tệp. Không có Sandbox thì không mở.</summary>
    public bool SandboxReady => Items.Any(item => item.Id == "sandbox" && item.State == CheckState.Pass);

    public string ToText()
    {
        var text = new StringBuilder();
        foreach (var item in Items)
        {
            string mark = item.State switch { CheckState.Pass => "[Đạt]", CheckState.Warn => "[Lưu ý]", _ => "[Lỗi]" };
            text.Append(mark).Append(' ').Append(item.Title).Append(": ").AppendLine(item.Detail);
        }
        return text.ToString().TrimEnd();
    }
}

public static class EnvironmentCheck
{
    public const int MinimumBuild = 19041;

    public static EnvironmentReport Evaluate(EnvironmentSnapshot snapshot)
    {
        bool home = snapshot.EditionId?.StartsWith("Core", StringComparison.OrdinalIgnoreCase) == true;
        var items = new List<CheckItem>
        {
            snapshot.OsVersion.Build >= MinimumBuild
                ? new("os", "Phiên bản Windows", CheckState.Pass, $"Build {snapshot.OsVersion.Build}.")
                : new("os", "Phiên bản Windows", CheckState.Fail,
                    $"Cần Windows 10 bản 2004 (build {MinimumBuild}) trở lên. Máy này là build {snapshot.OsVersion.Build}."),

            snapshot.Architecture.Equals("X64", StringComparison.OrdinalIgnoreCase)
                ? new("arch", "Kiến trúc CPU", CheckState.Pass, "x64.")
                : new("arch", "Kiến trúc CPU", CheckState.Warn,
                    $"Mới kiểm chứng trên x64. Máy này là {snapshot.Architecture}."),

            snapshot.SandboxInstalled
                ? new("sandbox", "Windows Sandbox", CheckState.Pass, "Đã bật.")
                : new("sandbox", "Windows Sandbox", CheckState.Fail, home
                    ? "Windows Home không có Windows Sandbox nên không mở được tệp. Vẫn kiểm tra tệp, xem lịch sử và xuất báo cáo PDF được."
                    : "Chưa xác nhận tính năng đã bật. Bật Windows Sandbox trong Windows Features và bật ảo hóa trong BIOS, rồi khởi động lại. Chưa bật thì không mở được tệp."),

            snapshot.DefenderFound
                ? new("defender", "Microsoft Defender", CheckState.Pass, "Tìm thấy MpCmdRun.exe.")
                : new("defender", "Microsoft Defender", CheckState.Fail,
                    "Không tìm thấy MpCmdRun.exe. Có thể máy dùng antivirus khác hoặc đã gỡ Defender. Mọi tệp sẽ có trạng thái Không thể mở."),

            WorkerItem(snapshot),

            snapshot.DataFoldersWritable
                ? new("data", "Thư mục dữ liệu", CheckState.Pass, "Ghi được.")
                : new("data", "Thư mục dữ liệu", CheckState.Fail,
                    "Không ghi được vào %LocalAppData%\\UsbGuard hoặc %UserProfile%\\UsbSafeImportViews. Kiểm tra quyền thư mục của tài khoản này.")
        };
        return new EnvironmentReport(items);
    }

    static CheckItem WorkerItem(EnvironmentSnapshot snapshot)
    {
        if (!snapshot.WorkerFilesPresent)
            return new("worker", "Worker", CheckState.Fail,
                "Thiếu tệp trong thư mục Worker cạnh UsbGuard.exe. Giải nén lại toàn bộ gói ứng dụng.");
        if (!snapshot.WorkerRuntimeFound)
            return new("worker", "Worker", CheckState.Fail,
                "Không tìm thấy dotnet.exe của .NET 8 cho Worker. Cài .NET 8 Desktop Runtime x64.");
        return new("worker", "Worker", CheckState.Pass, "Đủ tệp và có .NET runtime.");
    }
}
