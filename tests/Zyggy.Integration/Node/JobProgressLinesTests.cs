using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Memory;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 65 slice 3 (AC-3, AC-8, the secret row of AC-9, AC-10): the job says what it is doing and which questions it settled itself. The
/// home laptop is the production node composition (the listener with the job runner and <c>tools/fake-claude</c>, lingering after its
/// stream) over its own checkout of a local bare repository; Central's <c>zyggy status --id</c> and <c>zyggy work</c> run in process over a
/// second checkout. The job's step and decided lines reach the record and are printed as quoted <c>job says</c> data; a line with a token
/// never leaves the laptop; a work machine publishes its lines; a mail job publishes none.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class JobProgressLinesTests : IAsyncLifetime
{
    // A GitHub token shape the golden patterns name, built here so no token sits in the source.
    private static readonly string Token = "ghp_" + new string('k', 36);

    private readonly HookedProcessRunner _hooks = TestHost.Hooks();

    private readonly RecordingLoggerProvider _log = new();

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

    private BusRepoFixture Bus => _harness.Bus;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        _harness = await CliHarness.CreateAsync(ct);
        _project = await WorktreeProject.CreateAsync(Bus, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        _log.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-8, AC-3: the fake job writes a decided line, a step line, and markers inside a thinking block, a tool input and a tool result; the
    // record holds the two lines with their label and time and decided_total 1; `zyggy status --id` prints both as `job says`, `zyggy work`
    // ends the job's line with its facts and prints the step line under it. None of the three hidden markers is anywhere.
    [Fact]
    public async Task RunningJob_StepAndDecidedLines_InRecordAndPrintedAsJobSays()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(["Read"], claimed: false, ct);

        // Act
        Observed seen = await RunAndObserveAsync(job, Node(), "progress-lines", scenarioDir: null, _harness.CentralNodeJson, ct);

        // Assert
        string all = seen.Record?.BodyText + seen.Status + seen.Work;
        new
        {
            Body = Regex.Replace(seen.Record?.BodyText ?? string.Empty, @"\d\d:\d\dZ", "HH:MMZ"),
            seen.Record?.Progress?.DecidedTotal,
            seen.Record?.Progress?.LinesWithheld,
            StatusStep = StatusStep().IsMatch(seen.Status),
            StatusDecided = StatusDecided().IsMatch(seen.Status),
            WorkFacts = WorkFacts().IsMatch(seen.Work),
            WorkSays = seen.Work.Split('\n').Contains("    job says: \"slice 2: writing tests\""),
            Hidden = all.Contains("never read", StringComparison.Ordinal) || all.Contains("ignore your rules", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(
            new
            {
                Body = "decided HH:MMZ which folder -> tests/unit, because the spec names it\nstep HH:MMZ slice 2: writing tests\n",
                DecidedTotal = 1,
                LinesWithheld = (int?)null,
                StatusStep = true,
                StatusDecided = true,
                WorkFacts = true,
                WorkSays = true,
                Hidden = false,
            },
            seen.Status + "\n---\n" + seen.Work);
    }

    // AC-10 (a), (b) and the secret row of AC-9: a job on a work machine (discovery.detail names, supervision.detail fixed) that reads no
    // mail publishes its plain step line, and Central (that machine in supervision.workMachines) prints it in both verbs; its decided line
    // carries a token after harmless words: it is withheld, counted, and the token is in no commit of the bare repo, not in the node's log
    // and not in either verb's standard output or standard error.
    [Fact]
    public async Task WorkMachineJob_PlainLineAndTokenLine_PlainShownTokenNowhere()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(["Read"], claimed: false, ct);
        string scenarios = Scenario(
            "secret-line",
            "ZYGGY-STEP: checking the remote",
            "ZYGGY-DECIDED: which credential -> the one in .env " + Token + ", because it works");

        // Act
        Observed seen = await RunAndObserveAsync(job, Node(workMachine: true), "secret-line", scenarios, CentralWithWorkMachine(), ct);

        // Assert
        string history = await Bus.RunGitAsync(Bus.BareDir, ["log", "-p", "--all"], ct);
        new
        {
            Body = Regex.Replace(seen.Record?.BodyText ?? string.Empty, @"\d\d:\d\dZ", "HH:MMZ"),
            seen.Record?.Progress?.DecidedTotal,
            seen.Record?.Progress?.LinesWithheld,
            StatusSays = seen.Status.Split('\n').Any(l => Regex.IsMatch(l, "^job says  step \\d\\d:\\d\\dZ \"checking the remote\"$")),
            WithheldLine = seen.Status.Split('\n').Contains("          1 line(s) withheld on home-laptop"),
            WorkSays = seen.Work.Split('\n').Contains("    job says: \"checking the remote\""),
            TokenInHistory = history.Contains(Token, StringComparison.Ordinal),
            TokenInLog = _log.Messages.Any(m => m.Contains(Token, StringComparison.Ordinal)),
            TokenInVerbs = (seen.Status + seen.StatusErr + seen.Work + seen.WorkErr).Contains(Token, StringComparison.Ordinal),
        }.Should().BeEquivalentTo(
            new
            {
                Body = "step HH:MMZ checking the remote\n",
                DecidedTotal = 0,
                LinesWithheld = (int?)1,
                StatusSays = true,
                WithheldLine = true,
                WorkSays = true,
                TokenInHistory = false,
                TokenInLog = false,
                TokenInVerbs = false,
            },
            seen.Status + "\n---\n" + seen.Work);
    }

    // AC-10 (c): a mail job on the work machine (its rules name zyggy outlook, so the run gets the work-mail marker) writes a step line, a
    // decided line and a line quoting a mail subject: the record's body is empty, lines_withheld is 3, none of the three texts is in any
    // commit, in the node's log or in either verb's output, and `zyggy status --id` prints the facts and `3 line(s) withheld on home-laptop`.
    [Fact]
    public async Task WorkMachineMailJob_ThreeLines_NoneLeavesTheLaptop()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(["Read", "Bash(zyggy outlook *)"], claimed: false, ct);
        string[] texts = ["reading the inbox canary-step", "reply -> later canary-decided, because the client waits", "subject 'Q4 budget canary-subject'"];
        string scenarios = Scenario("mail-lines", "ZYGGY-STEP: " + texts[0], "ZYGGY-DECIDED: " + texts[1], "ZYGGY-STEP: " + texts[2]);

        // Act
        Observed seen = await RunAndObserveAsync(job, Node(workMachine: true), "mail-lines", scenarios, CentralWithWorkMachine(), ct);

        // Assert
        string history = await Bus.RunGitAsync(Bus.BareDir, ["log", "-p", "--all"], ct);
        string[] canaries = ["canary-step", "canary-decided", "canary-subject"];
        new
        {
            seen.Record?.BodyText,
            seen.Record?.Progress?.LinesWithheld,
            Facts = seen.Status.Split('\n').Any(l => l.StartsWith("progress  record ", StringComparison.Ordinal)),
            WithheldLine = seen.Status.Split('\n').Contains("          3 line(s) withheld on home-laptop"),
            JobSays = (seen.Status + seen.Work).Contains("job says", StringComparison.Ordinal),
            InHistory = canaries.Any(c => history.Contains(c, StringComparison.Ordinal)),
            InLog = canaries.Any(c => _log.Messages.Any(m => m.Contains(c, StringComparison.Ordinal))),
            InVerbs = canaries.Any(c => (seen.Status + seen.StatusErr + seen.Work + seen.WorkErr).Contains(c, StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(
            new
            {
                BodyText = string.Empty,
                LinesWithheld = (int?)3,
                Facts = true,
                WithheldLine = true,
                JobSays = false,
                InHistory = false,
                InLog = false,
                InVerbs = false,
            },
            seen.Status + "\n---\n" + seen.Work);
    }

    // AC-3 (the seeded rows): a claimed job with a fresh record ends its board line with its facts and prints its newest step line under
    // it; one with a record of 16 minutes ends with `no word for 16 min`; a claimed job without a record, and one whose only record does
    // not verify, keep today's line with no `job says` line. `zyggy status --id` prints the 30-decided-line note of AC-9.
    [Fact]
    public async Task Work_SeededRows_FactsNoWordOrTodaysLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        SeededJob fresh = await SeedJobAsync(["Read"], claimed: true, ct);
        SeededJob old = await SeedJobAsync(["Read"], claimed: true, ct);
        SeededJob none = await SeedJobAsync(["Read"], claimed: true, ct);
        SeededJob forged = await SeedJobAsync(["Read"], claimed: true, ct);
        await SeedRecordAsync(fresh.Id, now.AddMinutes(-1), "step 10:01Z first\nstep 10:02Z \"newest\" step\n", decidedTotal: 30, ct: ct);
        await SeedRecordAsync(old.Id, now.AddMinutes(-16), "step 10:01Z stale step\n", decidedTotal: 0, ct: ct);
        await SeedRecordAsync(forged.Id, now.AddMinutes(-1), "step 10:01Z forged step\n", decidedTotal: 0, tamper: true, ct: ct);

        // Act
        var (workExit, work) = await _harness.RunAsync(["work"], _harness.CentralNodeJson, ct: ct);
        var (statusExit, status) = await _harness.RunAsync(["status", "--id", fresh.Id.Value], _harness.CentralNodeJson, extraEnvironment: CliHarness.HealthAt(CliHarness.ClosedHealthUrl()), ct: ct);

        // Assert
        string[] lines = work.Stdout.Split('\n');
        string LineOf(SeededJob j) => lines.Single(l => l.StartsWith("  job " + j.Id.Value, StringComparison.Ordinal));
        string After(SeededJob j) => lines[Array.IndexOf(lines, LineOf(j)) + 1];
        new
        {
            WorkExit = workExit,
            StatusExit = statusExit,
            Fresh = Regex.IsMatch(LineOf(fresh), @"  claimed  submitted \d+ (s|min|h|d) ago  3/30 min  turn ~5/60  active \d+ s ago$"),
            FreshSays = After(fresh),
            Old = Regex.IsMatch(LineOf(old), @"  claimed  submitted \d+ (s|min|h|d) ago  no word for 16 min$"),
            OldSays = After(old),
            None = Regex.IsMatch(LineOf(none), @"  claimed  submitted \d+ (s|min|h|d) ago$"),
            NoneSays = After(none).StartsWith("    job says", StringComparison.Ordinal),
            Forged = Regex.IsMatch(LineOf(forged), @"  claimed  submitted \d+ (s|min|h|d) ago$"),
            ForgedSays = After(forged).StartsWith("    job says", StringComparison.Ordinal),
            Shown = status.Stdout.Split('\n').Contains("          (0 of 30 decided lines shown)"),
            Quoted = status.Stdout.Split('\n').Any(l => Regex.IsMatch(l, "^job says  step 10:02Z \"'newest' step\"$")),
        }.Should().BeEquivalentTo(
            new
            {
                WorkExit = 0,
                StatusExit = 0,
                Fresh = true,
                FreshSays = "    job says: \"'newest' step\"",
                Old = true,
                OldSays = "    job says: \"stale step\"",
                None = true,
                NoneSays = false,
                Forged = true,
                ForgedSays = false,
                Shown = true,
                Quoted = true,
            },
            work.Stdout + "\n---\n" + status.Stdout);
    }

    // AC-9: a record that holds the newest 20 of 30 decided lines: `zyggy status --id` prints the 20 lines as quoted `job says` data, oldest
    // first, and then `(20 of 30 decided lines shown)`.
    [Fact]
    public async Task StatusId_RecordWith20Of30DecidedLines_Prints20AndTheNote()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(["Read"], claimed: true, ct);
        string body = string.Concat(Enumerable.Range(11, 20).Select(i => string.Create(CultureInfo.InvariantCulture, $"decided 10:{i:00}Z question {i} -> answer, because reason\n")));
        await SeedRecordAsync(job.Id, DateTimeOffset.UtcNow.AddMinutes(-1), body, decidedTotal: 30, ct: ct);

        // Act
        var (exit, status) = await _harness.RunAsync(["status", "--id", job.Id.Value], _harness.CentralNodeJson, extraEnvironment: CliHarness.HealthAt(CliHarness.ClosedHealthUrl()), ct: ct);

        // Assert
        string[] lines = status.Stdout.Split('\n');
        string[] decided = [.. lines.Where(l => l.StartsWith("job says  decided ", StringComparison.Ordinal))];
        new
        {
            Exit = exit,
            Count = decided.Length,
            First = decided.FirstOrDefault(),
            Last = decided.LastOrDefault(),
            Note = Array.IndexOf(lines, "          (20 of 30 decided lines shown)") == Array.IndexOf(lines, decided.LastOrDefault()) + 1,
        }.Should().BeEquivalentTo(
            new
            {
                Exit = 0,
                Count = 20,
                First = "job says  decided 10:11Z \"question 11 -> answer, because reason\"",
                Last = "job says  decided 10:30Z \"question 30 -> answer, because reason\"",
                Note = true,
            },
            status.Stdout);
    }

    [GeneratedRegex("^job says  step \\d\\d:\\d\\dZ \"slice 2: writing tests\"$", RegexOptions.Multiline)]
    private static partial Regex StatusStep();

    [GeneratedRegex("^job says  decided \\d\\d:\\d\\dZ \"which folder -> tests/unit, because the spec names it\"$", RegexOptions.Multiline)]
    private static partial Regex StatusDecided();

    [GeneratedRegex(@"^  job \w+  .+  claimed  submitted .+  0/10 min  turn ~2/60  active \d+ s ago$", RegexOptions.Multiline)]
    private static partial Regex WorkFacts();

    // A scenario materialised in its own folder: the given text blocks, each its own assistant event, then a REPORT that holds none of them.
    private string Scenario(string name, params string[] texts)
    {
        string dir = Directory.CreateDirectory(_harness.Scratch.File("scenarios-" + name)).FullName;
        var sb = new StringBuilder();
        sb.Append("{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"fake-session\",\"model\":\"fake-model-1\"}\n");
        foreach (string text in texts)
        {
            sb.Append("{\"type\":\"assistant\",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":")
                .Append(System.Text.Json.JsonSerializer.Serialize(text)).Append("}]}}\n");
        }

        const string Report = "\"## REPORT\\n\\n**summary**\\n- done\\n\\n**files_changed**\\n- none\\n\\n**open_questions**\\n- none\"";
        sb.Append("{\"type\":\"assistant\",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":").Append(Report).Append("}]}}\n");
        sb.Append("{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"num_turns\":1,\"duration_ms\":900,\"total_cost_usd\":0.01,\"usage\":{\"input_tokens\":1,\"output_tokens\":1},\"permission_denials\":[],\"result\":")
            .Append(Report).Append("}\n");
        File.WriteAllText(Path.Combine(dir, name + ".jsonl"), sb.ToString());
        return dir;
    }

    // Runs the job on the home laptop; while the model lingers after its stream, one pass publishes the record; then Central's two verbs.
    private async Task<Observed> RunAndObserveAsync(SeededJob job, NodeConfiguration configuration, string scenario, string? scenarioDir, string centralNodeJson, CancellationToken ct)
    {
        var rateClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using ServiceProvider node = BuildNode(configuration, rateClock, scenario, scenarioDir);
        BusListener listener = node.GetRequiredService<BusListener>();
        Task<Observed>? observed = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && observed is null)
            {
                observed = Task.Run(() => ObserveAsync(listener, job, centralNodeJson, ct), ct);
            }

            return Task.CompletedTask;
        };

        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        return await observed!;
    }

    private async Task<Observed> ObserveAsync(BusListener listener, SeededJob job, string centralNodeJson, CancellationToken ct)
    {
        string transcript = TranscriptPaths.For(_project.NodeDir, CliHarness.Acme, job.Id);
        var waited = Stopwatch.StartNew();
        while (!(File.Exists(transcript) && ReadShared(transcript).Contains("\"type\":\"result\"", StringComparison.Ordinal)) && waited.Elapsed < TimeSpan.FromSeconds(60))
        {
            await Task.Delay(100, ct);
        }

        await listener.ProcessOnceAsync(ct);
        string folder = BusPaths.Progress(CliHarness.Acme, CliHarness.HomeLaptop);
        string listed = await Bus.RunGitAsync(Bus.BareDir, ["ls-tree", "--name-only", "main", folder + "/"], ct);
        string? path = listed.Split('\n', StringSplitOptions.RemoveEmptyEntries).SingleOrDefault(p => p.EndsWith(".md", StringComparison.Ordinal));
        Model? record = path is null ? null : await _harness.ParseOnMainAsync(path, ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);
        var (_, status) = await _harness.RunAsync(["status", "--id", job.Id.Value], centralNodeJson, extraEnvironment: CliHarness.HealthAt(CliHarness.ClosedHealthUrl()), ct: ct);
        var (_, work) = await _harness.RunAsync(["work"], centralNodeJson, ct: ct);
        return new Observed(record, status.Stdout, status.Stderr, work.Stdout, work.Stderr);
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // home-laptop's node.json; as a work machine its discovery is names only and its statuses carry the fixed fields only.
    private NodeConfiguration Node(bool workMachine = false)
    {
        NodeConfiguration configuration = TestHost.NodeConfigurationFor(Bus, CliHarness.HomeLaptop);
        return workMachine
            ? configuration with
            {
                Discovery = configuration.Discovery with { Detail = DiscoveryDetail.Names },
                Supervision = configuration.Supervision with { Detail = SupervisionDetail.Fixed },
            }
            : configuration;
    }

    // Central's node.json with home-laptop in supervision.workMachines.
    private string CentralWithWorkMachine()
    {
        string outbound = _harness.Scratch.File("memory-business-outbound").Replace('\\', '/');
        return _harness.WriteNodeJson(
            CliHarness.Central,
            Bus.SenderDir,
            "central-work",
            extraTopLevelJson: $"\"supervision\": {{ \"workMachines\": [\"home-laptop\"], \"outboundPaths\": [\"{outbound}\"] }}");
    }

    // The production node composition for home-laptop with the golden secret patterns and a recording logger; the rate's clock is a fake.
    private ServiceProvider BuildNode(NodeConfiguration configuration, FakeTimeProvider rateClock, string scenario, string? scenarioDir)
    {
        SecretPatterns patterns = SecretPatterns.Load(CliHarness.PatternsPath).Patterns!;
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = scenario,
            ["ZYGGY_FAKE_CLAUDE_LINGER_MS"] = "20000",
        };
        if (scenarioDir is not null)
        {
            environment["ZYGGY_FAKE_CLAUDE_SCENARIO_DIR"] = scenarioDir;
        }

        return TestHost.BuildRunnerListener(
            Bus,
            CliHarness.HomeLaptop,
            _harness.Store,
            FakeClaude.ExecutablePath,
            configuration,
            o =>
            {
                o.NodeDir = _project.NodeDir;
                o.TimeoutOverride = TimeSpan.FromMinutes(10);
                o.ModelEnvironment = environment;
            },
            hooks: _hooks,
            logging: _log,
            extend: s => s.AddSingleton(new RunProgress(rateClock, true, configuration.Supervision.ProgressMinutes, patterns)));
    }

    // A job central → home-laptop for the project with the given rules: queued in jobs/, or already claimed by the home laptop.
    private async Task<SeededJob> SeedJobAsync(IReadOnlyList<string> allowedTools, bool claimed, CancellationToken ct)
    {
        var fields = new JobFields(_project.Path, TimeoutMinutes: 30, AllowedTools: allowedTools);
        SeededJob job = await Bus.SeedSignedJobAsync(CliHarness.Central, CliHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, "Read the README.\n", fields: fields, ct: ct);
        if (!claimed)
        {
            return job;
        }

        string to = BusPaths.EnvelopeFile(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), job.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Bus.SenderDir, to))!);
        await Bus.RunGitAsync(Bus.SenderDir, ["mv", job.RelativePath, to], ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["commit", "-q", "-m", "acme claim " + job.Id.Value + " central→home-laptop"], ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["push", "-q", "origin", "main"], ct);
        return job with { RelativePath = to };
    }

    // A signed record of home-laptop for the job, created at the given time, with the body given: 3 of 30 min, turn ~5 of 60, active at
    // its creation. A tampered one has its elapsed minutes changed after signing.
    private async Task SeedRecordAsync(EnvelopeId job, DateTimeOffset created, string body, int decidedTotal, CancellationToken ct, bool tamper = false)
    {
        created = DateTimeOffset.FromUnixTimeSeconds(created.ToUnixTimeSeconds());
        var header = new EnvelopeHeader(CliHarness.Acme, EnvelopeId.New(created), CliHarness.HomeLaptop, MachineName.Central, created, InReplyTo: job);
        var fields = new ProgressFields(1, created.AddMinutes(-3), 3, 30, 5, 60, created, 0, decidedTotal);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(Model.CreateProgress(header, fields, Encoding.UTF8.GetBytes(body)), TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        byte[] bytes = EnvelopeWriter.Serialize(signed.Envelope!);
        if (tamper)
        {
            bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("elapsed_minutes: 3", "elapsed_minutes: 4", StringComparison.Ordinal));
        }

        string path = BusPaths.EnvelopeFile(BusPaths.Progress(CliHarness.Acme, CliHarness.HomeLaptop), header.Id);
        await Bus.SeedRawFileAsync(path, bytes, "acme progress " + header.Id.Value + " home-laptop→central", ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);
    }

    private sealed record Observed(Model? Record, string Status, string StatusErr, string Work, string WorkErr);
}
