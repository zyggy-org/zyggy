using Zyggy.Core.Memory;
using Zyggy.Core.Verbs;

namespace Zyggy.Core.Reminders;

/// <summary>
/// <c>zyggy remind add | list | change | done | cancel | repair</c> (spec 46): the owner's reminders in
/// <c>&lt;ZYGGY_STATE_DIR&gt;/reminders/reminders.json</c>, due times in <c>ZYGGY_TIMEZONE</c>. Exit 0 · 3 configuration, store
/// unreadable or busy · 4 usage · 5 refused (an unattended run, <c>ZYGGY_HOOKS=off</c>, may only list; a secret pattern) · 6 unknown
/// id or a closed reminder. Writers hold the store's lock for one read-modify-write. Builds no host.
/// </summary>
public sealed class RemindVerb
{
    /// <summary>The exit code of a configuration error or an unreadable or busy store.</summary>
    public const int Configuration = 3;

    /// <summary>The exit code of a usage error.</summary>
    public const int Usage = 4;

    /// <summary>The exit code of a refusal: an unattended run, or a secret pattern.</summary>
    public const int Refused = 5;

    /// <summary>The exit code of an unknown id or a reminder already closed.</summary>
    public const int Unknown = 6;

    private const string Prefix = "remind: ";

    private static readonly TimeSpan KeepClosed = TimeSpan.FromDays(30);

    private readonly Func<string, TimeZoneInfo> _findTimeZone = TimeZoneInfo.FindSystemTimeZoneById;

    private readonly TimeSpan _lockWait = TimeSpan.FromSeconds(10);

    private readonly IReadOnlyDictionary<string, string?> _environment;

    private readonly TimeProvider _clock;

