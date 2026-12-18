namespace Cloud.Core.Files;

public enum TransferState { Running, Completed, Failed }

/// <summary>Progress of one file arriving in the storage.</summary>
public sealed record Transfer(Guid Id, string Name, long Done, long? Total, TransferState State, bool FromPhone);

public sealed record StorageEntry(string Path, string Name, bool IsFolder, long Size, DateTimeOffset Added);

/// <summary>
/// Files and folders under one root directory. Paths are relative and use '/'.
/// Nothing outside the root is reachable and nothing is ever overwritten.
/// </summary>
public sealed class FileStorage
{
    private const string PartSuffix = ".cloudpart";
    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];
    private readonly Lock _gate = new();

    public FileStorage(string root) => SetRoot(root);

    public string Root { get; private set; } = "";

    public event Action? Changed;

    public event Action<Transfer>? TransferChanged;

    public void SetRoot(string root)
    {
        var full = System.IO.Path.GetFullPath(root);
        Directory.CreateDirectory(full);
        Root = full;
        Changed?.Invoke();
    }

    /// <summary>Contents of a folder, folders first.</summary>
    public IReadOnlyList<StorageEntry> List(string folder = "") => Sorted(Visible(Folder(folder), recurse: false));

    public IReadOnlyList<StorageEntry> Search(string query) =>
        Sorted(Visible(new DirectoryInfo(Root), recurse: true)
            .Where(e => e.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)));

    public IReadOnlyList<string> Folders() =>
    [
        "",
        .. Visible(new DirectoryInfo(Root), recurse: true).Where(e => e.IsFolder).Select(e => e.Path)
            .Order(StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Full path of an existing file or folder.</summary>
    public string FullPath(string path)
    {
        var full = Resolve(path);
        return File.Exists(full) || Directory.Exists(full) ? full : throw new FileNotFoundException("No such file or folder.");
    }

    public string CreateFolder(string parent, string name)
    {
        string target;
        lock (_gate)
        {
            target = System.IO.Path.Combine(Folder(parent).FullName, CheckName(name));
            if (File.Exists(target) || Directory.Exists(target)) throw new IOException("This name is already taken.");
            Directory.CreateDirectory(target);
        }
        Changed?.Invoke();
        return Relative(target);
    }

    public string Rename(string path, string newName)
    {
        string target;
        lock (_gate)
        {
            var source = Item(path);
            target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(source)!, CheckName(newName));
            // A change of letter case only is a rename onto itself on Windows.
            var caseOnly = string.Equals(source, target, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && (File.Exists(target) || Directory.Exists(target)))
                throw new IOException("This name is already taken.");
            if (source != target) Relocate(source, target);
        }
        Changed?.Invoke();
        return Relative(target);
    }

    public string Move(string path, string folder) => Transfer(path, folder, Relocate);

    public string Copy(string path, string folder) => Transfer(path, folder, CopyTree);

    public void Delete(string path)
    {
        lock (_gate)
        {
            var target = Item(path);
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            else File.Delete(target);
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Streams a new file into a folder. It appears under its name only once complete;
    /// a taken name gets a number.
    /// </summary>
    public async Task<string> AddAsync(string folder, string name, Stream content, CancellationToken cancel = default,
        long? total = null, bool fromPhone = false)
    {
        var directory = Folder(folder).FullName;
        CheckName(name);
        var part = System.IO.Path.Combine(directory, Guid.NewGuid().ToString("N") + PartSuffix);
        string target;
        var transfer = new Transfer(Guid.NewGuid(), name, 0, total, TransferState.Running, fromPhone);
        TransferChanged?.Invoke(transfer);
        try
        {
            await using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                var reported = Environment.TickCount64;
                int read;
                while ((read = await content.ReadAsync(buffer, cancel)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                    transfer = transfer with { Done = transfer.Done + read };
                    if (Environment.TickCount64 - reported < 100) continue;
                    reported = Environment.TickCount64;
                    TransferChanged?.Invoke(transfer);
                }
            }
            if (total is { } expected && transfer.Done != expected)
                throw new IOException("The file arrived incomplete.");
            lock (_gate)
            {
                target = Free(directory, name);
                File.Move(part, target);
            }
            TransferChanged?.Invoke(transfer with { State = TransferState.Completed });
        }
        catch
        {
            TransferChanged?.Invoke(transfer with { State = TransferState.Failed });
            throw;
        }
        finally
        {
            if (File.Exists(part)) File.Delete(part);
        }
        Changed?.Invoke();
        return Relative(target);
    }

    private string Transfer(string path, string folder, Action<string, string> action)
    {
        string target;
        lock (_gate)
        {
            var source = Item(path);
            var destination = Folder(folder).FullName;
            if (Directory.Exists(source) && IsInside(destination, source))
                throw new IOException("A folder cannot go into itself.");
            target = Free(destination, System.IO.Path.GetFileName(source));
            action(source, target);
        }
        Changed?.Invoke();
        return Relative(target);
    }

    private static void Relocate(string source, string target)
    {
        if (Directory.Exists(source)) Directory.Move(source, target);
        else File.Move(source, target);
    }

    private static void CopyTree(string source, string target)
    {
        if (File.Exists(source))
        {
            File.Copy(source, target);
            return;
        }
        Directory.CreateDirectory(target);
        foreach (var entry in new DirectoryInfo(source).EnumerateFileSystemInfos())
            if (entry.LinkTarget is null)
                CopyTree(entry.FullName, System.IO.Path.Combine(target, entry.Name));
    }

    private static string Free(string directory, string name)
    {
        var candidate = System.IO.Path.Combine(directory, name);
        var stem = System.IO.Path.GetFileNameWithoutExtension(name);
        var extension = System.IO.Path.GetExtension(name);
        for (var i = 2; File.Exists(candidate) || Directory.Exists(candidate); i++)
            candidate = System.IO.Path.Combine(directory, $"{stem} ({i}){extension}");
        return candidate;
    }

    /// <summary>Rejects names that are unsafe or invalid on Windows, whatever the current system.</summary>
    private static string CheckName(string name)
    {
        var reserved = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        var device = reserved is "CON" or "PRN" or "AUX" or "NUL"
            || (reserved.Length == 4 && reserved[..3] is "COM" or "LPT" && char.IsAsciiDigit(reserved[3]));
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || name is "." or ".." || device
            || name.EndsWith('.') || name.EndsWith(' ') || name.EndsWith(PartSuffix, StringComparison.OrdinalIgnoreCase)
            || name.IndexOfAny(Forbidden) >= 0 || name.Any(char.IsControl))
            throw new ArgumentException("This name is not allowed.");
        return name;
    }

    private string Resolve(string? path)
    {
        var full = Root;
        foreach (var part in (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            full = System.IO.Path.Combine(full, CheckName(part));
            // A link could lead anywhere, so it is never followed.
            if (new FileInfo(full).LinkTarget is not null) throw new ArgumentException("Links are not allowed.");
        }
        return full;
    }

    /// <summary>An existing item other than the root itself.</summary>
    private string Item(string path)
    {
        var full = FullPath(path);
        return full == Root ? throw new ArgumentException("The storage root cannot be changed.") : full;
    }

    private DirectoryInfo Folder(string path)
    {
        var directory = new DirectoryInfo(Resolve(path));
        return directory.Exists ? directory : throw new DirectoryNotFoundException("No such folder.");
    }

    private static bool IsInside(string path, string folder) =>
        (path + System.IO.Path.DirectorySeparatorChar).StartsWith(
            folder + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private IEnumerable<StorageEntry> Visible(DirectoryInfo folder, bool recurse)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recurse,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        };
        return folder.EnumerateFileSystemInfos("*", options)
            .Where(e => !e.Name.EndsWith(PartSuffix, StringComparison.OrdinalIgnoreCase))
            .Select(e => new StorageEntry(
                Relative(e.FullName), e.Name, e is DirectoryInfo, e is FileInfo file ? file.Length : 0, e.CreationTimeUtc));
    }

    private string Relative(string full) => System.IO.Path.GetRelativePath(Root, full).Replace('\\', '/');

    private static IReadOnlyList<StorageEntry> Sorted(IEnumerable<StorageEntry> entries) =>
        [.. entries.OrderByDescending(e => e.IsFolder).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)];
}
