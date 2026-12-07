namespace Zyggy.Core.Reminders;

/// <summary>
/// The writers' exclusive lock on <c>reminders.lock</c> (spec 46 Storage), held for one read-modify-write and released by the OS
/// when the holder exits or is killed. A writer waits for it a short while; another writer holds it only for one write.
/// </summary>
internal sealed class ReminderLock : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(50);

    private readonly FileStream _stream;

    private ReminderLock(FileStream stream) => _stream = stream;

    /// <summary>The lock, or <see langword="null"/> when it stayed held for the whole of <paramref name="timeout"/>.</summary>
    public static async Task<ReminderLock?> AcquireAsync(ReminderPaths paths, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var attempts = Math.Max(1, (int)(timeout / Wait));
        ReminderStore.EnsureDirectory(paths);
        var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                return new ReminderLock(new FileStream(paths.LockFile, options));
            }
            catch (IOException)
            {
                await Task.Delay(Wait, cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
    }

    public void Dispose() => _stream.Dispose();
}
