using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 62 slice 10 through the production Node host: a signed <c>project_add</c> job from <c>central</c> reaches <c>home-laptop</c>,
/// whose <c>node.json</c> allows clones from one URL prefix (<c>projects.cloneFrom</c>). AC-19: a URL outside that list, a root outside
/// <c>devRoots</c>, a name that already resolves, a folder that already exists, and a forbidden field each give the reason of the spec's
/// Failure modes table, before any process starts: no <c>git clone</c>, no model, no new folder. AC-22: the envelope routes and is read
/// like any job, and a forbidden field is refused by the parser.
/// </summary>
public sealed class ProjectAddRefusalTests : IAsyncLifetime
{
    private const string NewName = "newproj";

    private const string AllowedPrefix = "https://git.example.test/alice/";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private NodeHostHarness _harness = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await NodeHostHarness.CreateAsync(CancellationToken.None);

        // The machine's owner allows clones from one prefix (Q3): written beside the harness's own keys.
        JsonNode json = JsonNode.Parse(await File.ReadAllTextAsync(_harness.NodeJsonPath))!;
        json["projects"] = new JsonObject { ["cloneFrom"] = new JsonArray(AllowedPrefix) };
        await File.WriteAllTextAsync(_harness.NodeJsonPath, json.ToJsonString());
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    private string Target => Path.Combine(_harness.ProjectsRoot, NewName);

    // AC-19: each of the node's own checks refuses with the Failure modes table's reason and detail, and nothing is cloned or created
    // (the target folder is absent, -1 entries, or left as the owner made it, empty).
    [Theory]
    [InlineData("clone_url", "https://elsewhere.example.test/bob/newproj.git", "schema_unsupported", "schema_unsupported: clone_url\n", -1)]
    [InlineData("outside devRoots", AllowedPrefix + "newproj.git", "unknown_project", "unknown_project: outside devRoots\n", -1)]
    [InlineData("name resolves", AllowedPrefix + "calizr.git", "schema_unsupported", "schema_unsupported: exists\n", -1)]
    [InlineData("folder exists", AllowedPrefix + "newproj.git", "schema_unsupported", "schema_unsupported: exists\n", 0)]
    public async Task ProjectAdd_NodeCheckFails_RejectedWithTableReasonBeforeAnyProcess(string check, string cloneUrl, string reason, string body, int targetEntries)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _harness.ProjectAsync(ct, "calizr");
        string name = check == "name resolves" ? "calizr" : NewName;
        string? devRoot = check == "outside devRoots" ? Directory.CreateDirectory(_harness.Scratch.File("elsewhere")).FullName : null;
        if (check == "folder exists")
        {
            Directory.CreateDirectory(Target);
        }

        // Act
        Model report = await RunWithJobAsync(new JobFields(name, Kind: JobKind.ProjectAdd, CloneUrl: cloneUrl, DevRoot: devRoot), ct);

