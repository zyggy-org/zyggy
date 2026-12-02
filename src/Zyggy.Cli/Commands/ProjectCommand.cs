using System.CommandLine;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Verbs;

namespace Zyggy.Cli.Commands;

/// <summary>
/// <c>zyggy project add &lt;clone-url&gt; --to &lt;machine&gt; [--root &lt;devRoot&gt;] [--name &lt;folder&gt;] [--owner-go]</c> (spec 62 §8): sends a
/// signed, model-free <c>project_add</c> job; the target clones the repository into one of its <c>devRoots</c>, publishes the project and
/// reports. Option reading and rendering only: the request is Core's (<see cref="JobRequest.TryCreateProjectAdd"/>), the capability check
/// the submitter's; the allowed sources are the target's own check. A machine of <c>supervision.workMachines</c> is refused without
/// <c>--owner-go</c> (Q5). Exit codes as <c>zyggy submit</c>: 0 sent, 2 usage or refused, 3 configuration or an unattended run, 7 deferred.
/// </summary>
internal static class ProjectCommand
{
    public static Command Create(CliEnvironment environment, VerbIo io, Action<IServiceCollection>? configure)
    {
        var url = new Argument<string>("clone-url") { Description = "The repository to clone; the target allows only the URL prefixes of its own projects.cloneFrom." };
        var to = new Option<string>("--to") { Description = "The target machine (a lowercase label).", Required = true };
        var root = new Option<string?>("--root") { Description = "The target's devRoots entry to clone under (its first when absent)." };
        var name = new Option<string?>("--name") { Description = "The project's folder and registry name (the URL's last segment without .git when absent)." };
        var ownerGo = new Option<bool>("--owner-go") { Description = "The owner gave the go for this clone onto a work machine (supervision.workMachines)." };
        var add = new Command("add", "Bring a repository in as a project on a machine: it clones it into a devRoots entry, adds .claude/ when absent, and publishes it.")
        {
            url, to, root, name, ownerGo, BusHost.ConfigOption, BusHost.VerboseOption,
        };
        add.SetAction((parseResult, ct) => AddAsync(
            environment, io, configure, parseResult, parseResult.GetValue(url)!, parseResult.GetValue(to)!, parseResult.GetValue(root), parseResult.GetValue(name), parseResult.GetValue(ownerGo), ct));
        return new Command("project", "Projects on the owner's machines (zyggy project add ...).") { add };
    }

    private static async Task<int> AddAsync(
        CliEnvironment environment, VerbIo io, Action<IServiceCollection>? configure, ParseResult parseResult, string url, string to, string? root, string? name, bool ownerGo, CancellationToken ct)
    {
        // Q6: a clone puts new content on a machine; it needs the owner's go, which an unattended run never has.
        if (environment.HooksOff)
        {
            await io.Error.WriteLineAsync("zyggy: refused: an unattended run does not send a project_add");
            return ExitCodes.Configuration;
        }

        JobRequestError? error = JobRequest.TryCreateProjectAdd(to, url, root, name, out JobRequest? request);
        if (error is not null)
        {
            await io.Error.WriteLineAsync($"zyggy: {error.Field}: {error.Detail}");
            return ExitCodes.Usage;
        }

        (NodeConfiguration? configuration, int exitCode) = BusHost.LoadConfiguration(parseResult, environment, io);
        if (configuration is null)
        {
            return exitCode;
        }

        if (configuration.SignWith is null)
        {
            return BusHost.ConfigurationError(io, "signWith missing");
        }

        // Q5: a clone brings content onto a client's machine; the owner sees each one.
        if (configuration.Supervision.WorkMachines.Contains(request!.To) && !ownerGo)
        {
            await io.Error.WriteLineAsync($"zyggy: refused: {request.To.Value} is a work machine (supervision.workMachines): give --owner-go once the owner said yes to this clone");
            return ExitCodes.Usage;
        }

        await using ServiceProvider services = BusHost.BuildServices(configuration, parseResult.GetValue(BusHost.VerboseOption), environment, configure);
        int checkout = await BusHost.CheckCheckoutAsync(services, configuration, io, ct);
        if (checkout != ExitCodes.Ok)
        {
            return checkout;
        }

        SubmitResult result = await services.GetRequiredService<JobSubmitter>().SubmitAsync(request, ct);
        return await SubmitCommand.RenderAsync(io, configuration, request.To, result);
    }
}
