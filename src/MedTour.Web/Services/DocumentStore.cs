namespace MedTour.Web.Services;

/// <summary>Uploaded documents live outside wwwroot under random names, so they are never served as static files.</summary>
public class DocumentStore(IConfiguration config, IWebHostEnvironment env)
{
    private string Root => config["Storage:Path"] ?? Path.Combine(env.ContentRootPath, "App_Data", "uploads");

    // The file's first bytes decide its type; the name and the browser's claim are not trusted.
    private static readonly (string Extension, string ContentType, byte[] Magic)[] Allowed =
    [
        (".pdf", "application/pdf", "%PDF-"u8.ToArray()),
        (".jpg", "image/jpeg", [0xFF, 0xD8, 0xFF]),
        (".png", "image/png", [0x89, 0x50, 0x4E, 0x47]),
    ];

    public Task<(string StoredName, string ContentType)> SaveAsync(Stream content, long length, long maxBytes) =>
        SaveAsync(content, length, maxBytes, Allowed, "Upload a PDF, JPG or PNG file.");

    /// <summary>A photo shown on the public site: JPG or PNG only.</summary>
    public Task<(string StoredName, string ContentType)> SavePhotoAsync(Stream content, long length, long maxBytes) =>
        SaveAsync(content, length, maxBytes, [.. Allowed.Where(a => a.ContentType.StartsWith("image/"))], "Upload a JPG or PNG photo.");

    /// <summary>The front-page video: MP4 or WebM.</summary>
    public async Task<(string StoredName, string ContentType)> SaveVideoAsync(Stream content, long length, long maxBytes)
    {
        var head = new byte[12];
        var read = await content.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);
        content.Position = 0;
        (string, string) type =
            read == 12 && head.AsSpan(4, 4).SequenceEqual("ftyp"u8) ? (".mp4", "video/mp4")
            : read == 12 && head.AsSpan().StartsWith((byte[])[0x1A, 0x45, 0xDF, 0xA3]) ? (".webm", "video/webm")
            : throw new RuleException("Upload an MP4 or WebM video.");
        Check(length, maxBytes);
        return (await WriteAsync(content, type.Item1), type.Item2);
    }

    public void Delete(string storedName) => File.Delete(Path.Combine(Root, Path.GetFileName(storedName)));

    private static void Check(long length, long maxBytes)
    {
        if (length <= 0) throw new RuleException("The file is empty.");
        if (length > maxBytes) throw new RuleException($"The file is larger than {maxBytes / 1024 / 1024} MB.");
    }

    private async Task<string> WriteAsync(Stream content, string extension)
    {
        Directory.CreateDirectory(Root);
        var stored = Guid.NewGuid().ToString("N") + extension;
        await using var file = File.Create(Path.Combine(Root, stored));
        await content.CopyToAsync(file);
        return stored;
    }

    private async Task<(string StoredName, string ContentType)> SaveAsync(Stream content, long length, long maxBytes,
        (string Extension, string ContentType, byte[] Magic)[] allowed, string refusal)
    {
        Check(length, maxBytes);
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer);
        var bytes = buffer.ToArray();
        var type = allowed.FirstOrDefault(a => bytes.AsSpan().StartsWith(a.Magic));
        if (type.Extension is null) throw new RuleException(refusal);
        return (await WriteAsync(new MemoryStream(bytes), type.Extension), type.ContentType);
    }

    public Stream Open(string storedName) => File.OpenRead(Path.Combine(Root, Path.GetFileName(storedName)));
}
