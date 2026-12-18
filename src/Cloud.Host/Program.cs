using System.Security.Cryptography;
using Cloud.Core.Devices;
using Cloud.Server;

// Temporary console front end for the server, until the Avalonia window exists.
var data = Argument("--data")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cloud");
var port = int.TryParse(Argument("--port"), out var value) ? value : 5443;

await using var server = await CloudServer.StartAsync(new CloudServerOptions(data, port));
var devices = server.Devices;
var shown = new List<Guid>();

Console.WriteLine($"un-cloud запущен, порт {server.Port}. Данные: {data}");
Console.WriteLine($"Отпечаток сертификата (SHA-256): {server.Certificate.GetCertHashString(HashAlgorithmName.SHA256)}");
devices.Changed += () =>
{
    foreach (var view in devices.List().Where(v => v.Status == DeviceStatus.WaitingForApproval && !shown.Contains(v.Device.Id)))
        Console.WriteLine($"\n>>> Новое устройство «{view.Device.DisplayName}», код {view.Device.ConfirmationCode}. Введите list, затем approve N или reject N.");
};
Help();

// Read commands on a separate thread, so that Ctrl+C can end the process while ReadLine waits.
var quit = new TaskCompletionSource();
new Thread(ReadCommands) { IsBackground = true }.Start();
await Task.WhenAny(server.WaitForShutdownAsync(), quit.Task);
return;

void ReadCommands()
{
    while (Console.ReadLine() is { } line)
    {
        var parts = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) continue;
        switch (parts[0].ToLowerInvariant())
        {
            case "pair":
                var (link, expires) = server.CreatePairingLink();
                Console.WriteLine($"Откройте на телефоне (одноразовая ссылка, до {expires.LocalDateTime:T}):\n{link}");
                break;
            case "list":
                List();
                break;
            case "approve": OnDevice(parts, id => devices.Approve(id)); break;
            case "reject" or "remove": OnDevice(parts, id => devices.Remove(id)); break;
            case "disconnect": OnDevice(parts, id => devices.Disconnect(id)); break;
            case "rename": OnDevice(parts, id => devices.Rename(id, parts.Length > 2 ? parts[2] : null)); break;
            case "info": OnDevice(parts, Info); break;
            case "quit": quit.SetResult(); return;
            default: Help(); break;
        }
    }
    // Input closed (running without a terminal): keep serving until stopped.
}

string? Argument(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

void Help() => Console.WriteLine(
    "Команды: pair · list · approve N · reject N · rename N имя · info N · disconnect N · remove N · quit");

void List()
{
    var all = devices.List();
    shown.Clear();
    if (all.Count == 0) Console.WriteLine("Устройств нет. Команда pair создаст ссылку для подключения.");
    foreach (var view in all)
    {
        shown.Add(view.Device.Id);
        var d = view.Device;
        Console.WriteLine($"{shown.Count}. {d.DisplayName} | {d.Kind} | {d.OperatingSystem} | {d.IpAddress} | {view.Status}");
    }
}

void OnDevice(string[] parts, Func<Guid, bool> action)
{
    var valid = parts.Length > 1 && int.TryParse(parts[1], out var number) && number >= 1 && number <= shown.Count;
    Console.WriteLine(valid && action(shown[int.Parse(parts[1]) - 1]) ? "Готово." : "Не выполнено. Проверьте номер из list.");
}

bool Info(Guid id)
{
    if (devices.Find(id) is not { } view) return false;
    var d = view.Device;
    Console.WriteLine($"""
        Название:            {d.DisplayName}
        Системное название:  {d.SystemName}
        Тип / ОС:            {d.Kind} / {d.OperatingSystem}
        IP:                  {d.IpAddress}
        Статус:              {view.Status}
        Добавлено:           {d.CreatedAt.LocalDateTime:g}
        Последняя активность:{d.LastActivity.LocalDateTime:g}
        """);
    return true;
}
