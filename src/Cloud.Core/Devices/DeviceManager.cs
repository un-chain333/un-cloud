using Cloud.Core.Security;

namespace Cloud.Core.Devices;

/// <summary>Single source of truth for paired devices. Thread safe.</summary>
public sealed class DeviceManager
{
    public const int MaxNameLength = 60;
    public const int MaxPending = 5;
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly IDeviceRepository _repository;
    private readonly TimeProvider _time;
    private readonly Dictionary<Guid, Device> _devices;
    private readonly Dictionary<Guid, int> _connections = [];

    public DeviceManager(IDeviceRepository repository, TimeProvider? time = null)
    {
        _repository = repository;
        _time = time ?? TimeProvider.System;
        _devices = repository.Load().ToDictionary(device => device.Id);
    }

    /// <summary>Raised after any change a list of devices would show.</summary>
    public event Action? Changed;

    /// <summary>Raised when a device must lose its live connections.</summary>
    public event Action<Guid>? AccessWithdrawn;

    public IReadOnlyList<DeviceView> List()
    {
        lock (_gate)
        {
            DropExpiredPending();
            return [.. _devices.Values.OrderBy(d => d.CreatedAt).Select(d => new DeviceView(d, StatusOf(d)))];
        }
    }

    public DeviceView? Find(Guid id) => List().FirstOrDefault(view => view.Device.Id == id);

    public (Device Device, string Secret) AddPending(string name, DeviceKind kind, string os, string ip)
    {
        var secret = Secrets.NewToken();
        Device device;
        lock (_gate)
        {
            DropExpiredPending();
            if (_devices.Values.Count(d => !d.Approved) >= MaxPending)
                throw new InvalidOperationException("Too many devices are waiting for approval.");

            var now = _time.GetUtcNow();
            device = new Device
            {
                Id = Guid.NewGuid(),
                SystemName = CleanName(name) ?? "Unknown device",
                Kind = kind,
                OperatingSystem = os,
                IpAddress = ip,
                CredentialHash = Secrets.Hash(secret),
                ConfirmationCode = Secrets.NewConfirmationCode(),
                Approved = false,
                CreatedAt = now,
                LastActivity = now,
            };
            _devices.Add(device.Id, device);
            Save();
        }
        Changed?.Invoke();
        return (device, secret);
    }

    /// <summary>Returns the device that owns this credential, approved or not.</summary>
    public Device? Authenticate(Guid id, string secret)
    {
        lock (_gate)
        {
            DropExpiredPending();
            return _devices.TryGetValue(id, out var device) && Secrets.Matches(secret, device.CredentialHash)
                ? device
                : null;
        }
    }

    public bool Approve(Guid id) => Update(id, d => d.Approved ? null : d with { Approved = true });

    /// <summary>Renames for display only. An empty name restores the system name.</summary>
    public bool Rename(Guid id, string? name)
    {
        var cleaned = CleanName(name);
        return Update(id, d => d with { CustomName = cleaned });
    }

    public bool Disconnect(Guid id)
    {
        if (!Update(id, d => d.Approved ? d with { Disconnected = true } : null)) return false;
        AccessWithdrawn?.Invoke(id);
        return true;
    }

    public bool Reconnect(Guid id) => Update(id, d => d with { Disconnected = false });

    /// <summary>Forgets the device and revokes its credential. Also used to reject a request.</summary>
    public bool Remove(Guid id)
    {
        lock (_gate)
        {
            if (!_devices.Remove(id)) return false;
            _connections.Remove(id);
            Save();
        }
        AccessWithdrawn?.Invoke(id);
        Changed?.Invoke();
        return true;
    }

    public void ConnectionOpened(Guid id, string ip)
    {
        lock (_gate)
        {
            if (!_devices.TryGetValue(id, out var device)) return;
            _connections[id] = _connections.GetValueOrDefault(id) + 1;
            _devices[id] = device with { IpAddress = ip, LastActivity = _time.GetUtcNow() };
            Save();
        }
        Changed?.Invoke();
    }

    public void ConnectionClosed(Guid id)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(id, out var count)) return;
            if (count > 1) _connections[id] = count - 1;
            else _connections.Remove(id);
            if (_devices.TryGetValue(id, out var device))
            {
                _devices[id] = device with { LastActivity = _time.GetUtcNow() };
                Save();
            }
        }
        Changed?.Invoke();
    }

    private bool Update(Guid id, Func<Device, Device?> change)
    {
        lock (_gate)
        {
            DropExpiredPending();
            if (!_devices.TryGetValue(id, out var device) || change(device) is not { } updated) return false;
            _devices[id] = updated;
            Save();
        }
        Changed?.Invoke();
        return true;
    }

    private DeviceStatus StatusOf(Device device) =>
        !device.Approved ? DeviceStatus.WaitingForApproval
        : !device.Disconnected && _connections.ContainsKey(device.Id) ? DeviceStatus.Online
        : DeviceStatus.Offline;

    private void DropExpiredPending()
    {
        var limit = _time.GetUtcNow() - PendingLifetime;
        var expired = _devices.Values.Where(d => !d.Approved && d.CreatedAt <= limit).Select(d => d.Id).ToList();
        if (expired.Count == 0) return;
        foreach (var id in expired) _devices.Remove(id);
        Save();
    }

    private void Save() => _repository.Save([.. _devices.Values]);

    private static string? CleanName(string? name)
    {
        var cleaned = new string([.. (name ?? "").Where(c => !char.IsControl(c))]).Trim();
        if (cleaned.Length > MaxNameLength) cleaned = cleaned[..MaxNameLength].TrimEnd();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
