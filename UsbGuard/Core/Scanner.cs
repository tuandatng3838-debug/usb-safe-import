using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UsbGuard.Core;

/// <summary>Lớp 2a: quét heuristic + hash + (tuỳ chọn) VirusTotal.</summary>
public class Scanner
{
    const string EicarSig = "EICAR-STANDARD-ANTIVIRUS-TEST-FILE";

    static readonly HashSet<string> DangerExt = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".scr", ".bat", ".cmd", ".com", ".pif", ".js", ".jse", ".vbs", ".vbe", ".wsf", ".hta",
          ".ps1", ".jar", ".msi", ".dll", ".sys", ".reg", ".inf" };

    static readonly HashSet<string> MacroExt = new(StringComparer.OrdinalIgnoreCase)
        { ".docm", ".xlsm", ".pptm", ".doc", ".xls", ".ppt" };

    static readonly HttpClient Http = new();

    public string? VtKey { get; set; }

    public Task<List<ScanResult>> ScanAsync(string root, IProgress<string>? progress, CancellationToken ct) =>
        Task.Run(async () =>
        {
            var results = new List<ScanResult>();
            var opts = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = 0 // gồm cả file ẩn/hệ thống
            };
            int vtBudget = 4; // VirusTotal free: 4 request/phút

            foreach (var path in Directory.EnumerateFiles(root, "*", opts))
            {
                ct.ThrowIfCancellationRequested();
                ScanResult r;
                try { r = Analyze(path); }
                catch (Exception ex) { r = new ScanResult(path, "", Verdict.Suspicious, "Không đọc được: " + ex.Message); }

                if (r.Verdict != Verdict.Safe && r.Sha256 != "" && vtBudget > 0 && !string.IsNullOrWhiteSpace(VtKey))
                {
                    vtBudget--;
                    int? mal = await VirusTotalAsync(r.Sha256);
                    if (mal is > 0)
                        r = r with { Verdict = Verdict.Dangerous, Reason = $"{r.Reason}; VirusTotal: {mal} engine báo độc hại" };
                }
                results.Add(r);
                progress?.Report($"[{r.Verdict}] {Path.GetFileName(path)}");
            }
            return results;
        }, ct);

    ScanResult Analyze(string path)
    {
        var fi = new FileInfo(path);
        string name = fi.Name.ToLowerInvariant();
        string ext = fi.Extension.ToLowerInvariant();
        string hash = Sha256(path);

        if (fi.Length < 2048 && File.ReadAllText(path, Encoding.ASCII).Contains(EicarSig))
            return new(path, hash, Verdict.Dangerous, "Khớp chữ ký EICAR (file thử virus)");

        if (Regex.IsMatch(name, @"\.(pdf|docx?|xlsx?|pptx?|txt|jpe?g|png|mp3|mp4|zip|rar)\.(exe|scr|bat|cmd|com|js|vbs|lnk|pif)$"))
            return new(path, hash, Verdict.Dangerous, "Đuôi kép giả mạo (vd: baocao.pdf.exe)");

        if (ext == ".lnk")
        {
            string text = Encoding.Latin1.GetString(File.ReadAllBytes(path)).ToLowerInvariant();
            if (Regex.IsMatch(text, "cmd\\.exe|powershell|wscript|cscript|mshta"))
                return new(path, hash, Verdict.Dangerous, "Shortcut gọi trình thực thi (dấu hiệu shortcut virus)");
            return new(path, hash, Verdict.Suspicious, "File shortcut trên USB");
        }

        if (DangerExt.Contains(ext))
            return new(path, hash, Verdict.Suspicious, $"File thực thi/script ({ext})");

        if (MacroExt.Contains(ext))
            return new(path, hash, Verdict.Suspicious, "Định dạng Office có thể chứa macro");

        if (ext is ".docx" or ".xlsx" or ".pptx" && HasVbaPart(path))
            return new(path, hash, Verdict.Suspicious, "Office chứa vbaProject.bin (macro ẩn)");

        return new(path, hash, Verdict.Safe, "Không phát hiện dấu hiệu bất thường");
    }

    static bool HasVbaPart(string path)
    {
        try
        {
            using var z = ZipFile.OpenRead(path);
            return z.Entries.Any(e => e.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    static string Sha256(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    async Task<int?> VirusTotalAsync(string sha256)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://www.virustotal.com/api/v3/files/{sha256}");
            req.Headers.Add("x-apikey", VtKey);
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null; // 404 = VT chưa từng thấy file này
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            return doc.RootElement.GetProperty("data").GetProperty("attributes")
                      .GetProperty("last_analysis_stats").GetProperty("malicious").GetInt32();
        }
        catch { return null; }
    }
}
