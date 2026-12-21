using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Cloud.Core.Devices;
using Cloud.Core.Files;
using Cloud.Core.Pairing;
using Cloud.Core.Texts;
using Cloud.Server.Network;
using Cloud.Server.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cloud.Server;

public sealed record CloudServerOptions(string DataDirectory, int Port = 5443, string? FilesDirectory = null);

public sealed record PairRequest(string? Token, string? Name);

/// <summary>The local HTTPS server. The desktop app and the console host both embed it.</summary>
public sealed class CloudServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly PairingService _pairing;

    private CloudServer(WebApplication app, DeviceManager devices, PairingService pairing, X509Certificate2 certificate, int port)
    {
        _app = app;
        _pairing = pairing;
        Devices = devices;
        Certificate = certificate;
        Port = port;
    }

    public DeviceManager Devices { get; }
    public FileStorage Files { get; private init; } = null!;
    public TextStorage Texts { get; private init; } = null!;
    public X509Certificate2 Certificate { get; }
    public int Port { get; }

    /// <summary>Creates a one-time link for a new device. The token sits in the fragment, so it is never sent in a URL or logged.</summary>
    public (Uri Link, DateTimeOffset ExpiresAt) CreatePairingLink()
    {
        var ticket = _pairing.Issue();
        var host = LocalNetwork.Addresses().FirstOrDefault() ?? IPAddress.Loopback;
        return (new Uri($"https://{host}:{Port}/#pair={ticket.Token}"), ticket.ExpiresAt);
    }

    /// <summary>The plain address of the page, with no token, for a phone that is already paired.</summary>
    public Uri OpenLink()
    {
        var host = LocalNetwork.Addresses().FirstOrDefault() ?? IPAddress.Loopback;
        return new Uri($"https://{host}:{Port}/");
    }

    /// <summary>Completes when the process is asked to stop (Ctrl+C, SIGTERM).</summary>
    public Task WaitForShutdownAsync() => _app.WaitForShutdownAsync();

    public static string RemoteIp(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress ?? IPAddress.None;
        return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
    }

    public static async Task<CloudServer> StartAsync(CloudServerOptions options, TimeProvider? time = null)
    {
        var certificate = CertificateStore.LoadOrCreate(options.DataDirectory, LocalNetwork.Addresses());
        var devices = new DeviceManager(new JsonDeviceRepository(Path.Combine(options.DataDirectory, "devices.json")), time);
        var pairing = new PairingService(time);
        var storage = new FileStorage(options.FilesDirectory ?? Path.Combine(options.DataDirectory, "files"));
        var texts = new TextStorage(Path.Combine(options.DataDirectory, "texts.json"), time);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = 16 * 1024;
            kestrel.ListenAnyIP(options.Port, listen => listen.UseHttps(certificate));
        });
        builder.Services.AddSingleton(devices);
        builder.Services.AddSingleton<ConnectionRegistry>();
        builder.Services.AddSignalR();
        builder.Services.AddRateLimiter(limits =>
        {
            limits.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limits.AddPolicy("pairing", context => RateLimitPartition.GetFixedWindowLimiter(
                RemoteIp(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
        });

        var app = builder.Build();
        app.Use(Guard);
        app.UseRateLimiter();

        var files = new PhysicalFileProvider(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files });

        MapApi(app, devices, pairing);
        FileEndpoints.Map(app, devices, storage);
        TextEndpoints.Map(app, devices, texts);
        app.MapHub<CloudHub>("/hubs/cloud");

        var hub = app.Services.GetRequiredService<IHubContext<CloudHub>>();
        var registry = app.Services.GetRequiredService<ConnectionRegistry>();
        devices.Changed += () => _ = hub.Clients.Group(CloudHub.ApprovedGroup).SendAsync("devicesChanged");
        devices.AccessWithdrawn += registry.Abort;
        storage.Changed += () => _ = hub.Clients.Group(CloudHub.ApprovedGroup).SendAsync("filesChanged");
        texts.Changed += () => _ = hub.Clients.Group(CloudHub.ApprovedGroup).SendAsync("textsChanged");

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new CloudServer(app, devices, pairing, certificate, new Uri(address.Replace("[::]", "localhost")).Port) { Files = storage, Texts = texts };
    }

    /// <summary>Rejects callers outside the local network, DNS rebinding and cross-site writes.</summary>
    private static Task Guard(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        var remote = context.Connection.RemoteIpAddress;
        if (remote is null || !LocalNetwork.IsPrivate(remote) || !IsOwnHost(request.Host.Host))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        var origin = request.Headers.Origin.ToString();
        if (!HttpMethods.IsGet(request.Method) && origin.Length > 0 && origin != $"https://{request.Host}")
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers.CacheControl = "no-store";
        return next(context);
    }

    private static bool IsOwnHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.Equals(Dns.GetHostName(), StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host.Trim('[', ']'), out var address)
            && (IPAddress.IsLoopback(address) || LocalNetwork.Addresses().Contains(address)));

    private static void MapApi(WebApplication app, DeviceManager devices, PairingService pairing)
    {
        app.MapPost("/api/pair", (PairRequest body, HttpContext context) =>
        {
            if (!pairing.TryConsume(body.Token))
                return Results.Json(new { error = "invalid_token" }, statusCode: StatusCodes.Status401Unauthorized);

            var (kind, os) = UserAgent.Describe(context.Request.Headers.UserAgent.ToString());
            try
            {
                var (device, secret) = devices.AddPending(body.Name ?? "", kind, os, RemoteIp(context));
                DeviceAuth.SignIn(context, device.Id, secret);
                return Results.Ok(new { code = device.ConfirmationCode });
            }
            catch (InvalidOperationException)
            {
                return Results.Json(new { error = "too_many_pending" }, statusCode: StatusCodes.Status429TooManyRequests);
            }
        }).RequireRateLimiting("pairing");

        app.MapGet("/api/me", (HttpContext context) =>
        {
            if (DeviceAuth.Current(context, devices) is not { } device) return Results.Unauthorized();
            var state = !device.Approved ? "pending" : device.Disconnected ? "disconnected" : "approved";
            return Results.Ok(new { id = device.Id, name = device.DisplayName, state, code = device.ConfirmationCode });
        });

        app.MapPost("/api/reconnect", (HttpContext context) =>
        {
            if (DeviceAuth.Current(context, devices) is not { Approved: true } device) return Results.Unauthorized();
            devices.Reconnect(device.Id);
            return Results.NoContent();
        });

        app.MapGet("/api/devices", (HttpContext context) =>
        {
            if (DeviceAuth.Current(context, devices) is not { Approved: true, Disconnected: false })
                return Results.Unauthorized();
            return Results.Ok(devices.List().Where(v => v.Device.Approved).Select(v => new
            {
                id = v.Device.Id,
                name = v.Device.DisplayName,
                systemName = v.Device.SystemName,
                kind = v.Device.Kind.ToString(),
                os = v.Device.OperatingSystem,
                ip = v.Device.IpAddress,
                status = v.Status.ToString(),
                lastActivity = v.Device.LastActivity,
            }));
        });
    }

    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await _app.StopAsync(timeout.Token);
        await _app.DisposeAsync();
        Certificate.Dispose();
    }
}
