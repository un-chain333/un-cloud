using Cloud.Core.Files;

namespace Cloud.Desktop;

/// <summary>The sections of the left rail. Every entry belongs to exactly one.</summary>
internal enum FileCategory { Folders, Photos, Video, Audio, Documents, Code, Archives, Programs, Other }

/// <summary>The icon, Type column and section of an entry, decided by its extension.</summary>
internal static class FileKinds
{
    public sealed record Kind(string Name, string Icon, FileCategory Category);

    public const string AllIcon = "M4 3h5v5H4z M15 3h5v5h-5z M4 16h5v5H4z M15 16h5v5h-5z";

    private const string Folder = "M3 6a2 2 0 0 1 2-2h4l2 3h8a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z";
    private const string Page = "M6 2h8l6 6v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z M14 2v6h6";
    private const string Notepad = "M8 2v4 M12 2v4 M16 2v4 M6 4h12a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M8 10h6 M8 14h8 M8 18h5";
    private const string Braces = "M8 3H7a2 2 0 0 0-2 2v5a2 2 0 0 1-2 2 2 2 0 0 1 2 2v5a2 2 0 0 0 2 2h1 M16 21h1a2 2 0 0 0 2-2v-5a2 2 0 0 1 2-2 2 2 0 0 1-2-2V5a2 2 0 0 0-2-2h-1";
    private const string Picture = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M11 9a2 2 0 1 1-4 0 2 2 0 0 1 4 0z M21 15l-5-5L6 21";
    private const string Film = "M4 5h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2z M16 10l6-4v12l-6-4";
    private const string Music = "M9 18V5l12-2v13 M9 18a3 3 0 1 1-6 0 3 3 0 0 1 6 0z M21 16a3 3 0 1 1-6 0 3 3 0 0 1 6 0z";
    private const string Box = "M3 3h18v5H3z M5 8v11a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8 M10 12h4";
    private const string Terminal = "M4 17l6-6-6-6 M12 19h8";

    public static (string Title, string Icon) Section(FileCategory category) => category switch
    {
        FileCategory.Folders => ("Folders", Folder),
        FileCategory.Photos => ("Photos", Picture),
        FileCategory.Video => ("Video", Film),
        FileCategory.Audio => ("Audio", Music),
        FileCategory.Documents => ("Documents", Notepad),
        FileCategory.Code => ("Code and configs", Braces),
        FileCategory.Archives => ("Archives", Box),
        FileCategory.Programs => ("Programs and scripts", Terminal),
        _ => ("Other", Page),
    };

    public static Kind For(StorageEntry entry)
    {
        if (entry.IsFolder) return new("Folder", Folder, FileCategory.Folders);
        var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
        var upper = extension.TrimStart('.').ToUpperInvariant();
        return extension switch
        {
            ".txt" or ".md" or ".log" or ".rtf" => new("Text document", Notepad, FileCategory.Documents),
            ".pdf" or ".doc" or ".docx" or ".odt" or ".xls" or ".xlsx" or ".csv" or ".ppt" or ".pptx" => new(upper + " document", Notepad, FileCategory.Documents),
            ".cfg" or ".conf" or ".ini" or ".json" or ".xml" or ".yaml" or ".yml" or ".toml" or ".env" => new(upper + " config", Braces, FileCategory.Code),
            ".cs" or ".js" or ".ts" or ".py" or ".lua" or ".html" or ".css" or ".cpp" or ".c" or ".h" or ".java" => new(upper + " code", Braces, FileCategory.Code),
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".heic" or ".bmp" or ".svg" or ".ico" => new(upper + " image", Picture, FileCategory.Photos),
            ".mp4" or ".mov" or ".mkv" or ".avi" or ".webm" => new(upper + " video", Film, FileCategory.Video),
            ".mp3" or ".wav" or ".flac" or ".m4a" or ".ogg" => new(upper + " audio", Music, FileCategory.Audio),
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" => new(upper + " archive", Box, FileCategory.Archives),
            ".exe" or ".msi" or ".bat" or ".cmd" or ".ps1" or ".vbs" or ".sh" => new(upper + " program", Terminal, FileCategory.Programs),
            "" => new("File", Page, FileCategory.Other),
            _ => new(upper + " file", Page, FileCategory.Other),
        };
    }
}
