using System.Collections.Concurrent;
using Cloud.Core.Devices;
using Microsoft.AspNetCore.SignalR;

namespace Cloud.Server.Web;

/// <summary>Live connections of approved devices, so access can be cut at once.</summary>
public sealed class ConnectionRegistry
{
    private readonly ConcurrentDictionary<string, (Guid Device, HubCallerContext Context)> _open = new();

    public void Add(Guid device, HubCallerContext context) => _open[context.ConnectionId] = (device, context);

    public bool Remove(string connectionId) => _open.TryRemove(connectionId, out _);

    public void Abort(Guid device)
    {
        foreach (var connection in _open.Values.Where(c => c.Device == device))
            connection.Context.Abort();
    }
}

/// <summary>Server-to-client only: tells devices that something changed.</summary>
public sealed class CloudHub(DeviceManager devices, ConnectionRegistry registry) : Hub
{
    public const string ApprovedGroup = "approved";

    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext()!;
        var device = DeviceAuth.Current(http, devices);
        if (device is not { Approved: true, Disconnected: false })
        {
            Context.Abort();
            return;
        }

        Context.Items["device"] = device.Id;
        registry.Add(device.Id, Context);
        await Groups.AddToGroupAsync(Context.ConnectionId, ApprovedGroup);
        devices.ConnectionOpened(device.Id, CloudServer.RemoteIp(http));

        // Access may have been withdrawn while this connection was being set up.
        if (devices.Find(device.Id) is not { Device.Disconnected: false }) Context.Abort();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (registry.Remove(Context.ConnectionId) && Context.Items["device"] is Guid id)
            devices.ConnectionClosed(id);
        return Task.CompletedTask;
    }
}
