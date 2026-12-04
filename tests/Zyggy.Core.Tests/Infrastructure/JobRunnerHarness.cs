using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Jobs;
using Zyggy.Core.Models;
using Zyggy.Core.Policy;
using Zyggy.Core.Registry;
using Zyggy.Core.Runs;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Infrastructure;

/// <summary>
/// A <see cref="JobRunner"/> over substitutes (plan 06 Step 1): an NSubstitute <see cref="IModelRunner"/> and <see cref="IPolicySource"/>
/// (returning <see cref="NodePolicy.Default"/>), the real <see cref="GitClient"/> over a <see cref="RecordingProcessRunner"/>, a fake clock
/// and a recording logger.
/// </summary>
internal sealed class JobRunnerHarness
{
    public static readonly DateTimeOffset T = new(2026, 9, 27, 14, 5, 0, TimeSpan.Zero);

    public static readonly MachineName Central = MachineName.Parse("central");

    public static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    public JobRunnerHarness(IModelRunner? model = null, RecordingProcessRunner? processes = null)
    {
        Processes = processes ?? new RecordingProcessRunner();
        Policy.GetAsync(Arg.Any<CancellationToken>()).Returns(_ => NodePolicy);
        if (model is null)
        {
            Model = Substitute.For<IModelRunner>();
            Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).Returns(Succeeded("done\n"));
        }
        else
        {
            Model = model;
        }
    }

    public IModelRunner Model { get; }

    public IPolicySource Policy { get; } = Substitute.For<IPolicySource>();

    /// <summary>Gets or sets the policy; its <c>devRoots</c> list <see cref="ScratchProject.ParentRoot"/> (plan 14 A10).</summary>
    public NodePolicy NodePolicy { get; set; } = NodePolicy.Default with { DevRoots = [ScratchProject.ParentRoot] };

    /// <summary>Gets the node's own scan the runner resolves a project name from; empty unless a test replaces it.</summary>
    public RegistrySnapshot Registry { get; } = new();

    public RecordingProcessRunner Processes { get; }

    public FakeTimeProvider Clock { get; } = new(T);

    /// <summary>Gets the options; <see cref="JobRunnerOptions.NodeDir"/> is a fresh temp directory (created only when a test writes into it), never the real per-OS default.</summary>
    /// <remarks><see cref="JobRunnerOptions.HookExecutable"/> is this test assembly: a file that exists, so the hook pre-flight passes (spec 15 AC-6).</remarks>
    public JobRunnerOptions Options { get; } = new()
    {
        NodeDir = Path.Combine(Path.GetTempPath(), "zyggy-unit", Guid.NewGuid().ToString("N"), "node"),
        HookExecutable = typeof(JobRunnerHarness).Assembly.Location,
    };

    public RecordingLogger<JobRunner> Log { get; } = new();

    /// <summary>Gets or sets a clock that replaces <see cref="Clock"/> for the runner (fault injection).</summary>
    public TimeProvider? ClockOverride { get; set; }

    /// <summary>Gets the withdrawal signal the runner shares with the listener (spec 61 slice 5).</summary>
    public RunWithdrawals Withdrawals { get; } = new();

    /// <summary>Gets or sets the node's rescan on a name miss (spec 62 §5); <see langword="null"/> means none, as outside a node.</summary>
    public Func<DateTimeOffset, CancellationToken, Task>? RescanOnMiss { get; set; }

    public JobRunner Build() =>
        new(Model, Policy, new GitClient(Processes, new GitClientOptions(), Clock), Processes, Registry, Microsoft.Extensions.Options.Options.Create(Options), ClockOverride ?? Clock, Log, Withdrawals)
        {
            RescanOnMiss = RescanOnMiss,
        };

    /// <summary>
    /// Runs <paramref name="job"/> while advancing <see cref="Clock"/> one second at a time until the run ends, so a wait on the runner's
    /// clock (spec 62: Finish's 5-second retry wait) passes without real time.
    /// </summary>
    public async Task<JobReply> RunAdvancingAsync(Model job)
    {
        var run = Build().RunAsync(job, CancellationToken.None);
        for (var tick = 0; tick < 600 && !run.IsCompleted; tick++)
        {
            Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1, CancellationToken.None);
        }

        return await run;
    }

    /// <summary>A signed job from central to the home laptop with <paramref name="fields"/>.</summary>
    public static async Task<Model> JobAsync(JobFields fields, string body = "Investigate 502.\n", EnvelopeId? id = null)
    {
        var store = await TestKeys.StoreWithBothAsync(CancellationToken.None);
        return await TestEnvelopes.SignedJobAsync(Central, HomeLaptop, store, TestKeys.Acme1, body, CancellationToken.None, id, fields);
    }

    /// <summary>The single <see cref="ModelRunRequest"/> the model substitute received.</summary>
    public ModelRunRequest Request() =>
        (ModelRunRequest)Model.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IModelRunner.RunAsync)).GetArguments()[0]!;

    public static ModelRunResult Succeeded(string? resultText) =>
        new(ModelRunOutcome.Succeeded, null, null, resultText, null, 0.42m, 12, TimeSpan.FromSeconds(65), "claude-sonnet-4-5", 1200, 300, 0, 0);

    public static ModelRunResult Failed(RunFailureReason reason, string detail, string? lastText = null) =>
        new(ModelRunOutcome.Failed, reason, detail, null, null, null, null, TimeSpan.FromSeconds(3), null, null, null, 1, 0) { LastAssistantText = lastText };
}
