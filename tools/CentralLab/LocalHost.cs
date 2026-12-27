using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;

internal sealed class LocalHost : IAsyncDisposable
{
    private const int MaxBody = 8192;
    private static readonly PasswordHasher<string> ViewerHasher = new();
    private readonly WebApplication app;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HttpClient backend;
    private readonly LabApi api;
    private TimeSpan clockOffset;
    private bool disposed;

    private LabTls? tls;

    private LocalHost(WebApplication app, LabApi api)
    {
        this.app = app;
        this.api = api;
        backend = new HttpClient(api, disposeHandler: false);
    }

    internal Uri Origin { get; private set; } = null!;

    internal static async Task<LocalHost> StartAsync(string databasePath, bool create, int port = 0,
        TimeSpan clockOffset = default, LabTls? tls = null)
    {
        if (port is < 0 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        tls?.Validate();
        var address = tls?.Address ?? IPAddress.Loopback;
        LabApi api = new(databasePath, DateTime.UtcNow + clockOffset, create, tls);
        WebApplication? app = null;
        LocalHost? host = null;
        try
        {
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
            if (tls is not null)
                builder.WebHost.UseKestrelHttpsConfiguration();
            builder.Logging.ClearProviders();
            builder.WebHost.UseKestrel(options =>
            {
                options.AddServerHeader = false;
                options.Limits.MaxRequestBodySize = MaxBody;
                if (tls is null)
                    options.Listen(address, port);
                else
                    options.Listen(address, port, listen => listen.UseHttps(tls.Certificate));
            });

            app = builder.Build();
            host = new LocalHost(app, api) { clockOffset = clockOffset, tls = tls };
            app.Run(host.HandleAsync);
            await app.StartAsync();

            var url = app.Urls.FirstOrDefault()
                ?? throw new InvalidOperationException("Kestrel did not report a bound address.");
            var uri = new Uri(url);
            if (uri.Host != address.ToString() || uri.Port <= 0)
                throw new InvalidOperationException("Kestrel bound an unexpected address.");

            host.Origin = uri;
            return host;
        }
        catch
        {
            if (host is not null)
                await host.DisposeAsync();
            else
            {
                if (app is not null)
                    await app.DisposeAsync();
                api.Dispose();
            }
            throw;
        }
    }

    internal void Revoke(string machine)
    {
        gate.Wait();
        try
        {
            api.Revoke(machine);
        }
        finally
        {
            gate.Release();
        }
    }

    internal FleetRow[] Snapshot()
    {
        gate.Wait();
        try
        {
            api.SetTime(DateTime.UtcNow + clockOffset);
            return api.Snapshot();
        }
        finally
        {
            gate.Release();
        }
    }

    internal static HttpClient Client(Uri origin)
    {
        if (origin.Scheme != Uri.UriSchemeHttp || origin.Host != "127.0.0.1" ||
            origin.Port <= 0 || origin.UserInfo.Length != 0 || origin.Query.Length != 0 ||
            origin.Fragment.Length != 0 || origin.AbsolutePath != "/")
            throw new ArgumentException("Origin must be http://127.0.0.1:<port>/.", nameof(origin));

        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(4)
        };
        return new HttpClient(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(4) };
    }

    private async Task HandleAsync(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'";

        if (context.Request.Host.Value != $"{context.Connection.LocalIpAddress}:{context.Connection.LocalPort}")
        {
            await WriteStatus(context, HttpStatusCode.BadRequest);
            return;
        }

        var raw = context.Features.Get<IHttpRequestFeature>();
        string target = raw?.RawTarget ?? string.Empty;
        if (target.Length == 0 || target[0] != '/' || target.Contains('?') || target.Contains('#'))
        {
            await WriteStatus(context, HttpStatusCode.BadRequest);
            return;
        }

        if (context.Request.Headers.ContainsKey("Origin"))
        {
            await WriteStatus(context, HttpStatusCode.Forbidden);
            return;
        }

        string? authorization = null;
        if (context.Request.Headers.TryGetValue("Authorization", out var authValues))
        {
            if (authValues.Count != 1 || string.IsNullOrEmpty(authValues[0]))
            {
                await WriteStatus(context, HttpStatusCode.BadRequest);
                return;
            }
            authorization = authValues[0];
        }

        string method = context.Request.Method;
        bool dashboard = method == "GET" && target == "/dashboard";
        if (tls is not null && method == "GET" && target == "/health")
        {
            context.Response.StatusCode = 204;
            return;
        }
        bool viewer = false;
        if (dashboard && tls is not null && authorization is not null &&
            authorization.StartsWith("Basic ", StringComparison.Ordinal))
        {
            if (!VerifyViewer(authorization, tls.ViewerPasswordHash))
            {
                context.Response.Headers.WWWAuthenticate = "Basic realm=\"CentralLab\"";
                await WriteStatus(context, HttpStatusCode.Unauthorized);
                return;
            }
            viewer = true;
            authorization = null;
        }
        string? backendPath = dashboard ? LabApi.Fleet : AllowedPath(target);
        if (backendPath is null)
        {
            await WriteStatus(context, HttpStatusCode.NotFound);
            return;
        }

        // Kestrel enforces MaxBody, including chunked requests.
        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer, context.RequestAborted);
        byte[] body = buffer.ToArray();

