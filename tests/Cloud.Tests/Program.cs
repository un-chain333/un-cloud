using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Cloud.Core.Devices;
using Cloud.Core.Files;
using Cloud.Core.Pairing;
using Cloud.Core.Sounds;
using Cloud.Core.Texts;
using Cloud.Server;
using Cloud.Server.Network;

// A dependency-free runner (xUnit needs NuGet). Exit code 1 on any failure.
var failures = 0;
var total = 0;
var root = Directory.CreateTempSubdirectory("cloud-tests-").FullName;

async Task Test(string name, Func<Task> body)
{
    total++;
    try { await body(); Console.WriteLine($"  ok    {name}"); }
    catch (Exception e) { failures++; Console.WriteLine($"  FAIL  {name}: {e.Message}"); }
}
static void Check(bool condition, string what)
{
    if (!condition) throw new InvalidOperationException(what);
}
string Fresh() => Path.Combine(root, Guid.NewGuid().ToString("N"), "devices.json");

await Test("pairing token works once", () =>
{
    var pairing = new PairingService();
    var ticket = pairing.Issue();
    Check(!pairing.TryConsume("wrong"), "wrong token accepted");
    Check(pairing.TryConsume(ticket.Token), "valid token rejected");
    Check(!pairing.TryConsume(ticket.Token), "token reused");
    return Task.CompletedTask;
});

await Test("pairing token expires and is replaced by a newer one", () =>
{
    var clock = new Clock();
    var pairing = new PairingService(clock);
    var first = pairing.Issue();
    var second = pairing.Issue();
    Check(!pairing.TryConsume(first.Token), "replaced token accepted");
    clock.Advance(PairingService.Lifetime);
    Check(!pairing.TryConsume(second.Token), "expired token accepted");
    return Task.CompletedTask;
});

await Test("rename and approval survive a restart; system name stays", () =>
{
    var path = Fresh();
    var devices = new DeviceManager(new JsonDeviceRepository(path));
    var (device, secret) = devices.AddPending("DESKTOP-123", DeviceKind.Computer, "Windows", "192.168.1.5");
    Check(devices.Approve(device.Id), "approve failed");
    Check(devices.Rename(device.Id, "  My Computer\n"), "rename failed");

    var reloaded = new DeviceManager(new JsonDeviceRepository(path));
    var view = reloaded.List().Single();
    Check(view.Device.DisplayName == "My Computer", "name lost");
    Check(view.Device.SystemName == "DESKTOP-123", "system name changed");
    Check(reloaded.Authenticate(device.Id, secret) is { Approved: true }, "credential lost");
    Check(!File.ReadAllText(path).Contains(secret), "secret stored in clear text");
    reloaded.Rename(device.Id, "   ");
    Check(reloaded.List().Single().Device.DisplayName == "DESKTOP-123", "empty name did not restore");
    return Task.CompletedTask;
});

await Test("unapproved requests expire and are limited", () =>
{
    var clock = new Clock();
    var devices = new DeviceManager(new JsonDeviceRepository(Fresh()), clock);
    for (var i = 0; i < DeviceManager.MaxPending; i++)
        devices.AddPending("p", DeviceKind.Phone, "iOS", "10.0.0.2");
    try { devices.AddPending("p", DeviceKind.Phone, "iOS", "10.0.0.2"); Check(false, "limit ignored"); }
    catch (InvalidOperationException e) when (e.Message.StartsWith("Too many")) { }
    clock.Advance(DeviceManager.PendingLifetime);
    Check(devices.List().Count == 0, "pending devices did not expire");
    return Task.CompletedTask;
});

await Test("only local addresses are allowed", () =>
{
    foreach (var ok in new[] { "127.0.0.1", "10.1.2.3", "172.31.0.1", "192.168.0.9", "169.254.1.1", "::1", "::ffff:192.168.0.2" })
        Check(LocalNetwork.IsPrivate(IPAddress.Parse(ok)), ok);
    foreach (var bad in new[] { "8.8.8.8", "172.32.0.1", "192.169.0.1", "::ffff:1.1.1.1", "2001:4860:4860::8888" })
        Check(!LocalNetwork.IsPrivate(IPAddress.Parse(bad)), bad);
    return Task.CompletedTask;
});

await Test("storage keeps inside its root and never overwrites", async () =>
{
    var files = new FileStorage(Path.Combine(root, "store"));
    files.CreateFolder("", "Documents");
    files.CreateFolder("Documents", "Work");
    var first = await files.AddAsync("Documents", "a.txt", new MemoryStream([1, 2, 3]));
    var second = await files.AddAsync("Documents", "a.txt", new MemoryStream([4]));
    Check(first == "Documents/a.txt" && second == "Documents/a (2).txt", second);
    foreach (var bad in new[] { "..", "../x", "Documents/../..", "C:", "a\\b", "CON", "nul.txt" })
    {
        try { files.List(bad); Check(false, "accepted " + bad); }
        catch (ArgumentException) { }
    }
    try { files.Delete(""); Check(false, "deleted the root"); } catch (ArgumentException) { }
    try { files.Move("Documents", "Documents/Work"); Check(false, "moved into itself"); } catch (IOException) { }
    try { files.Rename(second, "a.txt"); Check(false, "overwrote"); } catch (IOException) { }
    Check(files.Copy("Documents", "") == "Documents (2)", "copy name");
    Check(files.Move(first, "Documents/Work") == "Documents/Work/a.txt", "move");
    Check(files.Search("a.t").Count == 2, "search");
    files.Delete("Documents (2)");
    Check(files.List().Count == 1, "delete");
});

