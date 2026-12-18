using Cloud.Core.Devices;

namespace Cloud.Server.Web;

public static class UserAgent
{
    public static (DeviceKind Kind, string Os) Describe(string agent)
    {
        bool Has(string text) => agent.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("iPad")) return (DeviceKind.Tablet, "iPadOS");
        if (Has("iPhone")) return (DeviceKind.Phone, "iOS");
        if (Has("Android")) return (Has("Mobile") ? DeviceKind.Phone : DeviceKind.Tablet, "Android");
        if (Has("Windows")) return (DeviceKind.Computer, "Windows");
        if (Has("Mac OS X")) return (DeviceKind.Computer, "macOS");
        if (Has("Linux")) return (DeviceKind.Computer, "Linux");
        return (DeviceKind.Computer, "Unknown");
    }
}
