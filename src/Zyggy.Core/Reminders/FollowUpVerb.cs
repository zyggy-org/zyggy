using System.Globalization;

using Zyggy.Core.Configuration;
using Zyggy.Core.Verbs;

namespace Zyggy.Core.Reminders;

/// <summary>
/// <c>zyggy followup reply &lt;F-id | last&gt; --days &lt;n&gt; | list [--all] [--json] | cancel &lt;F-id&gt;</c> (spec 46 Mail follow-ups):
/// the mails <c>zyggy m365 log</c> started following in <c>&lt;ZYGGY_STATE_DIR&gt;/reminders/followups.json</c>. A reply watch counts
/// its days from the send, at most <c>followups.maxReplyDays</c> of Central's <c>node.json</c>; it is taken while <c>locating</c>,
/// <c>watching</c>, or <c>closed</c> with send + days still ahead (reopened to <c>watching</c>). <c>last</c> is the newest follow-up of the
/// caller's Claude Code session (<c>CLAUDE_SESSION_ID</c>, Q12 a), or without that variable the newest one sent in the last 30 minutes
/// (Q12 b). Exit 0 · 3 configuration, store unreadable or busy · 4 usage · 5 an unattended run (<c>ZYGGY_HOOKS=off</c>), which may only
/// list · 6 unknown id, no follow-up for <c>last</c>, or a state that takes no watch (named). Builds no host.
/// </summary>
public sealed class FollowUpVerb
{
    private const int Configuration = 3;

    private const int Usage = 4;

    private const int Refused = 5;

    private const int Unknown = 6;

    private const string Prefix = "followup: ";

    private const string UsageText = "usage: zyggy followup reply <F-id|last> --days <n> | list [--all] [--json] | cancel <F-id>";

    private static readonly TimeSpan KeepClosed = TimeSpan.FromDays(30);

    private static readonly TimeSpan LastWindow = TimeSpan.FromMinutes(30);

    private readonly Func<string, TimeZoneInfo> _findTimeZone = TimeZoneInfo.FindSystemTimeZoneById;

    private readonly TimeSpan _lockWait = TimeSpan.FromSeconds(10);

    private readonly IReadOnlyDictionary<string, string?> _environment;

    private readonly TimeProvider _clock;