        using var response = await DispatchAsync();
        context.Response.StatusCode = (int)response.StatusCode;
        if (dashboard && response.StatusCode == HttpStatusCode.Unauthorized)
            context.Response.Headers.WWWAuthenticate = "Basic realm=\"CentralLab\"";
        if (dashboard && response.StatusCode == HttpStatusCode.OK)
        {
            string snapshot = await response.Content.ReadAsStringAsync(context.RequestAborted);
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(DashboardHtml(snapshot, tls is not null), context.RequestAborted);
            return;
        }
        context.Response.ContentType = response.Content.Headers.ContentType?.ToString();
        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);

        async Task<HttpResponseMessage> DispatchAsync()
        {
            if (dashboard && tls is null &&
                authorization == "Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes("viewer:q3")))
                authorization = LabApi.Viewer;

            await gate.WaitAsync(context.RequestAborted);
            try
            {
                api.SetTime(DateTime.UtcNow + clockOffset);
                using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(LabApi.Origin + backendPath));
                if (viewer)
                    request.Options.Set(LabApi.Dashboard, true);
                else if (authorization is not null)
                    request.Headers.TryAddWithoutValidation("Authorization", authorization);
                if (body.Length > 0)
                    request.Content = new ByteArrayContent(body);
                return await backend.SendAsync(request, context.RequestAborted);
            }
            finally
            {
                gate.Release();
            }
        }
    }

    private static string? AllowedPath(string target) => target switch
    {
        LabApi.Enrollment or LabApi.Fleet => target,
        _ when target == LabApi.Heartbeat("A") || target == LabApi.Heartbeat("B") => target,
        _ when target == LabApi.Events("A") || target == LabApi.Events("B") => target,
        _ => null
    };

    private static bool VerifyViewer(string authorization, string hash)
    {
        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(authorization["Basic ".Length..]);
        }
        catch (FormatException)
        {
            return false;
        }
        string text = Encoding.UTF8.GetString(decoded);
        return text.StartsWith("viewer:", StringComparison.Ordinal) &&
            ViewerHasher.VerifyHashedPassword("viewer", hash, text["viewer:".Length..]) !=
                PasswordVerificationResult.Failed;
    }

    private static string DashboardHtml(string snapshot, bool live)
    {
        string encoded = WebUtility.HtmlEncode(Program.Dashboard(snapshot));
        return $$"""
            <!doctype html>
            <html lang="vi"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>CentralLab</title>
            <style>
            body { margin: 5vw; color: #152f40; background: #f3f7fa; font: 16px system-ui; }
            main { max-width: 72rem; margin: auto; }
            pre { background: white; border-left: 4px solid #117361; padding: 1.25rem;
                  line-height: 1.8; white-space: pre-wrap; overflow-wrap: anywhere; }
            </style></head>
            <body><main><p>CentralLab · {{(live ? "Q4 · PnP · Chỉ quan sát" : "Q3 · Dữ liệu giả lập")}}</p>
            <h1>Trạng thái máy và lịch sử USB</h1>
            <pre>{{encoded}}</pre>
            <p>Giờ UTC · Chỉ đọc · Tải lại để xem lần liên hệ mới nhất.</p>
            </main></body></html>
            """;
    }

    private static Task WriteStatus(HttpContext context, HttpStatusCode status)
    {
        context.Response.StatusCode = (int)status;
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
            return;
        disposed = true;
        await app.StopAsync();
        await app.DisposeAsync();
        backend.Dispose();
        api.Dispose();
        gate.Dispose();
    }
}
