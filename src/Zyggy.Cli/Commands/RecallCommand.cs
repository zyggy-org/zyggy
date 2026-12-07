using System.CommandLine;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Memory;
using Zyggy.Core.Verbs;

namespace Zyggy.Cli.Commands;

/// <summary>
/// <c>zyggy recall</c> (deliverable 48, "Memory on request"): a session or job on a laptop asks Central what memory knows and prints the
/// answer. Exit 0 prints the answer text; exit 4 prints <c>memory: &lt;reason&gt;</c> when Central refused; exit 8 prints the fixed default
/// line; exit 3 when Central does not publish the capability <c>memory</c>. Writes no file outside the bus checkout. Ordering, option
/// reading and rendering only — every decision is in Core (<see cref="AskFlow.RecallAsync"/>). The question's text is never echoed.
/// </summary>
internal static class RecallCommand
{
    public static Command Create(CliEnvironment environment, VerbIo io, Action<IServiceCollection>? configure)
    {
        var wait = new Option<int?>("--wait") { Description = "Minutes to wait for Central's answer, 1-60 (default 10 in a session, 5 in a job run; never beyond the job's remaining time)." };
        var question = new Argument<string?>("question") { Description = "The question, at most 600 characters.", Arity = ArgumentArity.ZeroOrOne };
        var command = new Command("recall", "Ask Central what memory knows and print its answer; on a laptop, in a session or a job run.")
        {
            wait, question, BusHost.ConfigOption, BusHost.VerboseOption,
        };
        command.SetAction((parseResult, ct) => RunAsync(environment, io, configure, parseResult, parseResult.GetValue(wait), parseResult.GetValue(question), ct));
        return command;
    }

    private static async Task<int> RunAsync(
        CliEnvironment environment,
        VerbIo io,
        Action<IServiceCollection>? configure,
        ParseResult parseResult,
        int? wait,
        string? question,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            await io.Error.WriteLineAsync("zyggy: recall: give the question as the last argument");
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

        var request = new RecallRequest(
            environment.Get("CLAUDE_PROJECT_DIR") ?? Environment.CurrentDirectory,
            question,
            wait,
            environment.Get("ZYGGY_JOB"),
            environment.Get("ZYGGY_JOB_PROJECT"),
            environment.Get("ZYGGY_JOB_ENDS"));
        AskOutcome outcome = await services.GetRequiredService<AskFlow>().RecallAsync(request, ct);
        switch (outcome)
        {
            case AskAnswered { Decision.Fields.Kind: DecisionKind.Refuse } refused:
                await io.Error.WriteAsync("memory: " + Line(refused.Decision.Text));
                return ExitCodes.MemoryRefused;
            case AskAnswered answered:
                await io.Out.WriteAsync(Line(answered.Decision.Text));
                return ExitCodes.Ok;
            case AskUnanswered unanswered:
                if (unanswered.Why is not null)
                {
                    await io.Error.WriteLineAsync("zyggy: " + unanswered.Why);
                }

                await io.Out.WriteAsync("no answer; default: " + unanswered.Default + "\n");
                return ExitCodes.NoAnswer;
            case AskUnsupported unsupported:
                await io.Error.WriteLineAsync("zyggy: recall: " + unsupported.Detail);
                return ExitCodes.Configuration;
            case AskRefused { Usage: true } usage:
                await io.Error.WriteLineAsync("zyggy: recall: " + usage.Detail);
                return ExitCodes.Usage;
            case AskRefused refused:
                await io.Error.WriteLineAsync("zyggy: refused: " + refused.Detail);
                return ExitCodes.Refused;
            default:
                await io.Error.WriteLineAsync("zyggy: question not written: " + ((outcome as AskFailed)?.Detail ?? outcome.GetType().Name));
                return ExitCodes.Failed;
        }
    }

    /// <summary>The decision's text with exactly one final line break.</summary>
    private static string Line(string text) => text.TrimEnd('\r', '\n') + "\n";
}