await Test("every sound renders in every theme, and settings persist", () =>
{
    foreach (var theme in Enum.GetValues<SoundTheme>())
        foreach (var sound in Enum.GetValues<UiSound>())
        {
            var wav = SoundSynth.Render(sound, theme, 100);
            var peak = 0;
            for (var i = 44; i < wav.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(wav, i)));
            Check(peak is > 500 and < 32767, $"{theme} {sound}: peak {peak}");
        }
    Check(SoundSynth.Render(UiSound.Tap, SoundTheme.Soft, 0).Skip(44).All(b => b == 0), "volume 0 is not silent");
    var path = Path.Combine(root, "sounds.json");
    new SoundSettings { Theme = SoundTheme.Retro, Volume = 25, Actions = false }.Save(path);
    var loaded = SoundSettings.Load(path);
    Check(loaded is { Theme: SoundTheme.Retro, Volume: 25, Actions: false, Enabled: true }, "settings lost");
    Check(!loaded.Allows(UiSound.Error) && loaded.Allows(UiSound.Tap), "category switch");
    File.WriteAllText(path, "{broken");
    Check(SoundSettings.Load(path).Volume == 60, "damaged file");
    return Task.CompletedTask;
});

await Test("trash and archive hide items and bring them back", async () =>
{
    var files = new FileStorage(Path.Combine(root, "shelves"));
    files.CreateFolder("", "Docs");
    await files.AddAsync("Docs", "a.txt", new MemoryStream([1, 2, 3]));
    files.Delete("Docs/a.txt");
    Check(files.Search("a.txt").Count == 0 && files.List().Count == 1, "still listed");
    var item = files.Shelved(Shelf.Trash).Single();
    files.Delete("Docs");
    Check(files.Restore(Shelf.Trash, item.Id) == "Docs/a.txt", "parent not recreated");
    files.Archive("Docs");
    Check(files.List().Count == 0 && files.Shelved(Shelf.Archive).Single() is { IsFolder: true, Size: 3 }, "archive");
    try { files.List(".uncloud"); Check(false, "hidden folder reachable"); }
    catch (ArgumentException) { }
});

await Test("transfers report progress and failures leave nothing behind", async () =>
{
    var files = new FileStorage(Path.Combine(root, "transfers"));
    var seen = new List<Transfer>();
    files.TransferChanged += seen.Add;
    await files.AddAsync("", "ok.bin", new MemoryStream(new byte[500_000]), total: 500_000);
    Check(seen[^1] is { State: TransferState.Completed, Done: 500_000 }, "not completed");
    try { await files.AddAsync("", "short.bin", new MemoryStream(new byte[10]), total: 20); Check(false, "short file accepted"); }
    catch (IOException) { }
    Check(seen[^1].State == TransferState.Failed && files.List().Count == 1, "partial file kept");
});

await Test("texts: links detected, limits, persistence, own-delete only", () =>
{
    var path = Path.Combine(root, "texts", "texts.json");
    var texts = new TextStorage(path);
    var phone = Guid.NewGuid();
    var link = texts.Add("  https://example.com/a?b=1  ", "Phone", phone);
    var note = texts.Add("buy milk https://example.com", "Phone", phone);
    Check(link.Kind == TextKind.Link && link.Content == "https://example.com/a?b=1", "link not detected or not trimmed");
    Check(note.Kind == TextKind.Text, "sentence taken for a link");
    Check(TextStorage.Detect("javascript:alert(1)") == TextKind.Text && TextStorage.Detect("ftp://x.org") == TextKind.Text, "unsafe scheme is a link");
    try { texts.Add("   ", "Phone"); Check(false, "empty accepted"); } catch (ArgumentException) { }
    try { texts.Add(new string('x', TextStorage.MaxLength + 1), "Phone"); Check(false, "too long accepted"); } catch (ArgumentException) { }
    var again = new TextStorage(path);
    Check(again.List().Count == 2 && again.List("milk").Count == 1, "not persisted or search broken");
    Check(!again.Delete(link.Id, onlyDevice: Guid.NewGuid()), "another device deleted it");
    Check(again.Delete(link.Id, onlyDevice: phone) && again.List().Count == 1, "own delete failed");
    File.WriteAllText(path, "{ not json");
    Check(new TextStorage(path).List().Count == 0 && File.Exists(path + ".damaged"), "damaged file not kept aside");
    return Task.CompletedTask;
});

