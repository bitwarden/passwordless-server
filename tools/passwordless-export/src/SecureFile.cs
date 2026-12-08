using System.Security.Cryptography;

namespace PasswordlessExport;

/// <summary>
/// Writes to "&lt;path&gt;.partial" with owner-only permissions and only moves it into place on
/// <see cref="CommitAsync"/>, so a failed or cancelled run never leaves a half-written export behind.
/// </summary>
internal sealed class SecureFile : IAsyncDisposable
{
    private readonly string _finalPath;
    private readonly string _partialPath;
    private readonly bool _overwrite;
    private bool _committed;

    public FileStream Stream { get; }

    public SecureFile(string path, bool overwrite)
    {
        _finalPath = Path.GetFullPath(path);
        _partialPath = _finalPath + ".partial";
        _overwrite = overwrite;

        var dir = Path.GetDirectoryName(_finalPath)!;
        if (!Directory.Exists(dir))
            throw new UsageException($"Output folder '{dir}' does not exist.");
        if (Directory.Exists(_finalPath))
            throw new UsageException($"Output path '{_finalPath}' is a folder; give a file name instead.");
        if (File.Exists(_finalPath) && !overwrite)
            throw new UsageException($"'{_finalPath}' already exists. Choose another --output path, or pass --force to overwrite it.");

        // Leftover from an interrupted run; it's ours to remove.
        if (File.Exists(_partialPath))
            File.Delete(_partialPath);

        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew, // never follow/overwrite something that appeared in the meantime
            Access = FileAccess.Write,
            Share = FileShare.None,
            BufferSize = 64 * 1024,
            Options = FileOptions.Asynchronous,
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite; // chmod 600

        Stream = new FileStream(_partialPath, options);
    }

    public string FinalPath => _finalPath;

    public async Task CommitAsync()
    {
        await Stream.FlushAsync();
        Stream.Flush(flushToDisk: true);
        await Stream.DisposeAsync();
        File.Move(_partialPath, _finalPath, _overwrite);
        _committed = true;
    }

    public static async Task<string> Sha256Async(string path)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs);
        return Convert.ToHexStringLower(hash);
    }

    public async ValueTask DisposeAsync()
    {
        await Stream.DisposeAsync();
        if (!_committed)
        {
            try { File.Delete(_partialPath); }
            catch { /* best effort */ }
        }
    }
}