        // Assert
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            report.BodyText,
            Processes = Started(),
            TargetEntries = TargetEntries(),
        }.Should().BeEquivalentTo(
            new { Status = ReportStatus.Rejected, Reason = reason, BodyText = body, Processes = Array.Empty<string>(), TargetEntries = targetEntries },
            Log());
    }

    // AC-19: a project the owner made under devRoots after the node's last scan (one level down, team/newproj, so only the name can
    // find it) is found by a fresh scan before the name check: exists, never a second project of that name.
    [Fact]
    public async Task ProjectAdd_NameOfProjectMadeAfterLastScan_RejectedExists()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _harness.ProjectAsync(ct, "calizr");

        // Act
        Model report = await RunWithJobAsync(
            new JobFields(NewName, Kind: JobKind.ProjectAdd, CloneUrl: AllowedPrefix + "newproj.git"),
            ct,
            beforeSeed: () => _harness.ProjectAsync(ct, NewName, group: "team"));

        // Assert
        new { report.Report!.Status, report.Report.Reason, report.BodyText, Processes = Started() }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Rejected, Reason = "schema_unsupported", BodyText = "schema_unsupported: exists\n", Processes = Array.Empty<string>() }, Log());
    }

    // AC-19, AC-22: a field a project_add job may not carry is refused when the job is read, schema_unsupported, before any process.
    [Fact]
    public async Task ProjectAdd_WithForbiddenField_RejectedSchemaUnsupportedBeforeAnyProcess()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _harness.ProjectAsync(ct, "calizr");

        // Act: the factory refuses the field, so the signed job is turned into one with worktree: true and signed again under acme/1.
        Model report = await RunWithJobAsync(
            new JobFields(NewName, Kind: JobKind.ProjectAdd, CloneUrl: AllowedPrefix + "newproj.git"),
            ct,
            bytes => Resign(Encoding.UTF8.GetString(bytes).Replace("worktree: false\n", "worktree: true\n", StringComparison.Ordinal)));

        // Assert
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            AtIntake = await _harness.Bus.ExistsOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Rejected(NodeHostHarness.Acme, NodeHostHarness.HomeLaptop), report.Header.InReplyTo!), ct),
            Processes = Started(),
            TargetEntries = TargetEntries(),
        }.Should().BeEquivalentTo(new { Status = ReportStatus.Rejected, Reason = "schema_unsupported", AtIntake = true, Processes = Array.Empty<string>(), TargetEntries = -1 }, Log());
    }

    // Runs the host until it has published its registry, then seeds the job and waits for its one report.
    private async Task<Model> RunWithJobAsync(JobFields fields, CancellationToken ct, Func<byte[], byte[]>? mutate = null, Func<Task>? beforeSeed = null)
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

                    if (beforeSeed is not null)
                    {
                        await beforeSeed();
                    }

                    await _harness.Bus.SeedSignedJobAsync(NodeHostHarness.Central, NodeHostHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, "Add the project.\n", mutate: mutate, fields: fields, ct: ct);
                    seeded = true;
                    return false;
                }

                return (await _harness.ReportsOnMainAsync(ct)).Count == 1;
            },
            Limit,
            ct);
        exit.Should().Be(0, Log());
        return await _harness.ReportAsync((await _harness.ReportsOnMainAsync(ct)).Single(), ct);
    }

    // The processes a refusal must never start: a clone, or the model. The node's startup auth probe
    // (claude auth status) runs before any job is read and is not a process the refusal starts.
    private string[] Started() =>
        [.. _harness.Hooks.Calls.ToArray()
            .Where(c => HookedProcessRunner.SubCommand(c) == "clone" || c.FileName == FakeClaude.ExecutablePath)
            .Where(c => !(c.FileName == FakeClaude.ExecutablePath && c.Arguments.SequenceEqual(["auth", "status"])))
            .Select(c => c.FileName + " " + string.Join(' ', c.Arguments))];

    // A canonical-style file's signing input is the file minus its opening line and its sig line (golden README); HMAC under acme/1.
    private static byte[] Resign(string file)
    {
        string[] lines = file.Split('\n');
        string canonical = string.Join('\n', lines.Skip(1).Where(l => !l.StartsWith("sig: ", StringComparison.Ordinal)));
        string sig = Convert.ToHexStringLower(HMACSHA256.HashData(TestKeys.Secret1, Encoding.UTF8.GetBytes(canonical)));
        string signedLine = lines.Single(l => l.StartsWith("sig: ", StringComparison.Ordinal));
        return Encoding.UTF8.GetBytes(file.Replace(signedLine, "sig: hmac-sha256:" + sig, StringComparison.Ordinal));
    }

    private int TargetEntries() => Directory.Exists(Target) ? Directory.GetFileSystemEntries(Target).Length : -1;

    private string Log() => string.Join('\n', _harness.LogLines);
}
