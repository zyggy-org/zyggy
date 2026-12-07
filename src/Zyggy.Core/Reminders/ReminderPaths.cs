namespace Zyggy.Core.Reminders;

/// <summary>
/// Every path of the reminder store (spec 46 Storage): <c>&lt;ZYGGY_STATE_DIR or ~/.local/state/zyggy&gt;/reminders</c>, 0700 on Linux,
/// with <c>reminders.json</c> (0600) and the writers' lock <c>reminders.lock</c>. The only builder of these paths.
/// </summary>
internal sealed class ReminderPaths
{
    public ReminderPaths(IReadOnlyDictionary<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        string? Get(string key) => environment.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value) ? value : null;

        var home = Get("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        StateDirectory = Path.Join(Get("ZYGGY_STATE_DIR") ?? Path.Join(home, ".local", "state", "zyggy"), "reminders");
    }

    /// <summary>Gets the store directory.</summary>
    public string StateDirectory { get; }

    /// <summary>Gets the reminders file.</summary>
    public string RemindersFile => Path.Join(StateDirectory, "reminders.json");

    /// <summary>Gets the follow-ups file.</summary>
    public string FollowUpsFile => Path.Join(StateDirectory, "followups.json");

    /// <summary>Gets the lock every writer holds for a read-modify-write.</summary>
    public string LockFile => Path.Join(StateDirectory, "reminders.lock");
}