await Test("HTTPS flow: pair, approve, list, disconnect, revoke", async () =>
{
    var data = Path.GetDirectoryName(Fresh())!;
    await using var server = await CloudServer.StartAsync(new CloudServerOptions(data, 0));

    var cookies = new CookieContainer();
    var handler = new HttpClientHandler
    {
        CookieContainer = cookies,
        // Trust exactly the server's own certificate, nothing else.
        ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
            cert is not null && cert.GetCertHashString() == server.Certificate.GetCertHashString(),
    };
    using var phone = new HttpClient(handler) { BaseAddress = new Uri($"https://localhost:{server.Port}") };
    phone.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)");

    Check((await phone.GetAsync("/api/devices")).StatusCode == HttpStatusCode.Unauthorized, "anonymous list");
    var bad = await phone.PostAsJsonAsync("/api/pair", new { token = "nope", name = "x" });
    Check(bad.StatusCode == HttpStatusCode.Unauthorized, "bad token accepted");

    var token = server.CreatePairingLink().Link.Fragment["#pair=".Length..];
    var paired = await phone.PostAsJsonAsync("/api/pair", new { token, name = "Samsung" });
    Check(paired.IsSuccessStatusCode, $"pair: {paired.StatusCode}");
    var cookie = paired.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
    Check(cookie.Contains("httponly") && cookie.Contains("secure") && cookie.Contains("samesite=strict"), "weak cookie");

    var view = server.Devices.List().Single();
    Check(view.Status == DeviceStatus.WaitingForApproval && view.Device.Kind == DeviceKind.Phone, "not pending");
    Check((await phone.GetAsync("/api/devices")).StatusCode == HttpStatusCode.Unauthorized, "pending device could list");

    server.Devices.Approve(view.Device.Id);
    server.Devices.Rename(view.Device.Id, "My Phone");
    var list = await phone.GetFromJsonAsync<JsonElement>("/api/devices");
    Check(list[0].GetProperty("name").GetString() == "My Phone", "rename not visible to phone");

    var big = new byte[3_000_000];
    Random.Shared.NextBytes(big);
    var upload = await phone.PutAsync("/api/files/content?folder=&name=photo.jpg", new ByteArrayContent(big));
    Check(upload.IsSuccessStatusCode, $"upload: {upload.StatusCode}");
    var download = await phone.GetAsync("/api/files/content?path=photo.jpg");
    Check((await download.Content.ReadAsByteArrayAsync()).SequenceEqual(big), "content differs");
    Check(download.Content.Headers.ContentDisposition?.DispositionType == "attachment", "not a download");
    var escape = await phone.GetAsync("/api/files/content?path=..%2Fdevices.json");
    Check(escape.StatusCode == HttpStatusCode.BadRequest, "path traversal");

    var saved = await phone.PostAsJsonAsync("/api/texts", new { content = "https://example.com/x" });
    Check(saved.IsSuccessStatusCode && server.Texts.List().Single() is { Kind: TextKind.Link, From: "My Phone" }, "text from phone not stored");
    Check((await phone.PostAsJsonAsync("/api/texts", new { content = "" })).StatusCode == HttpStatusCode.BadRequest, "empty text accepted");
    var shown = await phone.GetFromJsonAsync<JsonElement>("/api/texts");
    Check(shown[0].GetProperty("content").GetString() == "https://example.com/x", "phone cannot read texts");
    var computerText = server.Texts.Add("from the computer", "This computer");
    Check((await phone.DeleteAsync("/api/texts/" + computerText.Id)).StatusCode == HttpStatusCode.NotFound, "phone deleted the computer's text");

    server.Devices.Disconnect(view.Device.Id);
    Check((await phone.GetAsync("/api/texts")).StatusCode == HttpStatusCode.Unauthorized, "disconnected device read texts");
    Check((await phone.GetAsync("/api/files")).StatusCode == HttpStatusCode.Unauthorized, "disconnected device read files");
    Check((await phone.GetAsync("/api/devices")).StatusCode == HttpStatusCode.Unauthorized, "disconnected device could list");
    Check((await phone.PostAsync("/api/reconnect", null)).IsSuccessStatusCode, "reconnect failed");

    var forged = new HttpRequestMessage(HttpMethod.Post, "/api/reconnect") { Headers = { { "Origin", "https://evil.example" } } };
    Check((await phone.SendAsync(forged)).StatusCode == HttpStatusCode.Forbidden, "cross-site write allowed");
    var rebound = new HttpRequestMessage(HttpMethod.Get, "/api/me") { Headers = { Host = "evil.example" } };
    var reboundHandler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
    using (var other = new HttpClient(reboundHandler) { BaseAddress = phone.BaseAddress })
        Check((await other.SendAsync(rebound)).StatusCode == HttpStatusCode.Forbidden, "foreign Host accepted");

    server.Devices.Remove(view.Device.Id);
    Check((await phone.GetAsync("/api/me")).StatusCode == HttpStatusCode.Unauthorized, "revoked device still trusted");
});

Directory.Delete(root, recursive: true);
Console.WriteLine($"{total - failures}/{total} passed");
return failures == 0 ? 0 : 1;

sealed class Clock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}
