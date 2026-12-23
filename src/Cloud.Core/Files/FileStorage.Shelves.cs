using System.Text.Json;

namespace Cloud.Core.Files;

public enum Shelf { Trash, Archive }

/// <summary>A file or folder that was put aside and can be brought back.</summary>
public sealed record ShelvedItem(string Id, string OriginalPath, bool IsFolder, long Size, DateTimeOffset When)
{
    public string Name => OriginalPath[(OriginalPath.LastIndexOf('/') + 1)..];
}

/// <summary>
/// The trash and the archive. Both live in a folder inside the storage that no listing shows and no
/// path reaches, so phones never see them. Each item is a folder with a note of where it came from.
/// </summary>
public sealed partial class FileStorage
{
    private const string HiddenFolder = ".uncloud";
    private const string Note = "item.json";
    private const string Content = "content";

    /// <summary>Moves a file or folder to the trash.</summary>
    public void Delete(string path) => PutAside(path, Shelf.Trash);

    public void Archive(string path) => PutAside(path, Shelf.Archive);

    /// <summary>Newest first.</summary>
    public IReadOnlyList<ShelvedItem> Shelved(Shelf shelf)
    {
        var directory = new DirectoryInfo(ShelfPath(shelf));
        if (!directory.Exists) return [];
        var items = new List<ShelvedItem>();
        foreach (var entry in directory.EnumerateDirectories())
        {
            try
            {
                var item = JsonSerializer.Deserialize<ShelvedItem>(File.ReadAllText(System.IO.Path.Combine(entry.FullName, Note)));
                if (item is { OriginalPath.Length: > 0 }) items.Add(item with { Id = entry.Name });
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                // A damaged note: the item stays on disk and is not listed.
            }
        }
        return [.. items.OrderByDescending(i => i.When)];
    }

    /// <summary>Puts an item back where it was; a name taken meanwhile gets a number.</summary>
    public string Restore(Shelf shelf, string id)
    {
        string target;
        lock (_gate)
        {
            var (folder, item) = Find(shelf, id);
            var full = Resolve(item.OriginalPath);
            var parent = System.IO.Path.GetDirectoryName(full)!;
            Directory.CreateDirectory(parent);
            target = Free(parent, System.IO.Path.GetFileName(full));
            Relocate(System.IO.Path.Combine(folder, Content), target);
            Directory.Delete(folder, recursive: true);
        }
        Changed?.Invoke();
        return Relative(target);
    }

    /// <summary>Removes an item for good.</summary>
    public void Purge(Shelf shelf, string id)
    {
        lock (_gate) Directory.Delete(Find(shelf, id).Folder, recursive: true);
        Changed?.Invoke();
    }

    private void PutAside(string path, Shelf shelf)
    {
        lock (_gate)
        {
            var source = Item(path);
            var isFolder = Directory.Exists(source);
            var size = isFolder
                ? new DirectoryInfo(source).EnumerateFiles("*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                }).Sum(f => f.Length)
                : new FileInfo(source).Length;
            var id = Guid.NewGuid().ToString("N");
            var folder = System.IO.Path.Combine(ShelfPath(shelf), id);
            Directory.CreateDirectory(folder);
            var item = new ShelvedItem(id, Relative(source), isFolder, size, DateTimeOffset.UtcNow);
            File.WriteAllText(System.IO.Path.Combine(folder, Note), JsonSerializer.Serialize(item));
            try
            {
                Relocate(source, System.IO.Path.Combine(folder, Content));
            }
            catch
            {
                Directory.Delete(folder, recursive: true); // only the note is in it
                throw;
            }
        }
        Changed?.Invoke();
    }

    private (string Folder, ShelvedItem Item) Find(Shelf shelf, string id)
    {
        var item = Shelved(shelf).FirstOrDefault(i => i.Id == id)
            ?? throw new FileNotFoundException("No such item.");
        return (System.IO.Path.Combine(ShelfPath(shelf), item.Id), item);
    }

    private string ShelfPath(Shelf shelf) =>
        System.IO.Path.Combine(Root, HiddenFolder, shelf == Shelf.Trash ? "trash" : "archive");

    private bool IsHidden(string full) => IsInside(full, System.IO.Path.Combine(Root, HiddenFolder));
}
