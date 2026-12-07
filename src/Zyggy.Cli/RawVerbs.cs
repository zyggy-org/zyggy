using Zyggy.Core.Brief;
using Zyggy.Core.Hub;
using Zyggy.Core.Jobs;
using Zyggy.Core.LinkedIn;
using Zyggy.Core.M365;
using Zyggy.Core.Memory;
using Zyggy.Core.Reminders;
using Zyggy.Core.Verbs;

namespace Zyggy.Cli;

/// <summary>
/// The verbs that replace template scripts (spec 33): <c>memory remember</c> and <c>m365 …</c>; <c>memory archive …</c> (spec 37); the morning brief's <c>brief …</c> (spec 35); <c>linkedin …</c> (spec 36); and the memory MCP server <c>hub</c> (spec 11). They take their arguments unchanged, <c>--</c> included, so their own parsers
/// keep the scripts' usage texts and exit codes; System.CommandLine never parses them. They build no host.
/// </summary>
internal static class RawVerbs
{
    public static bool TryDispatch(string[] args, CliEnvironment environment, out Task<int> run)
    {
        if (args is ["memory", "remember", .. var rest])
        {
            run = new RememberVerb(environment.Variables, TimeProvider.System).RunAsync(rest, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        if (args is ["memory", "archive", .. var archive])
        {
            run = new ArchiveVerb(environment.Variables, TimeProvider.System).RunAsync(archive, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        if (args is ["m365", .. var m365])
        {
            run = new M365VerbHost(environment.Variables).RunAsync(m365, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        if (args is ["brief", .. var brief])
        {
            run = new BriefVerbHost(environment.Variables).RunAsync(brief, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        if (args is ["hub", .. var hub])
        {
            run = new HubVerb(environment.Variables, TimeProvider.System).RunAsync(hub, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        if (args is ["hook", .. var hook])
        {
            run = JobHookVerb.ForThisSystem().RunAsync(hook, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        // Spec 46: the owner's reminders, its own parser and exit codes.
        if (args is ["remind", .. var remind])
        {
            run = new RemindVerb(environment.Variables, TimeProvider.System).RunAsync(remind, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        if (args is ["followup", .. var followUp])
        {
            run = new FollowUpVerb(environment.Variables, TimeProvider.System).RunAsync(followUp, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        if (args is ["linkedin", .. var linkedin])
        {
            run = new LinkedInVerbHost(environment.Variables).RunAsync(linkedin, VerbIo.FromConsole(), CancellationToken.None);
            return true;
        }

        run = Task.FromResult(0);
        return false;
    }
}
