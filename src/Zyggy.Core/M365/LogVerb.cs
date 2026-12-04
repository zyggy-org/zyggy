using Zyggy.Core.M365.Guard;
using Zyggy.Core.Reminders;
using Zyggy.Core.Verbs;

namespace Zyggy.Core.M365;

/// <summary>
/// <c>zyggy m365 log</c>: the PostToolUse hook for the three m365 action tools — <c>m365-log.sh</c> (spec 23 D7, spec 33 AC-22). Appends
/// one body-free row to <c>actions.jsonl</c>; another tool is ignored. A failure to record is exit 2 with one stderr line, which Claude
/// Code shows to Claude (the action already ran). Needs no configuration and no Graph.
/// </summary>
internal sealed class LogVerb(M365VerbContext context) : IM365Verb
{
    private const string Prefix = "m365-log: ";

    /// <summary>Gets how long the verb waits for the reminder store's lock (another writer holds it for one write; a test shortens it).</summary>
    public TimeSpan FollowUpLockWait { get; init; } = TimeSpan.FromSeconds(10);

    public async Task<int> RunAsync(IReadOnlyList<string> args, VerbIo io, CancellationToken cancellationToken)
    {
        try
        {
            if (args.Count > 0)
            {
                return await FailAsync(io, "takes no arguments").ConfigureAwait(false);
            }

            var input = await io.In.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            using var hook = HookInput.Parse(input, requireToolInput: false);
            if (hook is null)
            {
                return await FailAsync(io, "hook input is not a PostToolUse object with tool_name").ConfigureAwait(false);
            }

            var now = context.Clock.GetUtcNow();
            if (ActionLog.BuildRow(hook.RootElement, now) is not { } row)
            {
                return 0;
            }

            var log = new ActionLog(new M365Paths(context.Environment).StateDirectory);
            try
            {
                log.Append(row);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return await FailAsync(io, $"could not append to {log.FilePath}").ConfigureAwait(false);
            }

            // Spec 46: after the row, an ok send starts a bounce watch; a failure to record it is one stderr line, never another exit code.
            if (await FollowUpCapture.AddAsync(hook.RootElement, row, now, context.Environment, FollowUpLockWait, cancellationToken).ConfigureAwait(false) is { } problem)
            {
                await io.Error.WriteAsync(Prefix + "follow-up not recorded: " + problem + "\n").ConfigureAwait(false);
            }

            return 0;
        }
#pragma warning disable CA1031 // A failure to record is reported, never thrown at Claude Code.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return await FailAsync(io, "internal error").ConfigureAwait(false);
        }
    }

    private static async Task<int> FailAsync(VerbIo io, string message)
    {
        await io.Error.WriteAsync(Prefix + message + "\n").ConfigureAwait(false);
        return 2;
    }
}
