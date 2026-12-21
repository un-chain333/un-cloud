using System.Text.Json;

namespace Cloud.Core.Texts;

public enum TextKind { Text, Link }

/// <summary>A note or link saved from the computer or a phone.</summary>
public sealed record TextItem(Guid Id, TextKind Kind, string Content, DateTimeOffset Added, string From, Guid? DeviceId);

/// <summary>
/// Texts and links sent by phones, newest first. Kept in one JSON file that is written atomically.
/// </summary>
public sealed class TextStorage
{
    public const int MaxLength = 4000;
    public const int MaxItems = 2000;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly List<TextItem> _items;

    public TextStorage(string path, TimeProvider? time = null)
    {
        _path = path;
        _time = time ?? TimeProvider.System;
        _items = Load();
    }

    public event Action? Changed;

    public IReadOnlyList<TextItem> List(string query = "")
    {
        lock (_gate)
        {
            query = query.Trim();
            return _items
                .Where(i => query.Length == 0
                    || i.Content.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || i.From.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(i => i.Added)
                .ToList();
        }
    }

    /// <summary>A single line that is a complete http or https address counts as a link.</summary>
    public static TextKind Detect(string content) =>
        content.All(c => !char.IsWhiteSpace(c))
        && Uri.TryCreate(content, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.Host.Length > 0
            ? TextKind.Link
            : TextKind.Text;

    public TextItem Add(string? content, string from, Guid? deviceId = null)
    {
        content = (content ?? "").Trim();
        if (content.Length == 0) throw new ArgumentException("There is nothing to save.");
        if (content.Length > MaxLength) throw new ArgumentException($"The text is longer than {MaxLength} characters.");

        TextItem item;
        lock (_gate)
        {
            if (_items.Count >= MaxItems) throw new IOException("Too many saved texts. Delete some on the computer.");
            item = new TextItem(Guid.NewGuid(), Detect(content), content, _time.GetUtcNow(), from.Trim(), deviceId);
            _items.Add(item);
            Save();
        }
        Changed?.Invoke();
        return item;
    }

    /// <summary>With <paramref name="onlyDevice"/> only an item that device added can be removed.</summary>
    public bool Delete(Guid id, Guid? onlyDevice = null)
    {
        lock (_gate)
        {
            var index = _items.FindIndex(i => i.Id == id && (onlyDevice is null || i.DeviceId == onlyDevice));
            if (index < 0) return false;
            _items.RemoveAt(index);
            Save();
        }
        Changed?.Invoke();
        return true;
    }

    private List<TextItem> Load()
    {
        if (!File.Exists(_path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<TextItem>>(File.ReadAllText(_path), Options) ?? [];
        }
        catch (JsonException)
        {
            // Never overwrite what cannot be read; keep it for a look.
            File.Move(_path, _path + ".damaged", overwrite: true);
            return [];
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(_items, Options));
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temporary, _path, overwrite: true);
    }
}
