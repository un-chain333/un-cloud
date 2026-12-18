namespace Cloud.Core.Devices;

public interface IDeviceRepository
{
    IReadOnlyList<Device> Load();
    void Save(IReadOnlyList<Device> devices);
}