    /// <summary>Creates the verb.</summary>
    /// <param name="environment">The process environment.</param>
    /// <param name="clock">The clock.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public RemindVerb(IReadOnlyDictionary<string, string?> environment, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(clock);
        _environment = environment;
        _clock = clock;
    }

    // Tests: IANA ids need ICU off Linux, and the build is invariant-globalization; a short lock wait.
    internal RemindVerb(IReadOnlyDictionary<string, string?> environment, TimeProvider clock, Func<string, TimeZoneInfo> findTimeZone, TimeSpan? lockWait = null)
        : this(environment, clock)
    {
        _findTimeZone = findTimeZone;
        _lockWait = lockWait ?? _lockWait;
    }

    /// <summary>Runs the verb.</summary>
    /// <param name="args">The arguments after <c>remind</c>.</param>
    /// <param name="io">The console.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public async Task<int> RunAsync(IReadOnlyList<string> args, VerbIo io, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(io);

        var verb = args.Count > 0 ? args[0] : string.Empty;

        // Spec 46 Unattended and job runs: only the owner's own words change reminders; a run without him may list, nothing else.
        if (verb != "list" && _environment.TryGetValue("ZYGGY_HOOKS", out var hooks) && hooks == "off")
        {
            return await FailAsync(io, Refused, "refused in an unattended run").ConfigureAwait(false);
        }

        // The store, not a due time, is broken: repair needs no time zone.
        if (verb == "repair")
        {
            return await RepairAsync(args, io, cancellationToken).ConfigureAwait(false);
        }

        if (!RemindArguments.IsVerb(verb))
        {
            return await FailAsync(io, Usage, $"unknown verb '{ShellText.Prefix(verb, 40)}' (usage: zyggy remind add|list|change|done|cancel ...)").ConfigureAwait(false);
        }

        var (zone, zoneId, zoneError) = Zone();
        if (zone is null)
        {
            return await FailAsync(io, Configuration, zoneError!).ConfigureAwait(false);
        }

        var (options, usage) = RemindArguments.Parse(verb, args.Skip(1).ToArray());
        if (options is null)
        {
            return await FailAsync(io, Usage, usage!).ConfigureAwait(false);
        }

        if (options.Text is not null || options.Ref is not null)
        {
            var location = SecretPatternsLocation.Resolve(_environment);
            var load = location is null
                ? new SecretPatternsLoad(null, "ZYGGY_SECRET_PATTERNS is not set (and no ZYGGY_INSTANCE_DIR or CLAUDE_PROJECT_DIR to derive it from)")
                : SecretPatterns.Load(location);
            if (load.Patterns is null)
            {
                return await FailAsync(io, Configuration, "configuration error: " + load.Error).ConfigureAwait(false);
            }

            if (load.Patterns.TryMatch(options.Text ?? string.Empty, out var name) || load.Patterns.TryMatch(options.Ref ?? string.Empty, out name))
            {
                return await FailAsync(io, Refused, "refused: matches secret pattern " + name).ConfigureAwait(false);
            }
        }

        var now = _clock.GetUtcNow();
        ResolvedDue? due = null;
        if (options.Due is not null)
        {
            var (resolved, dueError) = ReminderDue.Resolve(options.Due, options.OverdueOk, zone, zoneId!, now);
            if (resolved is null)
            {
                return await FailAsync(io, Usage, dueError!).ConfigureAwait(false);
            }

            due = resolved;
        }

        var paths = new ReminderPaths(_environment);
        if (verb == "list")
        {
            return await ListAsync(io, paths, options, now).ConfigureAwait(false);
        }

        using var held = await ReminderLock.AcquireAsync(paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return await FailAsync(io, Configuration, "store busy: " + paths.LockFile).ConfigureAwait(false);
        }

        if (ReminderStore.Load(paths) is not { } document)
        {
            return await FailAsync(io, Configuration, "store unreadable: " + paths.RemindersFile).ConfigureAwait(false);
        }

        var items = document.Items.Where(i => !Expired(i, now)).ToList();
        if (verb == "add")
        {
            var added = new Reminder(document.Next, options.Text!, options.Ref, due!.Utc, due.Local, due.Kind, ReminderState.Open, now, now, null, null);
            ReminderStore.Save(paths, new ReminderDocument(document.Next + 1, [.. items, added]));
            await io.Out.WriteAsync(added.DueLine + "\n").ConfigureAwait(false);
            return 0;
        }

        var index = items.FindIndex(i => i.Number == options.Number);
        if (index < 0)
        {
            return await FailAsync(io, Unknown, $"unknown reminder R{options.Number}").ConfigureAwait(false);
        }

        var item = items[index];
        if (item.IsClosed)
        {
            return await FailAsync(io, Unknown, $"{item.Id} is {ReminderWire.ToWire(item.State)}").ConfigureAwait(false);
        }

        (items[index], var line) = verb switch
        {
            "change" => Change(item, options.Text, due, now),
            "done" => Close(item, ReminderState.Done, now),
            _ => Close(item, ReminderState.Cancelled, now),
        };
        ReminderStore.Save(paths, document with { Items = items });
        await io.Out.WriteAsync(line + "\n").ConfigureAwait(false);
        return 0;
    }

    // A new due makes a due or notified reminder open again, notified once more for the new due; a new text alone does not.
    private static (Reminder Item, string Line) Change(Reminder item, string? text, ResolvedDue? due, DateTimeOffset now)
    {
        var changed = item with { Text = text ?? item.Text, Changed = now };
        if (due is not null)
        {
            changed = changed with { DueUtc = due.Utc, DueLocal = due.Local, Kind = due.Kind, State = ReminderState.Open, Notified = null };
        }

        return (changed, changed.ListLine);
    }

    private static (Reminder Item, string Line) Close(Reminder item, ReminderState state, DateTimeOffset now) =>
        (item with { State = state, Changed = now, Closed = now }, $"{item.Id} {ReminderWire.ToWire(state)}");

    private static bool Expired(Reminder item, DateTimeOffset now) => item.Closed is { } closed && now - closed > KeepClosed;

    private static async Task<int> ListAsync(VerbIo io, ReminderPaths paths, RemindOptions options, DateTimeOffset now)
    {
        if (ReminderStore.Load(paths) is not { } document)
        {
            return await FailAsync(io, Configuration, "store unreadable: " + paths.RemindersFile).ConfigureAwait(false);
        }

        var shown = document.Items
            .Where(i => !i.IsClosed || (options.All && !Expired(i, now)))
            .OrderBy(i => i.DueUtc)
            .ThenBy(i => i.Number)
            .Select(i => options.Json ? ReminderStore.ToJsonLine(i) : i.ListLine)
            .ToList();
        await io.Out.WriteAsync(shown.Count == 0 ? "no reminders\n" : string.Concat(shown.Select(l => l + "\n"))).ConfigureAwait(false);
        return 0;
    }

    // Spec 46 Storage: only an attended repair, on the owner's request, sets an unreadable store aside as *.corrupt-<utc>, kept, never deleted.
    private async Task<int> RepairAsync(IReadOnlyList<string> args, VerbIo io, CancellationToken cancellationToken)
    {
        if (args.Count > 1)
        {
            return await FailAsync(io, Usage, $"unexpected argument '{ShellText.Prefix(args[1], 40)}' (usage: zyggy remind repair)").ConfigureAwait(false);
        }

        var paths = new ReminderPaths(_environment);
        using var held = await ReminderLock.AcquireAsync(paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return await FailAsync(io, Configuration, "store busy: " + paths.LockFile).ConfigureAwait(false);
        }

        if (!File.Exists(paths.RemindersFile))
        {
            return await FailAsync(io, Configuration, $"nothing to repair: {paths.RemindersFile} is missing").ConfigureAwait(false);
        }

        if (ReminderStore.Load(paths) is not null)
        {
            return await FailAsync(io, Configuration, $"nothing to repair: {paths.RemindersFile} is readable").ConfigureAwait(false);
        }

        var aside = paths.RemindersFile + ".corrupt-" + _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        File.Move(paths.RemindersFile, aside);
        ReminderStore.Save(paths, ReminderDocument.Empty);
        await io.Out.WriteAsync($"{paths.RemindersFile} set aside as {aside}; an empty store started\n").ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> FailAsync(VerbIo io, int exit, string message)
    {
        await io.Error.WriteAsync(Prefix + message + "\n").ConfigureAwait(false);
        return exit;
    }

    private (TimeZoneInfo? Zone, string? Id, string? Error) Zone()
    {
        var id = _environment.TryGetValue("ZYGGY_TIMEZONE", out var value) && !string.IsNullOrEmpty(value) ? value : null;
        if (id is null)
        {
            return (null, null, "configuration error: ZYGGY_TIMEZONE is not set");
        }

        try
        {
            return (_findTimeZone(id), id, null);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return (null, null, $"configuration error: ZYGGY_TIMEZONE '{ShellText.Prefix(id, 40)}' is not a known time zone");
        }
    }
}
