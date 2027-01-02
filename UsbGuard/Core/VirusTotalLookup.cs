using System.Net;
using System.Text.Json;

namespace UsbGuard.Core;

public sealed class VirusTotalLookup
{
    internal const string Name = "virustotal/v1";
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        MaxResponseContentBufferSize = 2 * 1024 * 1024
    };

    readonly string? apiKey;
    readonly HttpClient http;

    VirusTotalLookup(string? apiKey, HttpClient http)
    {
        this.apiKey = apiKey;
        this.http = http;
    }

    internal static VirusTotalLookup? FromSettings(string? mode, string? apiKey, HttpClient? client = null) =>
        mode == "on" ? new VirusTotalLookup(apiKey?.Trim(), client ?? Client) : null;

    internal async Task<ScanOutcome> LookupAsync(string sha256, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Any(char.IsControl))
            return new(ScanStatus.Unavailable, "API key chưa được cấu hình hoặc không hợp lệ.");
        if (sha256.Length != 64 || !sha256.All(char.IsAsciiHexDigit))
            return new(ScanStatus.Error, "SHA-256 đầu vào không hợp lệ.");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://www.virustotal.com/api/v3/files/{sha256.ToLowerInvariant()}");
        try
        {
            request.Headers.Add("x-apikey", apiKey);
            using var response = await http.SendAsync(request, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new(ScanStatus.Unavailable, "Chưa có báo cáo cho SHA-256 này.");
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new(ScanStatus.Unavailable, "VirusTotal từ chối quyền tra cứu.");
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return new(ScanStatus.Unavailable, "VirusTotal đang giới hạn truy vấn.");
            if (!response.IsSuccessStatusCode)
                return new(ScanStatus.Error, "VirusTotal trả về lỗi HTTP.");

            await using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var report = await JsonDocument.ParseAsync(body, cancellationToken: deadline.Token).ConfigureAwait(false);
            var file = report.RootElement.GetProperty("data");
            if (file.GetProperty("type").GetString() != "file" ||
                !string.Equals(file.GetProperty("id").GetString(), sha256, StringComparison.OrdinalIgnoreCase))
                return new(ScanStatus.Unavailable, "VirusTotal không trả báo cáo cho đúng SHA-256.");

            var stats = file.GetProperty("attributes").GetProperty("last_analysis_stats");
            int malicious = stats.GetProperty("malicious").GetInt32();
            int suspicious = stats.GetProperty("suspicious").GetInt32();
            if (malicious < 0 || suspicious < 0)
                return new(ScanStatus.Error, "VirusTotal trả thống kê không hợp lệ.");
            if (malicious > 0 || suspicious > 0)
                return new(ScanStatus.Detected, "Báo cáo VirusTotal đánh dấu tệp đáng ngờ hoặc độc hại.");
            int harmless = stats.GetProperty("harmless").GetInt32();
            int undetected = stats.GetProperty("undetected").GetInt32();
            if (harmless < 0 || undetected < 0)
                return new(ScanStatus.Error, "VirusTotal trả thống kê không hợp lệ.");
            return harmless > 0 || undetected > 0 ? new(ScanStatus.NoDetection) :
                new(ScanStatus.Unavailable, "Báo cáo chưa có kết quả phân tích dùng được.");
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(ScanStatus.TimedOut, "VirusTotal vượt thời gian tra cứu.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return new(ScanStatus.Error, "Không nhận được báo cáo VirusTotal.");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return new(ScanStatus.Error, "Không đọc được báo cáo VirusTotal.");
        }
    }
}
