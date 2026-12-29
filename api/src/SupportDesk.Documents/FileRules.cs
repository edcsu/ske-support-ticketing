using System.IO.Compression;
using System.Text;

namespace SupportDesk.Documents;

/// <summary>Which files we accept, and whether a file really is what its name says.</summary>
internal static class FileRules
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const int MaxPerTicket = 30;

    private sealed record Kind(string ContentType, Func<byte[], bool> Matches);

    private static readonly Dictionary<string, Kind> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = new("application/pdf", b => StartsWith(b, "%PDF-"u8)),
        [".png"] = new("image/png", b => StartsWith(b, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])),
        [".jpg"] = new("image/jpeg", IsJpeg),
        [".jpeg"] = new("image/jpeg", IsJpeg),
        [".gif"] = new("image/gif", b => StartsWith(b, "GIF87a"u8) || StartsWith(b, "GIF89a"u8)),
        [".webp"] = new("image/webp", b => StartsWith(b, "RIFF"u8) && b.Length > 12 && b.AsSpan(8, 4).SequenceEqual("WEBP"u8)),
        [".txt"] = new("text/plain", IsText),
        [".log"] = new("text/plain", IsText),
        [".csv"] = new("text/csv", IsText),
        [".docx"] = new("application/vnd.openxmlformats-officedocument.wordprocessingml.document", b => HasZipEntry(b, "word/")),
        [".xlsx"] = new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", b => HasZipEntry(b, "xl/")),
        [".pptx"] = new("application/vnd.openxmlformats-officedocument.presentationml.presentation", b => HasZipEntry(b, "ppt/")),
        [".zip"] = new("application/zip", b => HasZipEntry(b, ""))
    };

    /// <summary>Returns the content type we trust, or a message saying what's wrong.</summary>
    public static (string? ContentType, string? Problem) Check(string fileName, byte[] bytes)
    {
        if (bytes.Length == 0) return (null, "That file is empty.");
        if (bytes.Length > MaxBytes) return (null, "That file is too big. The limit is 10 MB.");
        if (!Kinds.TryGetValue(Path.GetExtension(fileName), out var kind))
            return (null, "We can't take that kind of file. Try PDF, an image, Office, text, CSV or ZIP.");
        return kind.Matches(bytes) ? (kind.ContentType, null) : (null, "That file isn't what its name says it is.");
    }

    /// <summary>Keeps just the name, without folders or control characters.</summary>
    public static string CleanName(string fileName)
    {
        var name = new string([.. Path.GetFileName(fileName.Replace('\\', '/')).Where(c => !char.IsControl(c))]).Trim();
        if (name.Length <= 200) return name;
        var extension = Path.GetExtension(name);
        return name[..(200 - extension.Length)] + extension;
    }

    private static bool StartsWith(byte[] bytes, ReadOnlySpan<byte> start) => bytes.AsSpan().StartsWith(start);
    private static bool IsJpeg(byte[] b) => StartsWith(b, [0xFF, 0xD8, 0xFF]);

    private static bool IsText(byte[] b)
    {
        if (b.Contains((byte)0)) return false;
        try { new UTF8Encoding(false, throwOnInvalidBytes: true).GetCharCount(b); return true; }
        catch (DecoderFallbackException)
        {
            // Older Excel files are often saved in Windows encoding, not UTF-8. Allow those, but not binary junk.
            return b.Count(x => x < 0x20 && x is not ((byte)'\t' or (byte)'\n' or (byte)'\r')) == 0;
        }
    }

    private static bool HasZipEntry(byte[] b, string folder)
    {
        if (!StartsWith(b, "PK"u8)) return false;
        try
        {
            using var zip = new ZipArchive(new MemoryStream(b), ZipArchiveMode.Read);
            return zip.Entries.Any(x => x.FullName.StartsWith(folder, StringComparison.Ordinal));
        }
        catch (InvalidDataException) { return false; }
    }
}
