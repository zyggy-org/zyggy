using System.CommandLine;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Memory;
using Zyggy.Core.Problems;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Verbs;

namespace Zyggy.Cli.Commands;

/// <summary>
/// <c>zyggy problem submit</c> (deliverable 48, Behavior §2 "Intake"): the owner's problem, pasted in Central's conversation, sent as a
/// <c>kind: problem</c> job to the one machine publishing the project; to a work machine only its title. The checks run in the spec's
/// order and the first that fails decides the exit; nothing is written then. Ordering, option reading and rendering only — every
/// decision is in Core (<see cref="ProblemIntake"/>, <see cref="JobSubmitter"/>). The problem text is never echoed.
/// </summary>
internal static class ProblemCommand
{
    public static Command Create(CliEnvironment environment, VerbIo io, Action<IServiceCollection>? configure)
    {
        var project = new Option<string>("--project") { Description = "The project: a name one machine's registry file publishes.", Required = true };
        var agent = new Option<string?>("--agent") { Description = "The subagent to run (the project's default when absent)." };
        var title = new Option<string?>("--title") { Description = "One line naming the problem; required for a work machine, else the problem's first line." };
        var timeout = new Option<int?>("--timeout") { Description = "The time limit in minutes (1–1440; the node's default when absent)." };
        var maxTurns = new Option<int?>("--max-turns") { Description = "The run's own turn limit (at least 1; the node's default when absent)." };
        var source = new Argument<string?>("problem") { Description = "A file holding the problem, or - for standard input; never for a work machine.", Arity = ArgumentArity.ZeroOrOne };
        var submit = new Command("submit", "Central, in the owner's session: send a pasted problem to the one machine publishing the project.")
        {
            project, agent, title, timeout, maxTurns, source, BusHost.ConfigOption, BusHost.VerboseOption,
        };
        submit.SetAction((parseResult, ct) => SubmitAsync(
            environment,
            io,
            configure,
            parseResult,
            new ProblemSubmission(parseResult.GetValue(project)!, parseResult.GetValue(agent), parseResult.GetValue(title), parseResult.GetValue(timeout), parseResult.GetValue(maxTurns), parseResult.GetValue(source) is not null),
            parseResult.GetValue(source),
            ct));
        return new Command("problem", "Problems handled on a laptop (deliverable 48).") { submit };
    }

    private static async Task<int> SubmitAsync(
        CliEnvironment environment,
        VerbIo io,
        Action<IServiceCollection>? configure,
        ParseResult parseResult,
        ProblemSubmission submission,
        string? source,
        CancellationToken ct)
    {
        // 1. Only the owner's own session on Central (Behavior §2): never an unattended run, never a laptop.
        if (environment.HooksOff || environment.Get("ZYGGY_JOB") is not null)
        {
            return await RefuseOutsideCentralAsync(io);
        }

        (NodeConfiguration? configuration, int exitCode) = BusHost.LoadConfiguration(parseResult, environment, io);
        if (configuration is null)
        {
            return exitCode;
        }

        if (configuration.Machine != MachineName.Central)
        {
            return await RefuseOutsideCentralAsync(io);
        }

        // 2. Usage that does not depend on the target.
        if (ProblemIntake.CheckUsage(submission) is { } usage)
        {
            return await RenderAsync(io, usage);
        }

        if (configuration.SignWith is null)
        {
            return BusHost.ConfigurationError(io, "signWith missing");
        }

        string? patternsError = null;
        await using ServiceProvider services = BusHost.BuildServices(configuration, parseResult.GetValue(BusHost.VerboseOption), environment, s =>
        {
            patternsError = s.AddSecretPatterns(environment.Variables);
            configure?.Invoke(s);
        });
        if (patternsError is not null)
        {
            return BusHost.ConfigurationError(io, patternsError);
        }

        int checkout = await BusHost.CheckCheckoutAsync(services, configuration, io, ct);
        if (checkout != ExitCodes.Ok)
        {
            return checkout;
        }

        // 3–5. Routing, the work signals and the capability, on the registry files as the bus has them now.
        BusSyncResult pulled = await services.GetRequiredService<BusRepository>().PullAsync(ct);
        if (!pulled.Succeeded)
        {
            return BusHost.ConfigurationError(io, "bus pull failed: " + pulled.Detail);
        }

        IReadOnlyList<RegistryDocument> registries;
        try
        {
            registries = await services.GetRequiredService<BusInventory>().RegistryAsync(ct);
        }
        catch (BusBusyException ex)
        {
            return BusHost.ConfigurationError(io, ex.Message);
        }

        ProblemIntake intake = services.GetRequiredService<ProblemIntake>();
        ProblemTarget? target = intake.Route(submission.Project, registries, out ProblemRefusal? refused);
        if (target is null)
        {
            return await RenderAsync(io, refused!);
        }

        // 6. Usage that depends on the target's kind; only then is a problem text read.
        if (ProblemIntake.CheckTargetUsage(submission, target) is { } targetUsage)
        {
            return await RenderAsync(io, targetUsage);
        }

        string? text = null;
        if (!target.Work)
        {
            try
            {
                text = source == "-" ? await io.In.ReadToEndAsync(ct) : await File.ReadAllTextAsync(source!, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                await io.Error.WriteLineAsync($"zyggy: problem: cannot read {source}");
                return ExitCodes.Usage;
            }
        }

        // 7. Patterns and size, then the job.
        if (intake.Build(submission, target, text, out JobRequest? request) is { } built)
        {
            return await RenderAsync(io, built);
        }

        SubmitResult result = await services.GetRequiredService<JobSubmitter>().SubmitAsync(request!, ct);
        EnvelopeId? written = result switch
        {
            Submitted submitted => submitted.Id,
            SubmitDeferred deferred => deferred.Id,
            _ => null,
        };

        // The register entry (ids, machine, project, title; never the text) before the result line, which `zyggy submit` renders the
        // same way for every outcome; for a work machine then the detail command.
        if (written is { } id)
        {
            await services.GetRequiredService<ProblemRegister>().AddAsync(id, target.Machine, submission.Project, request!.Description!, ct);
        }

        int exit = await SubmitCommand.RenderAsync(io, configuration, target.Machine, result);
        if (written is { } detailId && target.Work)
        {
            await io.Out.WriteLineAsync($"paste the detail on {target.Machine.Value}: zyggy problem detail {detailId.Value} <file | ->");
        }

        return exit;
    }

    private static async Task<int> RefuseOutsideCentralAsync(VerbIo io)
    {
        await io.Error.WriteLineAsync("zyggy: refused: problem submit runs only in the owner's session on central");
        return ExitCodes.Configuration;
    }

    private static async Task<int> RenderAsync(VerbIo io, ProblemRefusal refusal)
    {
        switch (refusal.Kind)
        {
            case ProblemRefusalKind.Usage:
                await io.Error.WriteLineAsync($"zyggy: {refusal.Field}: {refusal.Detail}");
                return ExitCodes.Usage;
            case ProblemRefusalKind.Pattern:
                await io.Error.WriteLineAsync("zyggy: refused: " + refusal.Detail);
                return ExitCodes.Refused;
            default:
                await io.Error.WriteLineAsync("zyggy: refused: " + refusal.Detail);
                return ExitCodes.Configuration;
        }
    }
}
