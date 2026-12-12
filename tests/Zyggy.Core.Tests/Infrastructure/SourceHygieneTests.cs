using System.Text.RegularExpressions;

namespace Zyggy.Core.Tests.Infrastructure;

/// <summary>AC-2: no tenant literal and no default tenant anywhere in <c>src/</c>.</summary>
public sealed partial class SourceHygieneTests
{
    private static string RepoRoot() => Infrastructure.RepoRoot.Find();

    [Fact]
    public void Src_ContainsNoTenantLiteral()
    {
        // Arrange
        var files = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();

        // Act
        var offenders = files.Where(f =>
        {
            var text = File.ReadAllText(f);
            return text.Contains("geoffrey", StringComparison.OrdinalIgnoreCase) || DefaultTenant().IsMatch(text);
        }).ToList();

        // Assert
        files.Should().NotBeEmpty();
        offenders.Should().BeEmpty();
    }

    // Spec 13 AC-30 (decision Q1): the nightly dream reads only the memory repository; Central's node picks up from the bus.
    [Fact]
    public void Src_Dream_NeverReferencesTheBus()
    {
        // Arrange
        var files = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "Zyggy.Core", "Dream"), "*.cs", SearchOption.AllDirectories)
            .Append(Path.Combine(RepoRoot(), "src", "Zyggy.Cli", "Commands", "DreamCommand.cs"))
            .Where(File.Exists)
            .ToList();
        string[] forbidden = ["BusRepository", "BusPaths", "IBusProvider", "BusPickup", "GitHubBusOptions"];

        // Act
        var offenders = files
            .SelectMany(f => forbidden.Where(word => CommentLine().Replace(File.ReadAllText(f), string.Empty).Contains(word, StringComparison.Ordinal))
                .Select(word => $"{Path.GetRelativePath(RepoRoot(), f)}: {word}"))
            .ToList();

        // Assert
        files.Should().HaveCountGreaterThan(5);
        offenders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("login.microsoftonline.com", "src/Zyggy.Core/M365/Graph/GraphEndpoints.cs")]
    [InlineData("graph.microsoft.com", "src/Zyggy.Core/M365/Graph/GraphEndpoints.cs")]
    [InlineData("api.linkedin.com", "src/Zyggy.Core/LinkedIn/LinkedInEndpoints.cs")]
    [InlineData("www.linkedin.com", "src/Zyggy.Core/LinkedIn/LinkedInEndpoints.cs")]
    public void Src_ServiceLiteral_OnlyInItsAdapter(string literal, string allowed)
    {
        // Act
        var holders = SourceFiles().Where(f => File.ReadAllText(f).Contains(literal, StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().Equal(allowed);
    }

    [Fact]
    public void Src_ContainsNoMailboxSiteOrAccountLiteral()
    {
        // Act
        var offenders = SourceFiles().Where(f =>
        {
            var text = File.ReadAllText(f);
            return MailAddress().IsMatch(text) || text.Contains("sharepoint.com", StringComparison.OrdinalIgnoreCase) || GuidLiteral().IsMatch(text);
        }).Select(Path.GetFileName).ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Tests_NeverResolveRealExternalPrograms()
    {
        // Arrange: a ProcessSpec or ProcessStartInfo built with a bare program name would find the real one on PATH
        var tests = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        // Act
        var offenders = tests.Where(f => BareProgram().IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_McpSdk_OnlyUnderMcpServers()
    {
        // Arrange: spec 36 Assumption 8 and plan 11 A10 — the SDK is confined to the two servers
        string[] allowed = ["src/Zyggy.Core/LinkedIn/Mcp/", "src/Zyggy.Core/Hub/"];

        // Act
        var holders = SourceFiles().Where(f => McpSdk().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().NotBeEmpty().And.OnlyContain(f => allowed.Any(prefix => f.StartsWith(prefix, StringComparison.Ordinal)));
        holders.Should().Contain(f => f.StartsWith(allowed[1], StringComparison.Ordinal));
    }

    [Fact]
    public void Src_HubClasses_NoConsoleClockOrStaticState()
    {
        // Arrange: spec 11 — the Hub reads no clock of its own and holds no static mutable state; only the verb opens the console streams
        var texts = HubFiles().ToDictionary(f => f, f => CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty), StringComparer.Ordinal);

        // Act
        var offenders = texts
            .Where(kv => (kv.Key.EndsWith("/HubVerb.cs", StringComparison.Ordinal)
                    ? ConsoleOtherThanStandardStreams().IsMatch(kv.Value)
                    : kv.Value.Contains("Console.", StringComparison.Ordinal))
                || kv.Value.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("TimeProvider.System", StringComparison.Ordinal)
                || StaticMutableField().IsMatch(kv.Value))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Should().HaveCountGreaterThanOrEqualTo(4);
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_RawVerbs_DispatchHub()
    {
        // Arrange: spec 11 D5 — the Hub is the zyggy hub verb, run with its own argument check, never parsed by System.CommandLine
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Zyggy.Cli", "RawVerbs.cs"));

        // Assert
        text.Should().Contain("""["hub", .. var hub]""").And.Contain("new HubVerb(");
    }

    [Fact]
    public void Src_Hub_NoPathBuilding()
    {
        // Arrange: spec 11 — MemoryStore (in Memory/) is the Hub's one reader and RememberService its one writer; the Hub builds no path
        var texts = HubFiles().ToDictionary(f => f, f => CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty), StringComparer.Ordinal);

        // Act
        var offenders = texts.Where(kv => FileSystemAccess().IsMatch(kv.Value)).Select(kv => kv.Key).ToList();

        // Assert
        texts.Should().NotBeEmpty();
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_LinkedInVerbs_OnlyAuthAndMcpServer()
    {
        // Arrange: spec 36 AC-9 — no publishing verb on the command line; the only publish path is the consented MCP tool
        var host = new Zyggy.Core.LinkedIn.LinkedInVerbHost(new Dictionary<string, string?>());
        var table = typeof(Zyggy.Core.LinkedIn.LinkedInVerbHost)
            .GetField("_verbs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(host) as System.Collections.IDictionary;

        // Act
        var verbs = table!.Keys.Cast<string>().Order(StringComparer.Ordinal).ToList();

        // Assert
        verbs.Should().Equal("auth finish", "auth start", "auth status", "mcp-server");
    }

    [Fact]
    public void Src_LinkedInWrite_OnlyInCreatePost()
    {
        // Act: the Posts path is named once, and its route is used by one request — CreatePostAsync's
        var pathHolders = SourceFiles().Where(f => File.ReadAllText(f).Contains("\"/rest/posts\"", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/')).ToList();
        var routeUsers = SourceFiles().Where(f => File.ReadAllText(f).Contains("routes.PostsUrl", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/')).ToList();
        var api = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Zyggy.Core", "LinkedIn", "LinkedInApi.cs"));
        var createPost = api[api.IndexOf("public async Task<CreatePostResult> CreatePostAsync(", StringComparison.Ordinal)..];

        // Assert
        pathHolders.Should().Equal("src/Zyggy.Core/LinkedIn/LinkedInEndpoints.cs");
        routeUsers.Should().Equal("src/Zyggy.Core/LinkedIn/LinkedInApi.cs");
        Regex.Count(api, @"routes\.PostsUrl").Should().Be(1);
        createPost[..createPost.IndexOf("\n    }\n", StringComparison.Ordinal)].Should().Contain("routes.PostsUrl");
    }

    [Fact]
    public void Src_GraphWriteMethods_OnlyInDriveWriterAndTokenClient()
    {
        // Arrange: spec 38 — the token POST, the offload's two writes, and the loopback MCP probe (not Graph) are the only non-GET requests
        string[] allowed =
        [
            "src/Zyggy.Core/M365/Graph/GraphDriveWriter.cs",
            "src/Zyggy.Core/M365/Graph/GraphTokenClient.cs",
            "src/Zyggy.Core/M365/Mcp/McpProbe.cs",
        ];

        // Act
        var holders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/M365/", StringComparison.Ordinal))
            .Where(f => WriteMethod().IsMatch(File.ReadAllText(Path.Combine(RepoRoot(), f))))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        holders.Should().Equal(allowed);
    }

    [Fact]
    public void Src_GraphReader_GetOnly()
    {
        // Act
        var methods = Regex.Matches(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Zyggy.Core", "M365", "Graph", "GraphReader.cs")), @"HttpMethod\.\w+")
            .Select(m => m.Value).Distinct().ToList();

        // Assert
        methods.Should().Equal("HttpMethod.Get");
    }

    [Fact]
    public void Src_MemoryAndMedia_NeverNameTextExtraction()
    {
        // Arrange: spec 39 AC-11/AC-13 — the archive never reads Office text; extraction stays in M365 (`zyggy m365 parse`).
        string[] forbidden = ["markitdown", "prlimit", "DocumentParser", "ParseVerb"];

        // Act
        var offenders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/Memory/", StringComparison.Ordinal) || f.StartsWith("src/Zyggy.Core/Media/", StringComparison.Ordinal))
            .Where(f => forbidden.Any(word => File.ReadAllText(Path.Combine(RepoRoot(), f)).Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("src/Zyggy.Core/Memory/ArchiveChecks.cs")]
    [InlineData("src/Zyggy.Core/Media/MediaSniffer.cs")]
    [InlineData("src/Zyggy.Core/Media/OfficeSniffer.cs")]
    public void Src_ArchiveChecksAndMedia_NoProcessRunner(string file)
    {
        // Act: spec 39 AC-11 — `add` starts no process other than git, and the checks and sniffers start none at all.
        var text = File.ReadAllText(Path.Combine(RepoRoot(), file));

        // Assert
        text.Should().NotContainAny("IProcessRunner", "System.Diagnostics.Process");
    }

    [Theory]
    [InlineData("tenants/")]
    [InlineData("nodes/")]
    [InlineData("jobs/")]
    [InlineData("reports/")]
    [InlineData("context/")]
    [InlineData("archive/")]
    [InlineData("registry/")]
    [InlineData("status/")]
    [InlineData("questions/")]
    [InlineData("decisions/")]
    [InlineData("mandates/")]
    [InlineData("PROTOCOL.md")]
    public void Src_BusPathLiterals_OnlyInBusPaths(string literal)
    {
        // Arrange: spec 04 AC-2 — a bus path is built in one place: the folder word in code (comments stripped), right after
        // an opening quote or a `/`. The memory repository has its own layout (`Memory/MemoryPaths`, used by the dream), so
        // `src/Zyggy.Core/Memory/` and `src/Zyggy.Core/Dream/` are outside this rule.
        const string Allowed = "src/Zyggy.Core/Bus/BusPaths.cs";
        var pattern = new Regex("[\"/]" + Regex.Escape(literal), RegexOptions.None, TimeSpan.FromSeconds(5));

        // Act
        var holders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => !f.StartsWith("src/Zyggy.Core/Memory/", StringComparison.Ordinal) && !f.StartsWith("src/Zyggy.Core/Dream/", StringComparison.Ordinal))
            .Where(f => pattern.IsMatch(CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty)))
            .ToList();

        // Assert
        holders.Should().BeSubsetOf([Allowed]);
    }

    [Theory]
    [InlineData("api.github.com")]
    [InlineData("github.com", "src/Zyggy.Core/Setup/SetupRequest.cs")]
    [InlineData("x-ratelimit")]
    [InlineData("x-poll-interval")]
    public void Src_GitHubLiterals_OnlyInGitHubBusProvider(string literal, string? alsoAllowed = null)
    {
        // Arrange: spec 04 AC-2 — only the GitHub implementation of IBusProvider knows GitHub (the file arrives in Step 4); spec 42 adds
        // the public zyggy-core template remote SetupRequest.DefaultCoreRemote (a clone URL, never the bus or its API)
        const string Allowed = "src/Zyggy.Core/Bus/GitHubBusProvider.cs";

        // Act
        var holders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => File.ReadAllText(Path.Combine(RepoRoot(), f)).Contains(literal, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Assert
        holders.Should().BeSubsetOf(alsoAllowed is null ? [Allowed] : [Allowed, alsoAllowed]);
    }

    [Fact]
    public void Src_Bus_NeverDisablesProxy()
    {
        // Act: spec 04 AC-2/AC-11 — the bus honours the system proxy (§5 item 7); the product's UseProxy = false pattern must not leak in
        var offenders = BusSourceFiles().Where(f => DisabledProxy().IsMatch(File.ReadAllText(Path.Combine(RepoRoot(), f)))).ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_Bus_NoClockOrStaticState()
    {
        // Act: spec 04 AC-2 — the clock is injected (TimeProvider) and nothing under Bus/ or Configuration/ holds static mutable state
        var offenders = BusSourceFiles().Where(f =>
        {
            var text = File.ReadAllText(Path.Combine(RepoRoot(), f));
            return text.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                || text.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                || text.Contains("TimeProvider.System", StringComparison.Ordinal)
                || StaticMutableField().IsMatch(text);
        }).ToList();

        // Assert
        BusSourceFiles().Should().NotBeEmpty();
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_ClaudeProgramLiteral_OnlyInModelAdapterAndM365Preflight()
    {
        // Arrange: spec 06 AC-16 — "claude" as a program name lives in the model adapter; RunPreflight's is 33's (plan 06 A5), and
        // NodeConfigurationReader's is the node.json section key, not a program name (spec 06 Configuration); so is
        // NodeJsonCompletion's, which completes that section's path (spec 42 AC-7).
        string[] allowed =
        [
            "src/Zyggy.Core/Configuration/NodeConfigurationReader.cs",
            "src/Zyggy.Core/M365/Runs/RunPreflight.cs",
            "src/Zyggy.Core/Models/ClaudeCodeCliRunner.cs",
            "src/Zyggy.Core/Models/ClaudeCodeOptions.cs",
            "src/Zyggy.Core/Setup/NodeJsonCompletion.cs",
        ];

        // Act
        var holders = CoreFilesContaining("\"claude\"");

        // Assert
        holders.Should().Contain("src/Zyggy.Core/Models/ClaudeCodeOptions.cs").And.BeSubsetOf(allowed);
    }

    [Fact]
    public void Src_ZyggyLockLiteral_OnlyInProjectLock()
    {
        // Act: spec 06 AC-16
        var holders = CoreFilesContaining("zyggy.lock");

        // Assert
        holders.Should().Equal("src/Zyggy.Core/Jobs/ProjectLock.cs");
    }

    [Fact]
    public void Src_RunsDirectoryLiteral_OnlyInTranscriptPaths()
    {
        // Act: spec 06 AC-16 — job transcripts' runs/ is built in one place. The brief and the dream keep their own run folders
        // under their state directories (deliverables 33/35 and 28), outside this rule like Memory/ and Dream/ are outside BusPaths'.
        var holders = CoreFilesContaining("\"runs\"")
            .Where(f => !f.StartsWith("src/Zyggy.Core/Brief/", StringComparison.Ordinal) && !f.StartsWith("src/Zyggy.Core/Dream/", StringComparison.Ordinal))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Core/Jobs/TranscriptPaths.cs");
    }

    [Fact]
    public void Src_ProcessId_OnlyInProjectLock()
    {
        // Act: spec 06 AC-16 (plan 06 A4: ProjectLock.CurrentProcessId is the one read)
        var holders = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("Environment.ProcessId", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Core/Jobs/ProjectLock.cs");
    }

    [Fact]
    public void Src_RegistryPathLiteral_OnlyInBusPaths()
    {
        // Arrange: plan 14 Step 11 — the registry file's bus path (folder word or `.yaml` suffix glued onto a path) is built in BusPaths only;
        // spec 15: the `zyggy registry` verb name (`new Command("registry"`) is a CLI word, not a path
        const string Allowed = "src/Zyggy.Core/Bus/BusPaths.cs";
        var pattern = new Regex("(?<!new Command\\()\"registry\"|\"/registry/\"|\\+ *\"\\.yaml\"|\"\\.yaml\" *\\+", RegexOptions.None, TimeSpan.FromSeconds(5));

        // Act
        var holders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => pattern.IsMatch(CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty)))
            .ToList();

        // Assert
        holders.Should().BeSubsetOf([Allowed]);
    }

    [Fact]
    public void Src_Registry_NeverEnumeratesTenantsFolder()
    {
        // Act: spec 14 — a node never reads another machine's or tenant's registry file; the Registry folder has no bus-folder access at all
        var offenders = RegistrySourceFiles()
            .Where(f => f.Value.Contains("BusPaths.", StringComparison.Ordinal) || f.Value.Contains("RegistryFolder", StringComparison.Ordinal))
            .Select(f => f.Key)
            .ToList();

        // Assert
        RegistrySourceFiles().Should().NotBeEmpty();
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_Registry_NoDirectFileSystemOutsideScanner()
    {
        // Act: only the scanner (DiscoveryScanner.cs and its Content partial) touches the file system under Registry/
        var offenders = RegistrySourceFiles()
            .Where(f => !Path.GetFileName(f.Key).StartsWith("DiscoveryScanner.", StringComparison.Ordinal))
            .Where(f => FileSystemCall().IsMatch(f.Value))
            .Select(f => f.Key)
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("src/Zyggy.Core/Jobs/PreFlight.cs")]
    [InlineData("src/Zyggy.Core/Jobs/JobDispatcher.cs")]
    public void Src_PreFlight_NeverReadsTheBusRegistry(string file)
    {
        // Arrange: AC-26 — resolution reads the node's own scan, never the bus copy
        string text = CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), file)), string.Empty);

        // Act + Assert
        text.Should().NotContain("BusRepository").And.NotContain("BusPaths").And.NotContain("ReadOwnRegistryAsync");
    }

    private static Dictionary<string, string> RegistrySourceFiles() =>
        SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/Registry/", StringComparison.Ordinal))
            .ToDictionary(f => f, f => CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty), StringComparer.Ordinal);

    [GeneratedRegex(@"\b(Directory|File|DirectoryInfo|FileInfo)\.[A-Z]")]
    private static partial Regex FileSystemCall();

    [Fact]
    public void Src_JobsAndPolicy_NoClockOrStaticState()
    {
        // Act: spec 06 AC-16 — the clock is injected; only the DI extension may name TimeProvider.System (its TryAdd default)
        var offenders = JobsAndPolicySourceFiles().Where(f =>
        {
            var text = File.ReadAllText(Path.Combine(RepoRoot(), f));
            return text.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                || text.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                || (text.Contains("TimeProvider.System", StringComparison.Ordinal) && !f.EndsWith("/ServiceCollectionExtensions.cs", StringComparison.Ordinal))
                || StaticMutableField().IsMatch(text);
        }).ToList();

        // Assert
        JobsAndPolicySourceFiles().Should().NotBeEmpty();
        offenders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("tenants/")]
    [InlineData("nodes/")]
    [InlineData("jobs/")]
    [InlineData("reports/")]
    [InlineData("context/")]
    [InlineData("archive/")]
    [InlineData("registry/")]
    [InlineData("PROTOCOL.md")]
    public void Src_Jobs_NoBusPathLiteral(string literal)
    {
        // Arrange: spec 06 AC-16 — the runner never touches the bus; the listener does
        var pattern = new Regex("[\"/]" + Regex.Escape(literal), RegexOptions.None, TimeSpan.FromSeconds(5));

        // Act
        var offenders = JobsAndPolicySourceFiles()
            .Where(f => f.StartsWith("src/Zyggy.Core/Jobs/", StringComparison.Ordinal))
            .Where(f => pattern.IsMatch(CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty)))
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Packages_Deliverable07_PinnedExactly()
    {
        // Arrange: spec 07 Dependencies — exact versions, nothing floating, no telemetry package (O8)
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Microsoft.Extensions.Hosting.WindowsServices"] = "10.0.12",
            ["Microsoft.Extensions.Hosting.Systemd"] = "10.0.12",
            ["Serilog"] = "4.4.0",
            ["Serilog.Extensions.Hosting"] = "10.0.0",
            ["Serilog.Sinks.File"] = "7.0.0",
            ["Serilog.Sinks.Console"] = "6.1.1",
            ["TimeZoneConverter"] = "8.0.0",
        };
        var document = System.Xml.Linq.XDocument.Load(Path.Combine(RepoRoot(), "Directory.Packages.props"));

        // Act
        var pinned = document.Descendants("PackageVersion")
            .ToDictionary(e => (string)e.Attribute("Include")!, e => (string)e.Attribute("Version")!, StringComparer.Ordinal);

        // Assert
        foreach (var (package, version) in expected)
        {
            pinned.Should().ContainKey(package).WhoseValue.Should().Be(version);
        }

        pinned.Keys.Should().NotContain(k => k.Contains("OpenTelemetry", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Src_Node_NoAppSettings()
    {
        // Arrange: spec 07 ex-Q6 — node.json is the single configuration file
        var node = Path.Combine(RepoRoot(), "src", "Zyggy.Node");

        // Act
        var offenders = Directory.EnumerateFiles(node, "appsettings*.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_Node_KestrelFrameworkReferencedOnce()
    {
        // Arrange: spec 07 ex-Q1 — the health endpoint's framework reference lives in the Node project only
        var projects = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.csproj", SearchOption.AllDirectories);

        // Act
        var holders = projects
            .Where(f => File.ReadAllText(f).Contains("Microsoft.AspNetCore.App", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Node/Zyggy.Node.csproj");
    }

    [Fact]
    public void Src_Node_KestrelListensLocalhostOnly()
    {
        // Arrange: spec 07 AC-12 — the health endpoint binds loopback only; nothing may widen it
        var node = Path.Combine(RepoRoot(), "src", "Zyggy.Node");
        var files = Directory.EnumerateFiles(node, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToDictionary(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);
        string[] forbidden = ["ListenAnyIP", "UseUrls", "ASPNETCORE_URLS", "\"0.0.0.0\"", "\"*\""];

        // Act
        var listeners = files.Where(kv => kv.Value.Contains("ListenLocalhost", StringComparison.Ordinal)).Select(kv => kv.Key).ToList();
        var offenders = files.Where(kv => forbidden.Any(t => kv.Value.Contains(t, StringComparison.Ordinal))).Select(kv => kv.Key).ToList();

        // Assert
        listeners.Should().Equal("src/Zyggy.Node/HealthServer.cs");
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_Node_NoClockOrStaticStateOutsideNodeHost()
    {
        // Arrange: spec 07 AC-12 — the clock comes from the composition root; no static mutable state
        var offenders = NodeSourceFiles()
            .Where(kv => kv.Value.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("TimeProvider.System", StringComparison.Ordinal)
                || StaticMutableField().IsMatch(CommentLine().Replace(kv.Value, string.Empty)))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_Node_NoProcessHttpClientGitHubClaudeOrSecretStoreReference()
    {
        // Arrange: spec 07 AC-12 — the Node composes Core; every seam implementation stays in Core
        string[] forbidden = ["System.Diagnostics.Process", "new HttpClient", "HttpClient", "github", "GitHub", "\"claude\"", "FileSecretStore", "ISecretStore"];

        // Act
        var offenders = NodeSourceFiles()
            .Where(kv => forbidden.Any(t => CommentLine().Replace(kv.Value, string.Empty).Contains(t, StringComparison.Ordinal)))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_Node_NoBusPathLiteral()
    {
        // Arrange: spec 07 AC-12 — bus paths only through BusPaths (in Core)
        string[] literals = ["tenants/", "nodes/", "jobs/", "reports/", "context/", "archive/", "registry/", "PROTOCOL.md"];

        // Act
        var offenders = NodeSourceFiles()
            .Where(kv => literals.Any(t => CommentLine().Replace(kv.Value, string.Empty).Contains("\"" + t, StringComparison.Ordinal)))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_NoDangerouslySkipPermissions()
    {
        // Act: spec 06 AC-16 re-asserted over all of src/ (spec 07 AC-12)
        var offenders = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("dangerously-skip-permissions", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    private static Dictionary<string, string> NodeSourceFiles() =>
        SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Node/", StringComparison.Ordinal))
            .ToDictionary(f => f, f => File.ReadAllText(Path.Combine(RepoRoot(), f)), StringComparer.Ordinal);

    [Fact]
    public void Src_Cli_ReferencesCoreOnly()
    {
        // Arrange: spec 08 AC-6 — the CLI stays slim: one project reference, no framework reference (the Node's Kestrel never enters it)
        var project = System.Xml.Linq.XDocument.Load(Path.Combine(RepoRoot(), "src", "Zyggy.Cli", "Zyggy.Cli.csproj"));

        // Act
        var references = project.Descendants("ProjectReference").Select(e => (string)e.Attribute("Include")!).ToList();
        var frameworks = project.Descendants("FrameworkReference").ToList();

        // Assert
        references.Should().ContainSingle().Which.Should().EndWith("Zyggy.Core.csproj");
        frameworks.Should().BeEmpty();
    }

    [Fact]
    public void Src_Cli_NoProcessHttpClientGitHubClaudeOrSecretStoreReference()
    {
        // Arrange: spec 08 AC-6 — the bus verbs compose Core; every seam implementation stays in Core. The composition root may name the
        // bus implementation's options record for the deliverable-04 test hook (ZYGGY_BUS_API_BASE) and nothing else of it. The two
        // pre-bus verbs are out of this fact's scope by design: `secret` writes through the ISecretStore seam (its whole purpose) and
        // `dream` carries the model path option — neither touches the bus.
        string[] forbidden = ["System.Diagnostics.Process", "HttpClient", "github", "GitHub", "\"claude\"", "FileSecretStore", "ISecretStore"];
        string[] preBusVerbs = ["src/Zyggy.Cli/Commands/SecretCommand.cs", "src/Zyggy.Cli/Commands/DreamCommand.cs"];

        // Act
        var offenders = CliSourceFiles()
            .Where(kv => !preBusVerbs.Contains(kv.Key, StringComparer.Ordinal))
            .Select(kv => (kv.Key, Text: CommentLine().Replace(kv.Value, string.Empty).Replace("GitHubBusOptions", string.Empty, StringComparison.Ordinal)))
            .Where(kv => forbidden.Any(t => kv.Text.Contains(t, StringComparison.Ordinal)))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_Deliverable08Classes_NoConsoleClockOrStaticState()
    {
        // Arrange: spec 08 AC-16 — the new Core classes read no console, no clock of their own, hold no static mutable state
        string[] files =
        [
            "src/Zyggy.Core/Bus/JobRequest.cs", "src/Zyggy.Core/Bus/ProjectReference.cs", "src/Zyggy.Core/Bus/JobSubmitter.cs",
            "src/Zyggy.Core/Bus/BusInventory.cs", "src/Zyggy.Core/Bus/BusAuditor.cs",

            // spec 12: the context envelopes from the laptops
            "src/Zyggy.Core/Bus/ContextRequest.cs", "src/Zyggy.Core/Bus/ContextSubmitter.cs", "src/Zyggy.Core/Bus/ContextSpool.cs",
            "src/Zyggy.Core/Bus/ContextStopHook.cs", "src/Zyggy.Core/Bus/ContextFlusher.cs", "src/Zyggy.Core/Bus/HookInput.cs",
            "src/Zyggy.Core/Bus/ContextEnvelopeOptions.cs", "src/Zyggy.Core/Memory/FactLine.cs", "src/Zyggy.Core/Memory/SecretPatternsRegistration.cs",
        ];
        var texts = files.Concat(SourceFiles().Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/')).Where(f => f.StartsWith("src/Zyggy.Core/Health/", StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(f => f, f => CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty), StringComparer.Ordinal);

        // Act
        var offenders = texts
            .Where(kv => kv.Value.Contains("Console.", StringComparison.Ordinal)
                || kv.Value.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("TimeProvider.System", StringComparison.Ordinal)
                || StaticMutableField().IsMatch(kv.Value))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Should().HaveCountGreaterThanOrEqualTo(17);
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_UseProxyFalse_OnlyInHealthClient()
    {
        // Act: spec 08 — the loopback health client is the one place the proxy is bypassed (a corporate proxy must never see localhost)
        var holders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/Bus/", StringComparison.Ordinal) || f.StartsWith("src/Zyggy.Core/Configuration/", StringComparison.Ordinal)
                || f.StartsWith("src/Zyggy.Core/Health/", StringComparison.Ordinal) || f.StartsWith("src/Zyggy.Cli/", StringComparison.Ordinal))
            .Where(f => DisabledProxy().IsMatch(File.ReadAllText(Path.Combine(RepoRoot(), f))))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Core/Health/HealthClient.cs");
    }

    [Fact]
    public void Src_HealthClient_LoopbackGuard()
    {
        // Assert: the guard is in the constructor, before any request exists
        File.ReadAllText(Path.Combine(RepoRoot(), "src", "Zyggy.Core", "Health", "HealthClient.cs")).Should().Contain("IsLoopback");
    }

    [Fact]
    public void Packages_RowCountPinned()
    {
        // Arrange: spec 08 AC-15 / spec 09 — 23 rows at 08's gate, one Credential Manager row in 09; no HTTP client package ever enters
        var document = System.Xml.Linq.XDocument.Load(Path.Combine(RepoRoot(), "Directory.Packages.props"));

        // Act
        var rows = document.Descendants("PackageVersion").Select(e => (string)e.Attribute("Include")!).ToList();

        // Assert
        rows.Should().HaveCount(24);
        rows.Should().NotContain(r => r.Contains("Http", StringComparison.OrdinalIgnoreCase) || r.Contains("Refit", StringComparison.OrdinalIgnoreCase) || r.Contains("RestSharp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Packages_Deliverable09_CredentialManagerPinnedExactly()
    {
        // Arrange: spec 09 — the one new package, exact version; no DPAPI, D-Bus or libsecret package
        var document = System.Xml.Linq.XDocument.Load(Path.Combine(RepoRoot(), "Directory.Packages.props"));

        // Act
        var rows = document.Descendants("PackageVersion").ToDictionary(e => (string)e.Attribute("Include")!, e => (string)e.Attribute("Version")!, StringComparer.Ordinal);

        // Assert
        rows.Should().ContainKey("Meziantou.Framework.Win32.CredentialManager").WhoseValue.Should().Be("3.0.6");
        rows.Keys.Should().NotContain(k => k.Contains("ProtectedData", StringComparison.OrdinalIgnoreCase) || k.Contains("Tmds.DBus", StringComparison.OrdinalIgnoreCase) || k.Contains("libsecret", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Src_CredentialManagerPackage_OnlyUnderSecretsWindows()
    {
        // Act: spec 09 AC-13 — the package is named only by the Windows store's folder and the Core project file
        var holders = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".csproj", StringComparison.Ordinal))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("Meziantou", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        holders.Should().NotBeEmpty();
        holders.Should().OnlyContain(f => f.StartsWith("src/Zyggy.Core/Secrets/Windows/", StringComparison.Ordinal) || f == "src/Zyggy.Core/Zyggy.Core.csproj");
    }

    [Fact]
    public void Src_NoRawCredentialPInvoke()
    {
        // Act: spec 09 — the Credential Manager is reached through the package, never through a raw P/Invoke;
        // spec 61 Decisions — the Windows API-set imports are allowed in src/**/ProcessTable.cs alone (the token-user query)
        var offenders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => IsRawCredentialPInvoke(f, File.ReadAllText(Path.Combine(RepoRoot(), f))))
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("src/Zyggy.Core/Processes/ProcessTable.cs", "[LibraryImport(\"api-ms-win-security-base-l1-1-0.dll\")]", false)]
    [InlineData("src/Zyggy.Core/Processes/ProcessTable.cs", "[LibraryImport(\"api-ms-win-core-processthreads-l1-1-0.dll\")]", false)]
    [InlineData("src/Zyggy.Core/Processes/ProcessTable.cs", "[LibraryImport(\"advapi32.dll\")]", true)]
    [InlineData("src/Zyggy.Core/Processes/ProcessTable.cs", "CredRead(target)", true)]
    [InlineData("src/Zyggy.Core/Processes/ParentProcess.cs", "[LibraryImport(\"api-ms-win-security-base-l1-1-0.dll\")]", true)]
    [InlineData("src/Zyggy.Core/Secrets/Windows/Store.cs", "[LibraryImport(\"api-ms-win-security-credentials-l1-1-0.dll\")]", true)]
    [InlineData("src/Zyggy.Core/Processes/MyProcessTable.cs", "[LibraryImport(\"api-ms-win-security-base-l1-1-0.dll\")]", true)]
    [InlineData("src/Zyggy.Core/Processes/ProcessTable.cs", "// api-ms-win-security-base-l1-1-0 named in a comment only", false)]
    public void IsRawCredentialPInvoke_ApiSetImports_AllowedInProcessTableOnly(string path, string text, bool refused)
    {
        // Act: spec 61 Decisions (ProcessTable) — API sets in ProcessTable.cs only; advapi32 and the Cred* calls refused everywhere
        bool result = IsRawCredentialPInvoke(path, text);

        // Assert
        result.Should().Be(refused);
    }

    private static bool IsRawCredentialPInvoke(string relativePath, string text)
    {
        string code = CommentLine().Replace(text, string.Empty);
        string[] forbidden = ["CredRead", "CredWrite", "CredDelete", "CredEnumerate", "advapi32"];
        bool apiSetAllowed = relativePath.StartsWith("src/", StringComparison.Ordinal) && Path.GetFileName(relativePath) == "ProcessTable.cs";
        return forbidden.Any(t => code.Contains(t, StringComparison.Ordinal))
            || (!apiSetAllowed && code.Contains("api-ms-win-", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Src_HealthUrlOverride_TestHookOnly()
    {
        // Act: spec 08 Configuration — ZYGGY_HEALTH_URL is a loopback-only test hook, never a node.json key; plan 14 A12 moved the one constant into BusHost (read by status and discover)
        var holders = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("ZYGGY_HEALTH_URL", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Cli/Commands/BusHost.cs");
    }

    [Fact]
    public void Src_NodeHealthPortOverride_TestHookOnly()
    {
        // Act: spec 61 slice 7 correction — ZYGGY_NODE_HEALTH_PORT is a test hook read by the node's composition root alone, never a node.json key
        var holders = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("ZYGGY_NODE_HEALTH_PORT", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Node/NodeHost.cs");
    }

    [Fact]
    public void Src_BusApiBaseOverride_OneLoopbackOnlyHolder()
    {
        // Act: spec 61 slice 7 correction — ZYGGY_BUS_API_BASE is read in one place (Core's test-hook extension, used by the CLI and the
        // node), which accepts a loopback URL only; never a node.json key
        var holders = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("ZYGGY_BUS_API_BASE", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs");
    }

    private static Dictionary<string, string> CliSourceFiles() =>
        SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Cli/", StringComparison.Ordinal))
            .ToDictionary(f => f, f => File.ReadAllText(Path.Combine(RepoRoot(), f)), StringComparer.Ordinal);

    [Fact]
    public void Src_Deliverable09Classes_NoConsoleClockOrStaticState()
    {
        // Arrange: spec 09 AC-13 — the new Core classes read no console, no clock of their own, hold no static mutable state
        string[] named = ["src/Zyggy.Core/Secrets/LinuxSecretStore.cs", "src/Zyggy.Core/Secrets/SecretFingerprint.cs", "src/Zyggy.Core/Secrets/SecretStoreUnavailableException.cs"];
        var texts = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/Secrets/Verbs/", StringComparison.Ordinal) || f.StartsWith("src/Zyggy.Core/Secrets/Windows/", StringComparison.Ordinal))
            .Concat(named)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(f => f, f => CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty), StringComparer.Ordinal);

        // Act
        var offenders = texts
            .Where(kv => kv.Value.Contains("Console.", StringComparison.Ordinal)
                || kv.Value.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("TimeProvider.System", StringComparison.Ordinal)
                || StaticMutableField().IsMatch(kv.Value))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Should().HaveCountGreaterThanOrEqualTo(9);
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_CredentialsDirectoryLiteral_OnlyInKnownReaders()
    {
        // Arrange: plan 09 A14 — the systemd variable is read by these files and no other; a new holder is a design change
        string[] allowed =
        [
            "src/Zyggy.Core/Secrets/CredentialFileSecretStore.cs", "src/Zyggy.Core/Secrets/CredentialSource.cs", "src/Zyggy.Core/Secrets/LinuxSecretStore.cs",
            "src/Zyggy.Core/Models/ClaudeCodeCliRunner.cs", "src/Zyggy.Core/Models/ModelRunRequest.cs", "src/Zyggy.Core/M365/M365Paths.cs",
            "src/Zyggy.Core/M365/Runs/M365RunRequest.cs", "src/Zyggy.Core/LinkedIn/LinkedInPaths.cs", "src/Zyggy.Core/Memory/SourceDenyList.cs",
        ];

        // Act
        var holders = SourceFiles()
            .Where(f => CommentLine().Replace(File.ReadAllText(f), string.Empty).Contains("CREDENTIALS_DIRECTORY", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        holders.Should().Contain("src/Zyggy.Core/Secrets/LinuxSecretStore.cs");
        holders.Should().OnlyContain(f => allowed.Contains(f));
    }

    [Fact]
    public void Src_SecretVerbs_NeverWriteArgv()
    {
        // Act: spec 09 AC-7 — the only arguments of the secret verbs are the two names (set, remove); a value never has a form on argv
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Zyggy.Cli", "Commands", "SecretCommand.cs"));

        // Assert
        Regex.Matches(source, @"new Argument<").Should().HaveCount(2);
        source.Should().NotContain("Argument<byte");
    }

    private static readonly string[] ProductReadmes = ["src/Zyggy.Cli/README.md", "src/Zyggy.Core/README.md", "src/Zyggy.Node/README.md", "src/Zyggy.Hub/README.md"];

    [Fact]
    public void Readmes_HubDocumented()
    {
        // Arrange: spec 11 Step 7 — the verb row, the two runbook entries, the Hub README served by `zyggy hub`, the Core folder row
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var cli = Read("src/Zyggy.Cli/README.md");
        var hub = Read("src/Zyggy.Hub/README.md");
        var core = Read("src/Zyggy.Core/README.md");

        // Act + Assert
        cli.Should().Contain("Hub fails to start").And.Contain("Hub refuses a principal").And.Contain("| `hub`");
        hub.Should().Contain("zyggy hub").And.NotContain("zyggy-hub");
        core.Should().Contain("Hub/");
    }

    [Fact]
    public void HubTestsAndFixtures_NonDefaultPrincipalOnly()
    {
        // Arrange: spec 11 AC-25 — the Hub's sources, tests and goldens are public: placeholders and the acme/alice principal only
        string[] directories = ["tests/golden/hub", "tests/Zyggy.Core.Tests/Hub", "tests/Zyggy.Integration/Hub", "src/Zyggy.Core/Hub"];
        var files = directories
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(RepoRoot(), d), "*", SearchOption.AllDirectories))
            .ToDictionary(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);

        // Act
        var offenders = files.Where(kv =>
                kv.Value.Contains("geoffrey", StringComparison.OrdinalIgnoreCase)
                || MailAddress().IsMatch(kv.Value)
                || GuidLiteral().IsMatch(kv.Value)
                || kv.Value.Contains("/home/", StringComparison.Ordinal)
                || kv.Value.Contains("/srv/", StringComparison.Ordinal)
                || kv.Value.Contains("C:\\Users\\", StringComparison.Ordinal))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        files.Should().HaveCountGreaterThanOrEqualTo(18);
        offenders.Should().BeEmpty();
        files.Values.Should().Contain(text => text.Contains("acme", StringComparison.Ordinal))
            .And.Contain(text => text.Contains("alice", StringComparison.Ordinal));
    }

    [Fact]
    public void Deploy_AndReadmes_NoRealIdentifierNoAbsoluteHomeNoSkipPermissions()
    {
        // Arrange: spec 10 AC-6 — the shipped deploy assets and the three product READMEs are public: placeholders only
        var files = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "deploy"), "*", SearchOption.AllDirectories)
            .Concat(ProductReadmes.Select(f => Path.Combine(RepoRoot(), f)))
            .ToDictionary(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);

        // Act
        var offenders = files.Where(kv =>
                kv.Value.Contains("geoffrey", StringComparison.OrdinalIgnoreCase)
                || MailAddress().IsMatch(kv.Value)
                || GuidLiteral().IsMatch(kv.Value)
                || kv.Value.Contains("/home/", StringComparison.Ordinal)
                || kv.Value.Contains("/srv/", StringComparison.Ordinal)
                || kv.Value.Contains("C:\\Users\\", StringComparison.Ordinal)
                || kv.Value.Contains("sharepoint.com", StringComparison.OrdinalIgnoreCase)
                || kv.Value.Split('\n').Any(l => l.Contains("dangerously-skip-permissions", StringComparison.Ordinal) && !l.Contains("never", StringComparison.Ordinal)))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        files.Should().HaveCountGreaterThanOrEqualTo(7);
        offenders.Should().BeEmpty();
        SecretSweep.AssertAbsent(files.Values);
    }

    [Fact]
    public void Readmes_NoWindowsServiceInstallWording()
    {
        // Act: spec 10 (owner 2026-10-26) — there is no Windows service; the laptops run a per-user logon task
        var offenders = ProductReadmes
            .SelectMany(f => File.ReadAllLines(Path.Combine(RepoRoot(), f)).Select((line, i) => (File: f, Line: i + 1, Text: line)))
            .Where(l => l.Text.Contains("Windows service", StringComparison.Ordinal)
                && (l.Text.Contains("install", StringComparison.OrdinalIgnoreCase) || l.Text.Contains("deliverable 10", StringComparison.Ordinal) || l.Text.Contains("register", StringComparison.OrdinalIgnoreCase)))
            .Select(l => $"{l.File}:{l.Line}")
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_NoOpenTelemetryNamespace()
    {
        // Arrange: spec 07 / O8 — telemetry is off in v1; no collector wired anywhere
        var files = SourceFiles()
            .Concat(Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.csproj", SearchOption.AllDirectories));

        // Act
        var offenders = files
            .Where(f => File.ReadAllText(f).Contains("OpenTelemetry", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .ToList();

        // Assert
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Src_ContextSpoolDirectoryLiteral_OnlyInContextSpool()
    {
        // Act: spec 12 A6 — the node-state directory <nodeDir>/context/<tenant> is built in ContextSpool.DirectoryFor only. The bare word
        // "context" is also the §4 envelope type (EnvelopeWire), the bus folder BusPaths parses and the commit action (BusRepository), so the
        // probe is a line that builds a path with it; the bus folder itself is pinned by Src_BusPathLiterals_OnlyInBusPaths.
        var holders = SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/", StringComparison.Ordinal))
            .Where(f => File.ReadAllLines(Path.Combine(RepoRoot(), f)).Any(l => l.Contains("\"context\"", StringComparison.Ordinal) && l.Contains("Path.", StringComparison.Ordinal)))
            .ToList();

        // Assert
        holders.Should().Equal("src/Zyggy.Core/Bus/ContextSpool.cs");
    }

    [Fact]
    public void Src_ContextVerbAndClasses_NeverNameAMemoryPrincipal()
    {
        // Arrange: spec 12 AC-22 — nodes never write durable memory and read no memory principal
        string[] forbidden = ["ZYGGY_MEMORY_ROOT", "ZYGGY_TENANT", "ZYGGY_USER", "ZYGGY_TIMEZONE", "MemoryEnvironment", "MemoryPaths", "Principal", "inbox"];
        var files = ContextSourceFiles().Where(f => f.StartsWith("src/", StringComparison.Ordinal)).ToList();

        // Act
        var offenders = files
            .SelectMany(f => forbidden.Where(word => CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty).Contains(word, StringComparison.Ordinal)).Select(word => $"{f}: {word}"))
            .ToList();

        // Assert
        files.Should().HaveCountGreaterThanOrEqualTo(8);
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void ContextTestsAndFixtures_NonDefaultIdentityOnly()
    {
        // Arrange: spec 12 AC-28 — public: acme, home-laptop, central, calizr and the fixture session id only
        const string FixtureSession = "0b7c3d1e-4f5a-4b6c-8d7e-9f0a1b2c3d4e";
        var texts = ContextSourceFiles().ToDictionary(f => f, f => File.ReadAllText(Path.Combine(RepoRoot(), f)), StringComparer.Ordinal);

        // Act
        var offenders = texts.Where(kv =>
                kv.Value.Contains("geoffrey", StringComparison.OrdinalIgnoreCase)
                || MailAddress().IsMatch(kv.Value)
                || GuidLiteral().Matches(kv.Value).Any(m => !string.Equals(m.Value, FixtureSession, StringComparison.OrdinalIgnoreCase))
                || kv.Value.Contains("/srv/", StringComparison.Ordinal)
                || kv.Value.Contains("C:\\Users\\", StringComparison.Ordinal)
                || (kv.Value.Contains("/home/", StringComparison.Ordinal) && !kv.Value.Contains("/home/alice/", StringComparison.Ordinal)))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Should().HaveCountGreaterThanOrEqualTo(18);
        offenders.Should().BeEmpty();
        texts.Values.Should().Contain(t => t.Contains("acme", StringComparison.Ordinal))
            .And.Contain(t => t.Contains("home-laptop", StringComparison.Ordinal))
            .And.Contain(t => t.Contains("calizr", StringComparison.Ordinal));
    }

    [Fact]
    public void Readmes_ContextDocumented()
    {
        // Arrange: spec 12 Step 10 — the verb row, the troubleshooting table, the Core rows
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var cli = Read("src/Zyggy.Cli/README.md");
        var core = Read("src/Zyggy.Core/README.md");
        var contextRow = cli.Split('\n').First(l => l.StartsWith("| `context [", StringComparison.Ordinal));

        // Act + Assert
        foreach (var text in new[] { "## Troubleshooting — Context", "refused: matches secret pattern", "context failed at pull", "committed locally, not yet pushed", "spool left behind", "cap reached", "bus-conflict.md" })
        {
            cli.Should().Contain(text);
        }

        contextRow.Should().Contain("--stop-hook").And.Contain("--flush").And.Contain("to: central");
        foreach (var text in new[] { "ContextSubmitter", "ContextSpool", "ContextFlusher", "FactLine", "PublishContextAsync" })
        {
            core.Should().Contain(text);
        }
    }

    // Spec 15 AC-16 (slice 2): the two job-hook runbook rows in the Core README, with the outcome each one names.
    [Fact]
    public void Readmes_JobHookRunbookRowsDocumented()
    {
        // Arrange
        var core = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Core/README.md")).Split('\n');

        // Act
        var blocked = core.SingleOrDefault(l => l.StartsWith("| Jobs: blocked tool calls |", StringComparison.Ordinal));
        var unavailable = core.SingleOrDefault(l => l.StartsWith("| Jobs: hook unavailable |", StringComparison.Ordinal));

        // Assert
        new
        {
            Blocked = blocked is not null && blocked.Contains("blocked: <n> tool call(s)", StringComparison.Ordinal) && blocked.Contains("--allowed-tools", StringComparison.Ordinal),
            Unavailable = unavailable is not null && unavailable.Contains("claude_error: hook unavailable: <path>", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Blocked = true, Unavailable = true });
    }

    // Spec 15, reviews of 2026-11-14: the two rows name the widened protection, the simple-command rule and what it costs, the
    // hook's stated limit and the self-test.
    [Fact]
    public void Readmes_JobHookLimitsAndSelfTestDocumented()
    {
        // Arrange
        var core = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Core/README.md")).Split('\n');

        // Act
        var blocked = core.Single(l => l.StartsWith("| Jobs: blocked tool calls |", StringComparison.Ordinal));
        var unavailable = core.Single(l => l.StartsWith("| Jobs: hook unavailable |", StringComparison.Ordinal));

        // Assert
        new
        {
            AnyDepth = blocked.Contains("at any depth", StringComparison.Ordinal),
            Simple = blocked.Contains("matches only a simple command", StringComparison.Ordinal) && blocked.Contains("not a simple command (<what>)", StringComparison.Ordinal),
            Cost = blocked.Contains("redirections (`2>&1`", StringComparison.Ordinal) && blocked.Contains("may do anything in the shell", StringComparison.Ordinal),
            Limit = blocked.Contains("built at run time", StringComparison.Ordinal) && blocked.Contains("tripwire", StringComparison.Ordinal),
            SelfTest = unavailable.Contains("self-test", StringComparison.Ordinal) && unavailable.Contains("must exit 2", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { AnyDepth = true, Simple = true, Cost = true, Limit = true, SelfTest = true });
    }

    // Spec 15 AC-16 (slice 3): the CLI table rows of report, registry and hook, each naming its exit codes or its caller.
    [Fact]
    public void Readmes_ReportRegistryHookVerbRowsDocumented()
    {
        // Arrange
        var cli = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Cli/README.md")).Split('\n');

        // Act
        var report = cli.SingleOrDefault(l => l.StartsWith("| `report <id>", StringComparison.Ordinal));
        var registry = cli.SingleOrDefault(l => l.StartsWith("| `registry [--machine <name>]", StringComparison.Ordinal));
        var hook = cli.SingleOrDefault(l => l.StartsWith("| `hook pre-tool-use", StringComparison.Ordinal));

        // Assert
        new
        {
            Report = report is not null && report.Contains("Exit 0 found · 1 no report (yet) · 2 not a ULID · 3 configuration", StringComparison.Ordinal),
            Registry = registry is not null && registry.Contains("(stale)", StringComparison.Ordinal) && registry.Contains("Exit 0", StringComparison.Ordinal),
            Hook = hook is not null && hook.Contains("--settings", StringComparison.Ordinal) && hook.Contains("exit 2", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Report = true, Registry = true, Hook = true });
    }

    // Spec 18 AC-35 (group A): the verb rows of work, ask, decide and decisions with their exit codes, the supervision keys, and a
    // runbook row for each failure mode the group builds ("Refused text", "No status from a laptop").
    [Fact]
    public void Readmes_SupervisionSeeAndAnswerDocumented()
    {
        // Arrange
        var cli = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Cli/README.md")).Split('\n');
        var node = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Node/README.md"));
        var core = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Core/README.md"));

        // Act
        string? Row(string start) => cli.SingleOrDefault(l => l.StartsWith(start, StringComparison.Ordinal));
        bool Has(string? row, params string[] texts) => row is not null && texts.All(t => row.Contains(t, StringComparison.Ordinal));
        string[] keys = ["supervision.enabled", "supervision.detail", "supervision.statusMinutes", "supervision.workMachines"];

        // Assert
        new
        {
            Work = Has(Row("| `work ["), "--session-start", "--turn-end", "--session-end", "--step <label> --session <id>", "waiting for Central", "always exit 0"),
            Ask = Has(Row("| `ask [--wait <minutes>] [--option <line>]… --default <line> <question>`"), "Exit 0", "8 prints `no answer; default: <default>`", "5 a secret pattern", "ZYGGY_JOB"),
            Decide = Has(Row("| `decide --reply-to <id> --kind <kind> --basis verified\\|reported"), "3 not Central", "5 a secret pattern", "archive/YYYY-MM/"),
            Decisions = Has(Row("| `decisions [--since <YYYY-MM-DD>] [--mandate <id>]`"), "newest first", "archived"),
            CliKeys = keys.All(k => cli.Count(l => l.StartsWith("| `" + k + "` |", StringComparison.Ordinal)) == 1),
            NodeKeys = keys.All(k => node.Contains("`" + k + "`", StringComparison.Ordinal)),
            RefusedText = Has(Row("| Refused text — "), "exit 5", "Nothing was signed or written"),
            NoStatus = Has(Row("| No status from a laptop — "), "supervision.enabled", "zyggy probe reach"),
            Core = core.Contains("## Central supervision: see and answer (deliverable 18, group A)", StringComparison.Ordinal) && core.Contains("`AskFlow`", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Work = true, Ask = true, Decide = true, Decisions = true, CliKeys = true, NodeKeys = true, RefusedText = true, NoStatus = true, Core = true });
    }

    // Spec 18 AC-35 (group B): the mandate verbs, the submit under a mandate, the guard's read root, the keys of Central's wake,
    // and a runbook row for each failure mode the group builds.
    [Fact]
    public void Readmes_SupervisionMandateDocumented()
    {
        // Arrange
        var cli = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Cli/README.md")).Split('\n');
        var node = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Node/README.md"));
        var core = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Core/README.md"));

        // Act
        string? Row(string start) => cli.SingleOrDefault(l => l.StartsWith(start, StringComparison.Ordinal));
        bool Has(string? row, params string[] texts) => row is not null && texts.All(t => row.Contains(t, StringComparison.Ordinal));
        string[] keys = ["supervision.project", "supervision.runsPerHour", "supervision.outboundPaths"];
        string[] runbook =
        [
            "Mandate refused", "Mandate paused", "Usage limit", "Supervisor could not decide", "Supervisor does not start",
            "Upgrade before a mandate", "Branch moved under a job",
        ];

        // Assert
        new
        {
            Grant = Has(Row("| `mandate grant --to <machine> --project <name> --goal <line>"), "--expires", "attended", "3 not Central", "`mandate show`", "`mandate revoke <id>`", "`mandate resume <id>`"),
            Submit = Has(Row("| `submit --mandate <id> --to <machine> --kind <kind> --step <label>"), "--ref <id>", "--base <branch>", "exit 3", "names the limit"),
            Hook = Has(Row("| `hook pre-tool-use"), "--read-root <path>", "read outside the read root"),
            CliKeys = keys.All(k => cli.Count(l => l.StartsWith("| `" + k + "` |", StringComparison.Ordinal)) == 1),
            NodeKeys = keys.All(k => node.Contains("`" + k + "`", StringComparison.Ordinal)),
            Runbook = runbook.Where(title => cli.Count(l => l.StartsWith("| " + title + " — ", StringComparison.Ordinal)) != 1).ToArray(),
            Wake = node.Contains("supervisor run on", StringComparison.Ordinal),
            Core = core.Contains("## Central supervision: mandate and supervisor (deliverable 18, group B)", StringComparison.Ordinal) && core.Contains("`SupervisorWake`", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Grant = true, Submit = true, Hook = true, CliKeys = true, NodeKeys = true, Runbook = Array.Empty<string>(), Wake = true, Core = true });
    }

    // Spec 15 AC-16 (slice 4): the Node README's health row, node.json row and what-to-do row for the zyggy-core commit.
    [Fact]
    public void Readmes_AgentCoreHealthRowDocumented()
    {
        // Arrange
        var node = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Node/README.md")).Split('\n');

        // Act
        var health = node.SingleOrDefault(l => l.StartsWith("| `agentCoreSha` |", StringComparison.Ordinal));
        var key = node.SingleOrDefault(l => l.StartsWith("| `agentCore.path` |", StringComparison.Ordinal));
        var runbook = node.SingleOrDefault(l => l.StartsWith("| zyggy-core commit unknown |", StringComparison.Ordinal));

        // Assert
        new
        {
            Health = health is not null && health.Contains("`agentCore.path`", StringComparison.Ordinal) && health.Contains("`null`", StringComparison.Ordinal) && !health.Contains("until deliverable 15", StringComparison.Ordinal),
            Key = key is not null && key.Contains("C:/agents/zyggy-core", StringComparison.Ordinal) && key.Contains("~/agents/zyggy-core", StringComparison.Ordinal),
            Runbook = runbook is not null && runbook.Contains("agent-core: <path> is not a git checkout", StringComparison.Ordinal) && runbook.Contains("zyggy-core unknown", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Health = true, Key = true, Runbook = true });
    }

    // Spec 13 AC-34/AC-35: the pickup is documented, its files use placeholder identities only, its classes hold no clock or state.
    [Fact]
    public void Readmes_PickupDocumented()
    {
        // Arrange
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var node = Read("src/Zyggy.Node/README.md");
        var deploy = Read("deploy/README.md");

        // Act + Assert
        foreach (var text in new[]
                 {
                     "## Troubleshooting — Pickup", "Pickup: configuration error", "Pickup: file left on the bus", "Pickup: archive failed / deferred",
                     "Pickup: secret-shaped line dropped", "Pickup: slow (throttled)", "\"activeSeconds\": 1", "pickup.conf", "measured value pending",
                 })
        {
            node.Should().Contain(text);
        }

        node.Should().NotContain("about a second");
        deploy.Should().Contain("pickup.conf.example").And.Contain("Required on Central");
    }

    [Fact]
    public void PickupTestsAndFixtures_NonDefaultIdentityOnly()
    {
        // Arrange
        var texts = PickupSourceFiles().ToDictionary(f => f, f => File.ReadAllText(Path.Combine(RepoRoot(), f)), StringComparer.Ordinal);

        // Act
        var offenders = texts.Where(kv =>
                kv.Value.Contains("geoffrey", StringComparison.OrdinalIgnoreCase)
                || MailAddress().IsMatch(kv.Value)
                || GuidLiteral().IsMatch(kv.Value)
                || kv.Value.Contains("/srv/", StringComparison.Ordinal)
                || kv.Value.Contains("/home/", StringComparison.Ordinal)
                || kv.Value.Contains("C:\\Users\\", StringComparison.Ordinal))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Should().HaveCountGreaterThanOrEqualTo(20);
        offenders.Should().BeEmpty();
        foreach (var label in new[] { "acme", "alice", "home-laptop", "calizr" })
        {
            texts.Values.Should().Contain(t => t.Contains(label, StringComparison.Ordinal), label);
        }
    }

    [Fact]
    public void Src_PickupClasses_NoConsoleClockOrStaticState()
    {
        // Arrange
        var texts = PickupSourceFiles().Where(f => f.StartsWith("src/", StringComparison.Ordinal))
            .ToDictionary(f => f, f => CommentLine().Replace(File.ReadAllText(Path.Combine(RepoRoot(), f)), string.Empty), StringComparer.Ordinal);

        // Act
        var offenders = texts
            .Where(kv => kv.Value.Contains("Console.", StringComparison.Ordinal)
                || kv.Value.Contains("DateTime.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("DateTimeOffset.UtcNow", StringComparison.Ordinal)
                || kv.Value.Contains("TimeProvider.System", StringComparison.Ordinal)
                || StaticMutableField().IsMatch(kv.Value))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Keys.Should().BeEquivalentTo(
            "src/Zyggy.Core/Bus/ArchiveMonths.cs", "src/Zyggy.Core/Bus/BusPickup.cs", "src/Zyggy.Core/Bus/PickupCandidate.cs",
            "src/Zyggy.Core/Bus/PickupResult.cs", "src/Zyggy.Core/Memory/PickupConfiguration.cs", "src/Zyggy.Core/Memory/PickupInbox.cs");
        offenders.Should().BeEmpty();
    }

    // Spec 16 AC-18: every Failure-modes row that names a runbook entry has it in the Core README's jobs runbook; the Cli README names
    // --worktree; the Integration README names gate part 2.
    [Fact]
    public void Readmes_WorktreeExecutionDocumented()
    {
        // Arrange
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var core = Read("src/Zyggy.Core/README.md");
        var cli = Read("src/Zyggy.Cli/README.md");
        var integration = Read("tests/Zyggy.Integration/README.md");
        string[] runbook = ["| Jobs: git_error before the run |", "| Jobs: worktree kept |", "| Jobs: branch not pushed |", "| Jobs: stale worktree folder |", "WorktreeRun"];

        // Act
        var missing = runbook.Where(h => !core.Contains(h, StringComparison.Ordinal))
            .Concat(cli.Contains("--worktree", StringComparison.Ordinal) ? [] : ["cli: --worktree"])
            .Concat(integration.Contains("part 2 (deliverable 16)", StringComparison.Ordinal) ? [] : ["integration: part 2 (deliverable 16)"])
            .ToList();

        // Assert
        missing.Should().BeEmpty();
    }

    // AC-17 (spec 53, slice 8): each new Failure-modes entry of the named-branch job has its row in the Core README's jobs runbook, and
    // that row's "What to do" cell names its fix; the Cli README's `submit` verb row documents --branch and --description.
    [Theory]
    [InlineData("Jobs: branch name refused", "`zyggy submit`")]
    [InlineData("Jobs: branch on a mandate job", "without `--branch`")]
    [InlineData("Jobs: named branch not changed", "`zyggy/<id>`")]
    [InlineData("Jobs: report names zyggy/<id> although --branch was given", "upgrade")]
    public void Readmes_NamedBranchRunbookRowNamesItsFix(string entry, string remedy)
    {
        // Arrange
        var core = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Core/README.md")).Split('\n');

        // Act
        var row = core.SingleOrDefault(l => l.StartsWith("| " + entry + " |", StringComparison.Ordinal));
        var whatToDo = row?.TrimEnd('\r', ' ', '|').Split(" | ")[^1];

        // Assert
        whatToDo.Should().NotBeNull().And.Contain(remedy);
    }

    // AC-17 (spec 53, slice 8): the Cli README's `submit` verb row names both new options.
    [Fact]
    public void Readmes_SubmitRowDocumentsBranchAndDescription()
    {
        // Arrange
        var cli = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Cli/README.md")).Split('\n');

        // Act
        // The plain submit row; the submit under a mandate has a row of its own (spec 18).
        var submit = cli.Single(l => l.StartsWith("| `submit --to <machine> --project ", StringComparison.Ordinal));

        // Assert
        new
        {
            Branch = submit.Contains("--branch <name>", StringComparison.Ordinal),
            Description = submit.Contains("--description <text>", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Branch = true, Description = true });
    }

    // Spec 17 AC-20: the four sweep runbook rows in the Node README, which also names the sweep and its node.json key; the Cli README
    // names the verb with --dry-run and the key; the Core README names the pass; the Integration README names gate part 3.
    [Fact]
    public void Readmes_SweepDocumented()
    {
        // Arrange
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var node = Read("src/Zyggy.Node/README.md");
        var cli = Read("src/Zyggy.Cli/README.md");
        var core = Read("src/Zyggy.Core/README.md");
        var integration = Read("tests/Zyggy.Integration/README.md");
        string[] nodeNeedles = ["| Job failed 3 times |", "| Sweep: nothing happens |", "| Sweep: cannot sign |", "| Sweep: a job ran twice |", "## Sweep", "| `sweep.intervalMinutes` |"];
        string[] cliNeedles = ["| `sweep [--dry-run]", "| `sweep.intervalMinutes` |"];
        string[] coreNeedles = ["`BusSweep`", "`AddBusSweep`", "attempts_exhausted"];

        // Act
        var missing = nodeNeedles.Where(n => !node.Contains(n, StringComparison.Ordinal)).Select(n => "node: " + n)
            .Concat(cliNeedles.Where(n => !cli.Contains(n, StringComparison.Ordinal)).Select(n => "cli: " + n))
            .Concat(coreNeedles.Where(n => !core.Contains(n, StringComparison.Ordinal)).Select(n => "core: " + n))
            .Concat(integration.Contains("part 3 (deliverable 17)", StringComparison.Ordinal) ? [] : ["integration: part 3 (deliverable 17)"])
            .ToList();

        // Assert
        missing.Should().BeEmpty();
    }

    // Spec 41 AC-48/AC-49, plan 41 Step 14: every failure mode has its runbook row in the README the spec names, the Central drop-in
    // documents its two additions, and the files the deliverable added use placeholder identities only.
    [Fact]
    public void Readmes_ArchiveFromNodeDocumented()
    {
        // Arrange
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var cli = Read("src/Zyggy.Cli/README.md");
        var node = Read("src/Zyggy.Node/README.md");
        var core = Read("src/Zyggy.Core/README.md");
        var deploy = Read("deploy/README.md");
        var dropIn = Read("deploy/systemd/zyggy-node.service.d/pickup.conf.example");

        // Act + Assert
        foreach (var text in new[]
                 {
                     "| `archive --project", "## Troubleshooting — Archive from a laptop", "Archive from a laptop: too large",
                     "Archive from a laptop: OneDrive folder not available", "Context or item not sent", "archive.oneDriveFolder", "archive.itemMaxBytes",
                 })
        {
            cli.Should().Contain(text);
        }

        foreach (var text in new[]
                 {
                     "Pickup: archive items", "Archive from a laptop: refused on Central", "drive_missing", "Archive from a laptop: item waits on the bus",
                     "Pickup: OneDrive fetch failing", "Pickup: OneDrive fetch not configured", "Pickup: archive configuration missing",
                     "Pickup: file left on the bus", "items/", "Bus repository too large", "Pickup: memory push deferred / files not committed",
                 })
        {
            node.Should().Contain(text);
        }

        foreach (var text in new[] { "item_drive_wait_hours", "ItemSubmitter", "ItemFields", "ItemDriveFetcher", "AddBytesAsync", "SettleAsync" })
        {
            core.Should().Contain(text);
        }

        dropIn.Should().Contain("ZYGGY_INSTANCE_DIR").And.Contain("m365-app-key").And.Contain("deliverable 41");
        deploy.Should().Contain("ZYGGY_INSTANCE_DIR").And.Contain("m365-app-key").And.Contain("Central before the laptops");
    }

    [Fact]
    public void ArchiveFromNodeFiles_NonDefaultIdentityOnly()
    {
        // Arrange
        const string Mailbox = "alice@acme.example";
        var texts = ArchiveFromNodeFiles().ToDictionary(f => f, f => File.ReadAllText(Path.Combine(RepoRoot(), f)), StringComparer.Ordinal);

        // Act
        var offenders = texts.Where(kv =>
                kv.Value.Contains("geoffrey", StringComparison.OrdinalIgnoreCase)
                || MailAddress().Matches(kv.Value).Any(m => AnyAddress().Matches(m.Value).Any(a => !string.Equals(a.Value, Mailbox, StringComparison.Ordinal)))
                || GuidLiteral().IsMatch(kv.Value)
                || kv.Value.Contains("/srv/", StringComparison.Ordinal)
                || kv.Value.Contains("/home/", StringComparison.Ordinal)
                || kv.Value.Contains("C:\\Users\\", StringComparison.Ordinal))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Should().HaveCountGreaterThanOrEqualTo(45);
        offenders.Should().BeEmpty();
        foreach (var label in new[] { "acme", "home-laptop", "work-laptop", "calizr" })
        {
            texts.Values.Should().Contain(t => t.Contains(label, StringComparison.Ordinal), label);
        }
    }

    // Spec 42 AC-24/AC-28, plan 42 Step 8: every failure mode of `zyggy setup` and the installer has its row in the Cli README, the Core
    // and deploy READMEs document the new surface, and the files the deliverable added use placeholder identities only.
    [Fact]
    public void Readmes_SetupDocumented()
    {
        // Arrange
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var cli = Read("src/Zyggy.Cli/README.md");
        var core = Read("src/Zyggy.Core/README.md");
        var deploy = Read("deploy/README.md");

        // Act + Assert
        foreach (var text in new[]
                 {
                     "| `setup --config", "## Troubleshooting — Setup", "Old zyggy still on PATH", "Old node holds port 4711", "`node.json` refused by setup",
                     "GitHub token missing", "Spike file store left on the laptop", "Claude settings not valid JSON — left untouched",
                     "zyggy-core clone fails behind the proxy", "zyggy-core path taken", "zyggy-core not updated", "PATH or settings not seen",
                     "`/status`", "`setup` never writes managed files", "`install.ps1` (`zyggy setup`) sets it", "setup: spike file store: left as is",
                 })
        {
            cli.Should().Contain(text);
        }

        foreach (var text in new[] { "Setup/", "CoreCheckout", "ClaudeSettingsMerge", "SkillInstaller", "3 > 4 > 6 > 0" })
        {
            core.Should().Contain(text);
        }

        deploy.Should().Contain("-CorePath").And.Contain("zyggy setup").And.Contain("the laptop runbook is one command: `zyggy-core/runbooks/install-node.md` \"Laptop\"");
    }

    // AC-10 (spec 55, slice 4): the Cli README documents `zyggy settings` with its forms and exit codes and has the runbook rows of the
    // spec's Failure-modes table; the Node README names the verb beside its node.json keys; the Core README names the class and its exits.
    [Fact]
    public void Readmes_SettingsVerbDocumented()
    {
        // Arrange
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var cli = Read("src/Zyggy.Cli/README.md");
        var node = Read("src/Zyggy.Node/README.md");
        var core = Read("src/Zyggy.Core/README.md");
        string[] cliNeedles =
        [
            "| `settings show", "settings add devRoots <path> --exclude <glob>", "Exit 0 changed or unchanged · 2", "· 3 not Central", "· 5 an unattended run",
            "## Troubleshooting — Settings", "| Settings: value refused", "| Settings: refused", "| Settings: node.json refused while running",
            "| Settings: restart needed", "| Settings: reverse a change",
        ];
        string[] nodeNeedles = ["`zyggy settings`", "only on Central"];
        string[] coreNeedles = ["`SettingsVerb`", "exit 0 done or unchanged, 2", "5 an unattended run"];

        // Act
        var missing = cliNeedles.Where(n => !cli.Contains(n, StringComparison.Ordinal)).Select(n => "cli: " + n)
            .Concat(nodeNeedles.Where(n => !node.Contains(n, StringComparison.Ordinal)).Select(n => "node: " + n))
            .Concat(coreNeedles.Where(n => !core.Contains(n, StringComparison.Ordinal)).Select(n => "core: " + n))
            .ToList();

        // Assert
        missing.Should().BeEmpty();
    }

    // AC-27 (spec 46, slice 7, reminder rows): the Cli README documents the `remind` verbs with their exits, the two `reminders.*`
    // node.json keys, and one troubleshooting row per reminder failure mode of the spec (store unreadable, time zone missing, an
    // unattended refusal); spec 67 (D4) removed the mail rows (notice refused, notices off), which the README no longer holds.
    [Fact]
    public void Readmes_RemindVerbsAndKeysDocumented()
    {
        // Arrange
        var cli = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Cli/README.md"));
        string[] needles =
        [
            "| `remind add --due <YYYY-MM-DD\\|YYYY-MM-DDTHH:MM> --text <text> [--ref <text>] [--overdue-ok]`", "| `remind list [--all] [--json]`",
            "| `remind change <R-id> [--due …] [--text …]`", "| `remind done <R-id>` · `remind cancel <R-id>`", "| `remind repair`",
            "`R<n> due <weekday> <local due> (day\\|time)`", "Exit 0 · 3 configuration", "· 4 usage", "· 5 refused", "· 6 unknown id",
            "| `reminders.enabled`", "| `reminders.dayNotifyAt`",
            "## Troubleshooting — Reminders", "| Reminder store unreadable", "| Reminder time zone missing",
            "| Reminder refused in an unattended run",
        ];
        string[] gone = ["| Reminder notice not sent", "| Reminder notices off", "| No mail from Central"];

        // Act
        var wrong = needles.Where(n => !cli.Contains(n, StringComparison.Ordinal)).Concat(gone.Where(n => cli.Contains(n, StringComparison.Ordinal))).ToList();

        // Assert
        wrong.Should().BeEmpty();
    }

    // AC-27 (spec 46, slice 12, follow-up rows): the Cli README documents the `followup` verbs with their exits, the four `followups.*`
    // node.json keys, the bounce watch `m365 log` adds, and one troubleshooting row per follow-up failure mode of the spec (check failing,
    // unmatched, not recorded by `m365 log`, the check off); spec 67 (D4) removed the "notice refused" mail row.
    [Fact]
    public void Readmes_FollowUpVerbsAndKeysDocumented()
    {
        // Arrange
        var cli = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Cli/README.md"));
        string[] needles =
        [
            "| `followup list [--all] [--json]`", "| `followup reply <F-id\\|last> --days <n>`", "| `followup cancel <F-id>`",
            "`F<n> reply watch until <weekday> <d> <Mon> <yyyy>`", "CLAUDE_SESSION_ID", "the newest follow-up sent in the last 30 minutes",
            "`followup: --days must be 1 to <max> (followups.maxReplyDays)`", "`F<n> is <state> and takes no reply watch`",
            "| `followups.enabled`", "| `followups.locateWindowMinutes`", "| `followups.bounceWindowHours`", "| `followups.maxReplyDays`",
            "`recipient_name`", "never an address",
            "## Troubleshooting — Mail follow-ups", "| Follow-up check failing", "| Mail follow-up unmatched",
            "| Follow-up not recorded", "| Follow-up check off",
        ];
        string[] gone = ["| Follow-up notice not sent"];

        // Act
        var wrong = needles.Where(n => !cli.Contains(n, StringComparison.Ordinal)).Concat(gone.Where(n => cli.Contains(n, StringComparison.Ordinal))).ToList();

        // Assert
        wrong.Should().BeEmpty();
    }

    // AC-17 (spec 55, slice 6): the Node and Core READMEs document the changed `discovery.exclude` rule (an excluded folder is not published)
    // and the five keys a running node applies; the Cli README's "Supervisor does not start" row needs no restart any more.
    [Fact]
    public void Readmes_SettingsAppliedWhileRunningDocumented()
    {
        // Arrange
        static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));
        var cli = Read("src/Zyggy.Cli/README.md");
        var node = Read("src/Zyggy.Node/README.md");
        var core = Read("src/Zyggy.Core/README.md");
        string[] nodeNeedles = ["never published as a project", "## Settings applied while running", "`settings: applied <keys>`", "need a restart of the node"];
        string[] coreNeedles = ["`SettingsInUse`", "never published as a project", "applied while running"];
        string[] cliNeedles = ["never published as a project", "the `settings` skill: `zyggy settings set supervision.project <name>`"];
        string supervisorRow = cli.Split('\n').Single(l => l.StartsWith("| Supervisor does not start", StringComparison.Ordinal));

        // Act
        var missing = nodeNeedles.Where(n => !node.Contains(n, StringComparison.Ordinal)).Select(n => "node: " + n)
            .Concat(coreNeedles.Where(n => !core.Contains(n, StringComparison.Ordinal)).Select(n => "core: " + n))
            .Concat(cliNeedles.Where(n => !cli.Contains(n, StringComparison.Ordinal)).Select(n => "cli: " + n))
            .Concat(supervisorRow.Contains("restart the node", StringComparison.Ordinal) ? ["cli: Supervisor does not start still says restart the node"] : [])
            .Concat(cli.Contains("a project's own name is never checked", StringComparison.Ordinal) ? ["cli: the old exclude rule is still there"] : [])
            .ToList();

        // Assert
        missing.Should().BeEmpty();
    }

    // Spec 15 slice 6: the setup row names the two new skill lines and what a checkout without them gives.
    [Fact]
    public void Readmes_SetupBusAndDiscoverSkillsDocumented()
    {
        // Arrange
        var setupRow = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Cli/README.md")).Split('\n').Single(l => l.StartsWith("| `setup --config", StringComparison.Ordinal));
        var core = File.ReadAllText(Path.Combine(RepoRoot(), "src/Zyggy.Core/README.md"));

        // Act
        var documented = new
        {
            Lines = setupRow.Contains("`setup: skill bus: …`", StringComparison.Ordinal) && setupRow.Contains("`setup: skill discover: …`", StringComparison.Ordinal),
            Absent = setupRow.Contains("left as is - not in this zyggy-core checkout", StringComparison.Ordinal),
            Core = core.Contains("`SkillBus`", StringComparison.Ordinal) && core.Contains("`SkillDiscover`", StringComparison.Ordinal),
        };

        // Assert
        documented.Should().BeEquivalentTo(new { Lines = true, Absent = true, Core = true });
    }

    [Fact]
    public void SetupFiles_NonDefaultIdentityOnly()
    {
        // Arrange: the one address allowed is the harness's git committer, the same placeholder every fixture uses
        const string Committer = "test@zyggy.org";
        var texts = SetupFiles().ToDictionary(f => f, f => File.ReadAllText(Path.Combine(RepoRoot(), f)), StringComparer.Ordinal);

        // Act
        var offenders = texts.Where(kv =>
                kv.Value.Contains("geoffrey", StringComparison.OrdinalIgnoreCase)
                || MailAddress().Matches(kv.Value).Any(m => AnyAddress().Matches(m.Value).Any(a => !string.Equals(a.Value, Committer, StringComparison.Ordinal)))
                || GuidLiteral().IsMatch(kv.Value)
                || kv.Value.Contains("/srv/", StringComparison.Ordinal)
                || kv.Value.Contains("/home/", StringComparison.Ordinal)
                || kv.Value.Contains("/Users/", StringComparison.Ordinal)
                || kv.Value.Contains("C:\\Users\\", StringComparison.Ordinal))
            .Select(kv => kv.Key)
            .ToList();

        // Assert
        texts.Should().HaveCountGreaterThanOrEqualTo(30);
        offenders.Should().BeEmpty();
        foreach (var label in new[] { "acme", "home-laptop" })
        {
            texts.Values.Should().Contain(t => t.Contains(label, StringComparison.Ordinal), label);
        }
    }

    /// <summary>The files plan 42 (laptop setup in one command) added under src/ and tests/.</summary>
    private static List<string> SetupFiles()
    {
        string[] folders = ["src/Zyggy.Core/Setup", "tests/Zyggy.Core.Tests/Setup", "tests/Zyggy.Integration/Setup"];
        string[] named = ["src/Zyggy.Cli/Commands/SetupCommand.cs", "tests/Zyggy.Integration/Infrastructure/CoreTemplateFixture.cs"];
        return folders
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(RepoRoot(), d), "*", SearchOption.AllDirectories))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Concat(named)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The files plan 41 (archive from any node) added under src/, tests/ and deploy/, plus every test file named after its types.</summary>
    private static List<string> ArchiveFromNodeFiles()
    {
        string[] named =
        [
            "src/Zyggy.Cli/Commands/ArchiveCommand.cs", "src/Zyggy.Core/Bus/ArchiveDropFolder.cs", "src/Zyggy.Core/Bus/ItemChecks.cs", "src/Zyggy.Core/Bus/ItemFiler.cs",
            "src/Zyggy.Core/Bus/ItemRequest.cs", "src/Zyggy.Core/Bus/ItemSubmission.cs", "src/Zyggy.Core/Bus/ItemSubmitter.cs", "src/Zyggy.Core/Bus/ItemSubmitterOptions.cs",
            "src/Zyggy.Core/Bus/ItemDriveFetcher.cs", "src/Zyggy.Core/Bus/ItemDriveOptions.cs", "src/Zyggy.Core/Bus/PickupItemReport.cs", "src/Zyggy.Core/Bus/SettledItem.cs",
            "src/Zyggy.Core/Configuration/ArchiveSettings.cs", "src/Zyggy.Core/Envelope/ItemBody.cs", "src/Zyggy.Core/Envelope/ItemFields.cs", "src/Zyggy.Core/Envelope/ItemRoute.cs",
            "src/Zyggy.Core/Memory/ArchiveAddBytes.cs", "src/Zyggy.Core/Memory/ArchiveLimits.cs", "src/Zyggy.Core/M365/Graph/GraphFailureClass.cs",
            "tests/Zyggy.Integration/Infrastructure/PickupArchiveMemory.cs", "deploy/systemd/zyggy-node.service.d/pickup.conf.example",
        ];
        string[] prefixes =
        [
            "BusPickupItem", "BusPickupOneDriveItem", "BusRepositorySettle", "FileSystemArchiveDropFolder", "ItemChecks", "ItemRequest", "ItemSubmitter", "ItemDriveFetcher",
            "PickupItemReport", "ItemBody", "ItemEnvelope", "ArchiveServiceAddBytes", "ArchiveCommandOneDrive", "ArchiveCommandTests", "GraphHttpRetryAfter",
            "GraphReaderDownload", "ArchiveOffloadItemAdoption", "P1_ArchiveFromNode", "item-bus", "item-onedrive",
        ];
        var tests = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "tests"), "*", SearchOption.AllDirectories)
            .Where(f => prefixes.Any(p => Path.GetFileName(f).StartsWith(p, StringComparison.Ordinal)));
        return tests
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains("/obj/", StringComparison.Ordinal))
            .Concat(named)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The files of the dream reading the bus (spec 13) in src/, both test projects, deploy/ and the dream-bus fixture.</summary>
    private static List<string> PickupSourceFiles()
    {
        string[] named =
        [
            "src/Zyggy.Core/Bus/ArchiveMonths.cs", "src/Zyggy.Core/Bus/BusPickup.cs", "src/Zyggy.Core/Bus/PickupCandidate.cs", "src/Zyggy.Core/Bus/PickupResult.cs",
            "src/Zyggy.Core/Memory/PickupConfiguration.cs", "src/Zyggy.Core/Memory/PickupInbox.cs",
            "deploy/systemd/zyggy-node.service.d/pickup.conf.example", "tools/fake-claude/scenarios/dream-file-bus.jsonl",
            "tests/Zyggy.Integration/Infrastructure/PickupMemory.cs", "tests/Zyggy.Integration/Infrastructure/InProcessHub.cs",
        ];
        string[] prefixes = ["BusPickup", "PickupInbox", "PickupConfiguration", "BusListenerPickup", "BusRepositoryArchive", "NodeHostPickup", "StatusAfterPickup", "GetContextAfterPickup", "DreamBusInbox", "DigestBuilderPickup"];
        var tests = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => prefixes.Any(p => Path.GetFileName(f).StartsWith(p, StringComparison.Ordinal)));
        var fixture = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "tests", "Zyggy.Integration", "Fixtures", "dream-bus"), "*", SearchOption.AllDirectories);
        return tests.Concat(fixture)
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains("/obj/", StringComparison.Ordinal))
            .Concat(named)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The files of the context envelopes (spec 12) in src/ and both test projects.</summary>
    private static List<string> ContextSourceFiles()
    {
        string[] roots = ["src/Zyggy.Core/Bus", "src/Zyggy.Cli/Commands", "tests/Zyggy.Core.Tests/Bus", "tests/Zyggy.Core.Tests/Infrastructure", "tests/Zyggy.Integration/Cli"];
        return roots
            .SelectMany(r => Directory.EnumerateFiles(Path.Combine(RepoRoot(), r), "*.cs", SearchOption.TopDirectoryOnly))
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => Path.GetFileName(f) is var name && (name.StartsWith("Context", StringComparison.Ordinal) || name.StartsWith("HookInput", StringComparison.Ordinal) || name == "HookJson.cs"))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static List<string> CoreFilesContaining(string literal) =>
        SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(Path.Combine(RepoRoot(), f)).Contains(literal, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

    private static List<string> JobsAndPolicySourceFiles() =>
        SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/Jobs/", StringComparison.Ordinal) || f.StartsWith("src/Zyggy.Core/Policy/", StringComparison.Ordinal))
            .ToList();

    private static List<string> BusSourceFiles() =>
        SourceFiles()
            .Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/Bus/", StringComparison.Ordinal) || f.StartsWith("src/Zyggy.Core/Configuration/", StringComparison.Ordinal))
            .ToList();

    private static List<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();

    [GeneratedRegex(@"\bDefault(Tenant|User|Principal)\b")]
    private static partial Regex DefaultTenant();

    [GeneratedRegex(@"""[^""\s]*[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+\.[A-Za-z]{2,}[^""\s]*""")]
    private static partial Regex MailAddress();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+")]
    private static partial Regex AnyAddress();

    [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b")]
    private static partial Regex GuidLiteral();

    [GeneratedRegex(@"new (ProcessSpec|ProcessStartInfo)\(\s*""(claude|markitdown|ms-365-mcp-server|cmdkey)""")]
    private static partial Regex BareProgram();

    [GeneratedRegex(@"HttpMethod\.(Put|Post|Patch|Delete)\b")]
    private static partial Regex WriteMethod();

    [GeneratedRegex(@"\bModelContextProtocol\.")]
    private static partial Regex McpSdk();

    [GeneratedRegex(@"UseProxy\s*=\s*false")]
    private static partial Regex DisabledProxy();

    // Console members other than the two standard streams the Hub verb hands to the server.
    [GeneratedRegex(@"\bConsole\.(?!OpenStandardInput\b|OpenStandardOutput\b)")]
    private static partial Regex ConsoleOtherThanStandardStreams();

    // A static call on the file-system types (not a member access such as `entry.File.Name`).
    [GeneratedRegex(@"(?<![\w.])(?:File|Directory|Path)\.(?:Join|Combine|\w+)\b")]
    private static partial Regex FileSystemAccess();

    private static IEnumerable<string> HubFiles() =>
        SourceFiles().Select(f => Path.GetRelativePath(RepoRoot(), f).Replace('\\', '/'))
            .Where(f => f.StartsWith("src/Zyggy.Core/Hub/", StringComparison.Ordinal));

    [GeneratedRegex(@"^\s*//.*$", RegexOptions.Multiline)]
    private static partial Regex CommentLine();

    // A static field that is neither readonly nor const: `static Type name;` or `static Type name = …;` (methods have a `(`).
    [GeneratedRegex(@"^\s*(?:public|private|internal|protected)?\s*static\s+(?!readonly\b|const\b|class\b|partial\b|async\b)[^(=;{]*\s\w+\s*(?:=(?!>)|;)", RegexOptions.Multiline)]
    private static partial Regex StaticMutableField();
}