    /// <summary>Creates the verb.</summary>
    /// <param name="environment">The process environment.</param>
    /// <param name="clock">The clock.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public FollowUpVerb(IReadOnlyDictionary<string, string?> environment, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(clock);
        _environment = environment;
        _clock = clock;
    }

    // Tests: IANA ids need ICU off Linux, and the build is invariant-globalization; a short lock wait.
    internal FollowUpVerb(IReadOnlyDictionary<string, string?> environment, TimeProvider clock, Func<string, TimeZoneInfo> findTimeZone, TimeSpan? lockWait = null)
        : this(environment, clock)
    {
        _findTimeZone = findTimeZone;
        _lockWait = lockWait ?? _lockWait;
    }

    /// <summary>Runs the verb.</summary>
    /// <param name="args">The arguments after <c>followup</c>.</param>
    /// <param name="io">The console.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public async Task<int> RunAsync(IReadOnlyList<string> args, VerbIo io, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(io);

        var verb = args.Count > 0 ? args[0] : string.Empty;

        // Spec 46 Unattended and job runs: only the owner's own words set a reply watch or cancel; a run without him may list (AC-5's line).
        if (verb != "list" && _environment.TryGetValue("ZYGGY_HOOKS", out var hooks) && hooks == "off")
        {
            await io.Error.WriteAsync("remind: refused in an unattended run\n").ConfigureAwait(false);
            return Refused;
        }

        var (request, usage) = Parse(verb, args.Skip(1).ToArray());
        if (request is null)
        {
            return await FailAsync(io, Usage, usage!).ConfigureAwait(false);
        }

        if (request.Days is { } days && MaxReplyDays() is var max && (days < 1 || days > max))
        {
            return await FailAsync(io, Usage, $"--days must be 1 to {max.ToString(CultureInfo.InvariantCulture)} (followups.maxReplyDays)").ConfigureAwait(false);
        }

        if (Zone() is not { } zone)
        {
            return await FailAsync(io, Configuration, "configuration error: ZYGGY_TIMEZONE is not set or not a known time zone").ConfigureAwait(false);
        }

        var paths = new ReminderPaths(_environment);
        var now = _clock.GetUtcNow();
        if (verb == "list")
        {
            return await ListAsync(io, paths, request, zone, now).ConfigureAwait(false);
        }

        using var held = await ReminderLock.AcquireAsync(paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return await FailAsync(io, Configuration, "store busy: " + paths.LockFile).ConfigureAwait(false);
        }

        if (FollowUpStore.Load(paths) is not { } document)
        {
            return await FailAsync(io, Configuration, "store unreadable: " + paths.FollowUpsFile).ConfigureAwait(false);
        }

        var items = document.Items.Where(i => !Expired(i, now)).ToList();
        var (index, missing) = Find(items, request.Number, now);
        if (index < 0)
        {
            return await FailAsync(io, Unknown, missing!).ConfigureAwait(false);
        }

        var item = items[index];
        var (changed, line, refusal) = verb == "reply" ? Reply(item, request.Days!.Value, zone, now) : Cancel(item, now);
        if (changed is null)
        {
            return await FailAsync(io, Unknown, refusal!).ConfigureAwait(false);
        }

        items[index] = changed;
        FollowUpStore.Save(paths, document with { Items = items });
        await io.Out.WriteAsync(line + "\n").ConfigureAwait(false);
        return 0;
    }

    private static (FollowUp? Item, string? Line, string? Refusal) Reply(FollowUp item, int days, TimeZoneInfo zone, DateTimeOffset now)
    {
        var until = item.Sent.AddDays(days);
        var watched = item with { ReplyDays = days, ReplyUntil = until };
        if (item.State == FollowUpState.Closed)
        {
            if (until <= now)
            {
                return (null, null, $"{item.Id} is closed and {days.ToString(CultureInfo.InvariantCulture)} days from its send have passed");
            }

            watched = watched with { State = FollowUpState.Watching, Closed = null };
        }
        else if (!item.IsActive)
        {
            return (null, null, $"{item.Id} is {FollowUpWire.ToWire(item.State)} and takes no reply watch");
        }

        return (watched, $"{item.Id} reply watch until {Day(until, zone)}", null);
    }

    private static (FollowUp? Item, string? Line, string? Refusal) Cancel(FollowUp item, DateTimeOffset now) => item.IsActive
        ? (item with { State = FollowUpState.Cancelled, Closed = now }, $"{item.Id} cancelled", null)
        : (null, null, $"{item.Id} is {FollowUpWire.ToWire(item.State)}");

    // A number, or 0 for `last`: the newest follow-up of the caller's session, else (no session variable) the newest of the last 30 minutes.
    private (int Index, string? Missing) Find(List<FollowUp> items, int number, DateTimeOffset now)
    {
        if (number > 0)
        {
            var index = items.FindIndex(i => i.Number == number);
            return index < 0 ? (-1, $"unknown follow-up F{number.ToString(CultureInfo.InvariantCulture)}") : (index, null);
        }

        var session = _environment.TryGetValue("CLAUDE_SESSION_ID", out var value) && !string.IsNullOrEmpty(value) ? value : null;
        var candidates = session is not null
            ? items.Where(i => i.Session == session)
            : items.Where(i => i.Sent >= now - LastWindow);
        var newest = candidates.OrderByDescending(i => i.Number).FirstOrDefault();
        return newest is not null
            ? (items.IndexOf(newest), null)
            : (-1, session is not null ? "no follow-up of this session" : "no follow-up sent in the last 30 minutes");
    }

    private static async Task<int> ListAsync(VerbIo io, ReminderPaths paths, FollowUpRequest request, TimeZoneInfo zone, DateTimeOffset now)
    {
        if (FollowUpStore.Load(paths) is not { } document)
        {
            return await FailAsync(io, Configuration, "store unreadable: " + paths.FollowUpsFile).ConfigureAwait(false);
        }

        var shown = document.Items
            .Where(i => i.IsActive || (request.All && !Expired(i, now)))
            .OrderBy(i => i.Number)
            .Select(i => request.Json ? FollowUpStore.ToJsonLine(i) : ListLine(i, zone))
            .ToList();
        await io.Out.WriteAsync(shown.Count == 0 ? "no follow-ups\n" : string.Concat(shown.Select(l => l + "\n"))).ConfigureAwait(false);
        return 0;
    }

    private static string ListLine(FollowUp item, TimeZoneInfo zone)
    {
        var first = item.To.Concat(item.Cc).FirstOrDefault() ?? "-";
        var sent = TimeZoneInfo.ConvertTime(item.Sent, zone).ToString("ddd d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
        var watch = item.ReplyUntil is { } until ? "reply watch until " + Day(until, zone) : "no reply watch";
        return $"{item.Id} {FollowUpWire.ToWire(item.State)} {first} \"{item.Subject}\" sent {sent}, {watch}";
    }

    private static string Day(DateTimeOffset at, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(at, zone).ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);

    private static bool Expired(FollowUp item, DateTimeOffset now) => item.Closed is { } closed && now - closed > KeepClosed;

    private static (FollowUpRequest? Request, string? Usage) Parse(string verb, string[] rest)
    {
        switch (verb)
        {
            case "list":
                return rest.All(a => a is "--all" or "--json")
                    ? (new FollowUpRequest(0, null, rest.Contains("--all"), rest.Contains("--json")), null)
                    : (null, UsageText);
            case "cancel":
                return rest is [var id] && Number(id) is > 0 and var number ? (new FollowUpRequest(number, null, false, false), null) : (null, UsageText);
            case "reply":
                return rest is [var target, "--days", var text]
                    && (target == "last" ? 0 : Number(target)) is >= 0 and var which
                    && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var days)
                    ? (new FollowUpRequest(which, days, false, false), null)
                    : (null, UsageText);
            default:
                return (null, $"unknown verb '{ShellText.Prefix(verb, 40)}' ({UsageText})");
        }
    }

    // F<n> → n; anything else → -1.
    private static int Number(string id) =>
        id.Length > 1 && id[0] == 'F' && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : -1;

    private static async Task<int> FailAsync(VerbIo io, int exit, string message)
    {
        await io.Error.WriteAsync(Prefix + message + "\n").ConfigureAwait(false);
        return exit;
    }

    // Central's node.json followups.maxReplyDays; its default when the file is absent, refused, or not Central's.
    private int MaxReplyDays()
    {
        var read = NodeConfigurationReader.Read(NodeConfigurationReader.ResolvePath(null, _environment));
        return read.IsOk ? read.Configuration!.FollowUps.MaxReplyDays : new FollowUpSettings().MaxReplyDays;
    }

    private TimeZoneInfo? Zone()
    {
        var id = _environment.TryGetValue("ZYGGY_TIMEZONE", out var value) && !string.IsNullOrEmpty(value) ? value : null;
        if (id is null)
        {
            return null;
        }

        try
        {
            return _findTimeZone(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }

    // Number 0 means `last`.
    private sealed record FollowUpRequest(int Number, int? Days, bool All, bool Json);
}
