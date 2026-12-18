namespace Cloud.Core.Devices;

public enum DeviceKind { Phone, Tablet, Computer }

public enum DeviceStatus { WaitingForApproval, Online, Offline }

/// <summary>A paired device as it is persisted.</summary>
public sealed record Device
{
    public required Guid Id { get; init; }
    /// <summary>The name the device reported itself. Never changed by renaming.</summary>
    public required string SystemName { get; init; }
    public string? CustomName { get; init; }
    public required DeviceKind Kind { get; init; }
    public required string OperatingSystem { get; init; }
    public required string IpAddress { get; init; }
    public required string CredentialHash { get; init; }
    public required string ConfirmationCode { get; init; }
    public required bool Approved { get; init; }
    public bool Disconnected { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset LastActivity { get; init; }

    public string DisplayName => CustomName ?? SystemName;
}

/// <summary>A device together with its live status.</summary>
public sealed record DeviceView(Device Device, DeviceStatus Status);
