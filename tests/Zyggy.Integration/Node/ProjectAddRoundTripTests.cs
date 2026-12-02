using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 62 slice 11 through the production Node host on <c>home-laptop</c> and the in-process <c>zyggy</c> on <c>central</c>, each in its
/// own bus checkout: the source of a clone is a local bare repository under a prefix of <c>projects.cloneFrom</c>. AC-18: <c>zyggy project
/// add</c> clones into the <c>devRoots</c> entry, adds <c>.claude/</c> (never committed), publishes the project, and a job by its name sent
/// right after runs; the node advertises <c>project-add</c> with that list. AC-23: a clone that fails ends <c>failed</c> /
/// <c>git_error: clone (…)</c> and removes only the folder the run made. Q5: a work machine is refused at the sender without the owner's go.
/// </summary>
public sealed class ProjectAddRoundTripTests : IAsyncLifetime
{
    private const string NewName = "newproj";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(120);

    private NodeHostHarness _harness = null!;

    private string Sources => _harness.Scratch.File("sources");

    private string Target => Path.Combine(_harness.ProjectsRoot, NewName);

    private string CentralNodeJson { get; set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        _harness = await NodeHostHarness.CreateAsync(ct);
        Directory.CreateDirectory(Sources);

        // The machine's owner allows clones from the sources folder only (Q3), written beside the harness's own keys.
        JsonNode json = JsonNode.Parse(await File.ReadAllTextAsync(_harness.NodeJsonPath, ct))!;
        json["projects"] = new JsonObject { ["cloneFrom"] = new JsonArray(SourceUrl(string.Empty)) };
        await File.WriteAllTextAsync(_harness.NodeJsonPath, json.ToJsonString(), ct);
        CentralNodeJson = WriteCentralNodeJson(null);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-18: one command clones, the node adds .claude/ without committing it, publishes the project and advertises project-add; a job by
    // the new name sent right after the report runs done.
    [Fact]
    public async Task ProjectAdd_AllowedSource_ClonedPublishedAndNextJobByNameRuns()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string url = await SourceAsync(NewName, ct);
        (int Exit, VerbConsole Console)? add = null;
        (int Exit, VerbConsole Console)? next = null;
        string? untouched = null;

        // Act
        int exit = await _harness.RunUntilAsync(
            async () =>
            {
                if (add is null)
                {
                    if (!await AdvertisesAsync(ct))
                    {
                        return false;
                    }

                    // Central's own node keeps its checkout current; here nothing runs there, so it pulls the published registry.
                    await _harness.Bus.RunGitAsync(_harness.Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);
                    add = await CliAsync(["project", "add", url, "--to", "home-laptop"], ct);
                    return add.Value.Exit != 0;
                }

                int reports = (await _harness.ReportsOnMainAsync(ct)).Count;
                if (next is null && reports == 1)
                {
                    // Before the next job's fake model edits the project: the clone's history and index, and the source's, are the one
                    // commit of the source; .claude/ is neither staged nor committed nor pushed. (Not `git status`: the node cloned with
                    // this machine's git configuration, the fixture reads with an isolated one, so line endings could differ.)
                    untouched = string.Join(
                        '|',
                        await _harness.Bus.RunGitAsync(Target, ["rev-list", "--count", "HEAD"], ct),
                        await _harness.Bus.RunGitAsync(Target, ["ls-files"], ct),
                        await _harness.Bus.RunGitAsync(Target, ["diff", "--cached", "--name-only"], ct),
                        await _harness.Bus.RunGitAsync(Path.Combine(Sources, NewName + ".git"), ["rev-list", "--count", "main"], ct));
                    next = await CliAsync(["submit", "--to", "home-laptop", "--project", NewName, "--allowed-tools", "Read", "Read README.md and finish with a REPORT section.\n"], ct);
                    return next.Value.Exit != 0;
                }

                return reports == 2;
            },
            Limit,
            ct);

        // Assert
        IReadOnlyList<string> paths = await _harness.ReportsOnMainAsync(ct);
        Model? added = paths.Count > 0 ? await _harness.ReportAsync(paths[0], ct) : null;
        Model? ran = paths.Count > 1 ? await _harness.ReportAsync(paths[1], ct) : null;
        RegistryDocument? registry = await _harness.RegistryOnMainAsync(NodeHostHarness.HomeLaptop, ct);
        new
        {
            Exit = exit,
            AddExit = add?.Exit,
            NextExit = next?.Exit,
            Added = new { added?.Report!.Status, added?.Report!.Reason, added?.BodyText },
            Ran = new { ran?.Report!.Status, ran?.Report!.Reason },
            Readme = File.Exists(Path.Combine(Target, "README.md")),
            Claude = Directory.Exists(Path.Combine(Target, ".claude")),
            Untouched = untouched,
            Published = registry?.Projects.Any(p => p.Name == NewName),
            Advertised = registry?.Capabilities.Contains(RegistryDocument.ProjectAddCapability),
        }.Should().BeEquivalentTo(
            new
            {
                Exit = 0,
                AddExit = 0,
                NextExit = 0,
                Added = new { Status = (ReportStatus?)ReportStatus.Done, Reason = (string?)null, BodyText = $"project {NewName} at {Path.GetFullPath(Target)}, published\n" },
                Ran = new { Status = (ReportStatus?)ReportStatus.Done, Reason = (string?)null },
                Readme = true,
                Claude = true,
                Untouched = "1|README.md||1",
                Published = true,
                Advertised = true,
            },
            Log(add, next));
    }

