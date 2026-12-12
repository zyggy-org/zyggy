using System.Text;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>Spec 67 AC-7 (BR-7): <c>zyggy submit</c> refuses a body without a letter or a digit, on the argument and on stdin.</summary>
[Trait("Category", "Integration")]
public sealed class EmptyTaskSubmitTests : IAsyncLifetime
{
    private const string Refusal = "zyggy: body: the task text is empty (\"-\" is not read as standard input)\n";

    private CliHarness _harness = null!;

    private ScratchProject _project = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _project = await ScratchProject.CreateAsync(_harness.Bus, CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        _project.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-7: "-", " . " and blank on the argument are refused, exit 2, nothing written.
    [Theory]
    [InlineData("-")]
    [InlineData(" . ")]
    [InlineData("   ")]
    public async Task Submit_EmptyTaskOnArgument_ExitTwoNothingWritten(string body)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        int commits = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", _project.Path, body], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(2);
        console.Stderr.Should().Be(Refusal);
        console.Stdout.Should().BeEmpty();
        (await _harness.CommitCountOnMainAsync(ct)).Should().Be(commits);
        (await _harness.PorcelainAsync(_harness.Bus.SenderDir, ct)).Should().BeEmpty();
    }

    // AC-7: "-", " . ", blank and "--" on stdin are refused, exit 2, nothing written.
    [Theory]
    [InlineData("-\n")]
    [InlineData(" . \n")]
    [InlineData("  \n\n")]
    [InlineData("--\n")]
    public async Task Submit_EmptyTaskOnStdin_ExitTwoNothingWritten(string body)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        int commits = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", _project.Path], _harness.CentralNodeJson, stdin: body, ct: ct);

        // Assert
        exit.Should().Be(2);
        console.Stderr.Should().Be(Refusal);
        console.Stdout.Should().BeEmpty();
        (await _harness.CommitCountOnMainAsync(ct)).Should().Be(commits);
    }

    // AC-7: any Unicode letter or digit counts; "a", "é" and "7" are sent.
    [Theory]
    [InlineData("a")]
    [InlineData("é")]
    [InlineData(" 7 ")]
    public async Task Submit_TaskWithLetterOrDigit_Sent(string body)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", _project.Path, body], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        string id = console.Stdout.Split(' ')[1];
        Model job = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Jobs(CliHarness.Acme, CliHarness.HomeLaptop), EnvelopeId.Parse(id)), ct);
        job.Body.ToArray().Should().Equal(Encoding.UTF8.GetBytes(body + "\n"));
    }
}
