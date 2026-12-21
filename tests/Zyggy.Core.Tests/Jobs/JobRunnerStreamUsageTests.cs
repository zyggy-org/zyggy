using System.Text;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Models;
using Zyggy.Core.Runs;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>
/// Spec 70 slice 1 (AC-1): a run whose usage the node counted from the stream has the usage line right after the cause, whatever the
/// failure; any other run's body is as before, with the blank line straight after the cause.
/// </summary>
public sealed class JobRunnerStreamUsageTests : IDisposable
{
    private const string UsageLine = "usage: counted by the node from the stream, no cost: the run gave no result line";

    private readonly ScratchProject _project = ScratchProject.Create();

    private readonly JobRunnerHarness _h = new();

    public void Dispose() => _project.Dispose();

    public static TheoryData<RunFailureReason, string, string?> Failures => new()
    {
        { RunFailureReason.Timeout, ModelFailureDetail.Timeout, null },
        { RunFailureReason.ClaudeError, ModelFailureDetail.NoResult, null },
        { RunFailureReason.ModelUnavailable, ModelFailureDetail.ModelMismatch, "claude-opus-5-5" },
    };

    // AC-1: the line after the cause is the usage line, then the blank line.
    [Theory]
    [MemberData(nameof(Failures))]
    public async Task RunAsync_FailureWithStreamUsage_UsageLineFollowsTheCause(RunFailureReason reason, string detail, string? model)
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(reason, detail) with { UsageFromStream = true, Model = "claude-sonnet-5-5" });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, Model: model));

        // Act
        JobReply reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Encoding.UTF8.GetString(reply.Body.Span).Split('\n')[1..3].Should().Equal(UsageLine, string.Empty);
    }

    // A claude_error without a detail still names its cause as unknown, the usage line after it.
    [Fact]
    public async Task RunAsync_ClaudeErrorWithoutDetail_CauseUnknownThenUsageLine()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(RunFailureReason.ClaudeError, ModelFailureDetail.NoResult) with { FailureDetail = null, UsageFromStream = true });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        JobReply reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Encoding.UTF8.GetString(reply.Body.Span).Split('\n')[..2].Should().Equal("claude_error: unknown", UsageLine);
    }

    // AC-1: with a result line (no stream usage) the body keeps its blank line straight after the cause.
    [Theory]
    [MemberData(nameof(Failures))]
    public async Task RunAsync_FailureWithoutStreamUsage_BlankLineFollowsTheCause(RunFailureReason reason, string detail, string? model)
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(reason, detail) with { Model = "claude-sonnet-5-5" });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, Model: model));

        // Act
        JobReply reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Encoding.UTF8.GetString(reply.Body.Span).Split('\n')[1].Should().BeEmpty();
    }
}