    // AC-23: a source under an allowed prefix that does not exist fails the clone with git's line; the folder the run would have made is
    // gone and a sibling folder of the owner's is untouched.
    [Fact]
    public async Task ProjectAdd_CloneFails_FailedGitErrorAndOnlyItsOwnFolderRemoved()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string sibling = Directory.CreateDirectory(Path.Combine(_harness.ProjectsRoot, "sibling")).FullName;
        await File.WriteAllTextAsync(Path.Combine(sibling, "keep.txt"), "the owner's\n", ct);
        var fields = new JobFields(NewName, Kind: JobKind.ProjectAdd, CloneUrl: SourceUrl("missing.git"));

        // Act
        Model report = await RunWithJobAsync(fields, ct);

        // Assert
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            CloneLine = report.BodyText.StartsWith("git_error: clone (fatal: ", StringComparison.Ordinal) && report.BodyText.EndsWith(")\n", StringComparison.Ordinal),
            TargetExists = Directory.Exists(Target),
            Sibling = await File.ReadAllTextAsync(Path.Combine(sibling, "keep.txt"), ct),
        }.Should().BeEquivalentTo(
            new { Status = ReportStatus.Failed, Reason = "git_error", CloneLine = true, TargetExists = false, Sibling = "the owner's\n" },
            report.BodyText + "\n" + string.Join('\n', _harness.LogLines));
    }

    // Q5: a machine of the sender's supervision.workMachines is refused at the sender unless the owner gave the go for this job
    // (--owner-go): exit 2, nothing on the bus.
    [Fact]
    public async Task ProjectAdd_ToWorkMachineWithoutOwnersGo_RefusedNothingOnTheBus()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string outbound = Directory.CreateDirectory(_harness.Scratch.File("outbound")).FullName;
        CentralNodeJson = WriteCentralNodeJson($"\"supervision\": {{ \"workMachines\": [\"home-laptop\"], \"outboundPaths\": [{JsonValue.Create(outbound).ToJsonString()}] }}");
        string before = await _harness.Bus.HeadShaAsync(ct);

        // Act
        var (exit, console) = await CliAsync(["project", "add", SourceUrl(NewName + ".git"), "--to", "home-laptop"], ct);

        // Assert
        new { Exit = exit, Head = await _harness.Bus.HeadShaAsync(ct), WorkMachine = console.Stderr.Contains("work machine", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 2, Head = before, WorkMachine = true }, console.Stderr);
    }

    // Q6: a clone puts new content on a machine and needs the owner's go, which an unattended run (ZYGGY_HOOKS=off) never has: exit 3,
    // nothing on the bus.
    [Fact]
    public async Task ProjectAdd_UnattendedRun_RefusedNothingOnTheBus()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string before = await _harness.Bus.HeadShaAsync(ct);

        // Act
        var (exit, console) = await CliAsync(["project", "add", SourceUrl(NewName + ".git"), "--to", "home-laptop"], ct, hooksOff: true);

        // Assert
        new { Exit = exit, Head = await _harness.Bus.HeadShaAsync(ct), Unattended = console.Stderr.Contains("unattended", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 3, Head = before, Unattended = true }, console.Stderr);
    }

    // A file:// URL of a source under the sources folder; the empty name gives the folder's own prefix, ending in /.
    private string SourceUrl(string name) => new Uri(Path.Combine(Sources, "x")).AbsoluteUri[..^1] + name;

    // A bare repository with one commit (README.md, no .claude/) under the sources folder; returns its URL.
    private async Task<string> SourceAsync(string name, CancellationToken ct)
    {
        string bare = Path.Combine(Sources, name + ".git");
        string work = _harness.Scratch.File("source-work");
        await _harness.Bus.RunGitAsync(Sources, ["init", "-q", "--bare", "--initial-branch=main", bare], ct);
        await _harness.Bus.RunGitAsync(Sources, ["clone", "-q", bare, work], ct);
        await File.WriteAllTextAsync(Path.Combine(work, "README.md"), "A project brought in by zyggy project add.\n", ct);
        await _harness.Bus.RunGitAsync(work, ["add", "-A"], ct);
        await _harness.Bus.RunGitAsync(work, ["-c", "user.name=alice", "-c", "user.email=alice@example.test", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "first"], ct);
        await _harness.Bus.RunGitAsync(work, ["push", "-q", "origin", "HEAD:main"], ct);
        return SourceUrl(name + ".git");
    }

    private string WriteCentralNodeJson(string? extraTopLevelJson) =>
        NodeJson.Write(
            _harness.Scratch.File("config-central"),
            NodeHostHarness.Acme,
            NodeHostHarness.Central,
            TestKeys.Acme1,
            busLocalPath: _harness.Bus.SenderDir,
            remote: TestHost.Remote.HttpsUrl!.ToString(),
            secretsRoot: _harness.SecretsRoot,
            claudePath: FakeClaude.ExecutablePath,
            nodeDir: _harness.Scratch.File("node-central"),
            extraTopLevelJson: extraTopLevelJson);

    private async Task<bool> AdvertisesAsync(CancellationToken ct) =>
        await _harness.RegistryOnMainAsync(NodeHostHarness.HomeLaptop, ct) is { } registry && registry.Capabilities.Contains(RegistryDocument.ProjectAddCapability);

    // The verb in process on central's checkout, with the harness's doorbell, git environment and recorded processes.
    private Task<(int Exit, VerbConsole Console)> CliAsync(string[] args, CancellationToken ct, bool hooksOff = false) =>
        ZyggyCliInProcess.RunAsync(
            args,
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["ZYGGY_NODE_JSON"] = CentralNodeJson,
                ["ZYGGY_SECRET_PATTERNS"] = CliHarness.PatternsPath,
                ["ZYGGY_HOOKS"] = hooksOff ? "off" : null,
            },
            s =>
            {
                s.Configure<GitHubBusOptions>(o =>
                {
                    o.HandlerFactory = () => _harness.Head;
                    o.GitEnvironment = _harness.Bus.GitEnvironment;
                    o.Jitter = () => 0;
                });
                s.AddSingleton<IProcessRunner>(_harness.Hooks);
            },
            ct: ct);

    // Runs the host until it has published its registry, then seeds the job and waits for its one report.
    private async Task<Model> RunWithJobAsync(JobFields fields, CancellationToken ct)
    {
        var seeded = false;
        int exit = await _harness.RunUntilAsync(
            async () =>
            {
                if (!seeded)
                {
                    if (await _harness.RegistryOnMainAsync(NodeHostHarness.HomeLaptop, ct) is null)
                    {
                        return false;
                    }

                    await _harness.Bus.SeedSignedJobAsync(NodeHostHarness.Central, NodeHostHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, "Add the project.\n", fields: fields, ct: ct);
                    seeded = true;
                    return false;
                }

                return (await _harness.ReportsOnMainAsync(ct)).Count == 1;
            },
            Limit,
            ct);
        exit.Should().Be(0, string.Join('\n', _harness.LogLines));
        return await _harness.ReportAsync((await _harness.ReportsOnMainAsync(ct)).Single(), ct);
    }

    private string Log((int Exit, VerbConsole Console)? add, (int Exit, VerbConsole Console)? next) =>
        $"add: {add?.Console.Stdout}{add?.Console.Stderr}\nnext: {next?.Console.Stdout}{next?.Console.Stderr}\n" + string.Join('\n', _harness.LogLines);
}
