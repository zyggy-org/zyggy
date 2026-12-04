using System.Globalization;

using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Policy;
using Zyggy.Core.Registry;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Tests.Configuration;

/// <summary>Spec 04 AC-30: the minimal node.json, its refusals and the path precedence.</summary>
public sealed class NodeConfigurationReaderTests : IDisposable
{
    private const string Minimal = """
        {
          "tenant": "acme",
          "machine": "home-laptop",
          "signWith": "acme/1",
          "bus": {
            "owner": "acme-org",
            "repo": "acme-bus",
            "branch": "main",
            "localPath": "{root}",
            "remote": "https://example.invalid/acme-org/acme-bus.git"
          },
          "poll": { "activeSeconds": 10, "idleSeconds": 60 },
          "secrets": { "root": null }
        }
        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zyggy-unit", Guid.NewGuid().ToString("N"));

    public NodeConfigurationReaderTests() => Directory.CreateDirectory(_dir);

    /// <summary>The scratch directory as written into the JSON (forward slashes).</summary>
    private string Root => _dir.Replace('\\', '/');

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Read_MinimalSpecFile_TypedConfiguration()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal);

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        NodeConfiguration cfg = result.Configuration!;
        cfg.Tenant.Should().Be(TenantId.Parse("acme"));
        cfg.Machine.Should().Be(MachineName.Parse("home-laptop"));
        cfg.SignWith.Should().Be(KeyId.Parse("acme/1"));
        cfg.Bus.Should().Be(new BusSettings("acme-org", "acme-bus", "main", Root, "https://example.invalid/acme-org/acme-bus.git"));
        cfg.Poll.Should().Be(new PollSettings(10, 60));
        cfg.Secrets.Root.Should().BeNull();
    }

    [Fact]
    public void Read_UnknownKeys_Ignored()
    {
        // Arrange: the keys later deliverables read (role/user -> 11, dlp -> 19); workHours is typed since 07, agentCore since 15
        string json = Minimal.Replace("\"tenant\": \"acme\",", "\"tenant\": \"acme\", \"role\": \"node\", \"user\": \"someone\", \"agentCore\": { \"pinnedSha\": \"0123\" }, \"dlp\": { \"enabled\": false }, \"claude\": { \"path\": \"claude\" },", StringComparison.Ordinal);

        // Act
        NodeConfigurationResult result = Read(json);

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
    }

    [Fact]
    public void Read_MissingFile_FileMissingWithPath()
    {
        // Act
        NodeConfigurationResult result = NodeConfigurationReader.Read(Path.Combine(_dir, "absent.json"));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.FileMissing);
        result.Detail.Should().Contain("absent.json");
    }

    [Fact]
    public void Read_InvalidJson_Malformed()
    {
        // Act
        NodeConfigurationResult result = Read("{ not json");

        // Assert
        result.Error.Should().Be(NodeConfigurationError.Malformed);
    }

    [Fact]
    public void Read_TenantMissing_MissingFieldTenant()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"tenant\": \"acme\",", string.Empty, StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.MissingField);
        result.Field.Should().Be("tenant");
        result.ToString().Should().Be("tenant: tenant missing");
    }

    [Fact]
    public void Read_TenantUppercase_InvalidFieldTenant()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"tenant\": \"acme\"", "\"tenant\": \"Acme\"", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("tenant");
    }

    [Fact]
    public void Read_SignWithOtherTenant_InvalidSignWithTenantDiffers()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"signWith\": \"acme/1\"", "\"signWith\": \"globex/1\"", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("signWith");
        result.Detail.Should().Be("tenant differs");
    }

    [Fact]
    public void Read_SignWithAbsent_NullSignWith()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"signWith\": \"acme/1\",", string.Empty, StringComparison.Ordinal));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.SignWith.Should().BeNull();
    }

    [Fact]
    public void Read_BranchAbsent_DefaultsMain()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"branch\": \"main\",", string.Empty, StringComparison.Ordinal));

        // Assert
        result.Configuration!.Bus.Branch.Should().Be("main");
    }

    [Fact]
    public void Read_PollAbsent_DefaultsTenSixty()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"poll\": { \"activeSeconds\": 10, \"idleSeconds\": 60 },", string.Empty, StringComparison.Ordinal));

        // Assert
        result.Configuration!.Poll.Should().Be(new PollSettings(10, 60));
        result.Configuration.Poll.ToPollOptions().ActiveInterval.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Read_PollZero_InvalidField()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"activeSeconds\": 10", "\"activeSeconds\": 0", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("poll.activeSeconds");
    }

    // Spec 13 AC-22: Central's 1 s poll is a plain positive integer; nothing new in node.json.
    [Fact]
    public void Read_PollActiveOne_Accepted()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"activeSeconds\": 10", "\"activeSeconds\": 1", StringComparison.Ordinal));

        // Assert
        result.Configuration!.Poll.ActiveSeconds.Should().Be(1);
        result.Configuration.Poll.ToPollOptions().ActiveInterval.Should().Be(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Read_PollActiveNegative_InvalidField()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"activeSeconds\": 10", "\"activeSeconds\": -1", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("poll.activeSeconds");
    }

    [Fact]
    public void Read_RelativeLocalPath_InvalidField()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("{root}", "relative/bus", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("bus.localPath");
    }

    [Theory]
    [InlineData("\"pat\": \"x\",", "pat")]
    [InlineData("\"token\": \"x\",", "token")]
    [InlineData("\"hmac\": \"x\",", "hmac")]
    [InlineData("\"secret\": \"x\",", "secret")]
    [InlineData("\"password\": \"x\",", "password")]
    [InlineData("\"Secrets\": { \"root\": null },", "Secrets")]
    public void Read_SecretLookingKeyTopLevel_Refused(string insert, string key)
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"tenant\": \"acme\",", "\"tenant\": \"acme\", " + insert, StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be(key);
        result.Detail.Should().Be("secrets never in node.json");
    }

    [Fact]
    public void Read_SecretLookingKeyNested_RefusedWithDottedPath()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"owner\": \"acme-org\",", "\"owner\": \"acme-org\", \"GitHubToken\": \"x\",", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("bus.GitHubToken");
    }

    [Theory]
    [InlineData("{ \"store\": \"os\" }", SecretStoreKind.Os, false)]
    [InlineData("{ \"store\": \"file\", \"root\": \"{root}\" }", SecretStoreKind.File, true)]
    [InlineData("{ \"root\": \"{root}\" }", SecretStoreKind.Os, true)]
    [InlineData("{ \"store\": \"file\" }", SecretStoreKind.File, false)]
    [InlineData(null, SecretStoreKind.Os, false)]
    public void Read_SecretsStore_Typed(string? section, SecretStoreKind store, bool rootSet)
    {
        // Arrange: spec 09 AC-4 — `os` is the default; `root` is the file layer's root and is kept whatever the store
        string json = section is null
            ? Minimal.Replace("\"secrets\": { \"root\": null }", "\"nodeDir\": null", StringComparison.Ordinal)
            : Minimal.Replace("\"secrets\": { \"root\": null }", "\"secrets\": " + section, StringComparison.Ordinal);

        // Act
        NodeConfigurationResult result = Read(json);

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Secrets.Store.Should().Be(store);
        result.Configuration.Secrets.Root.Should().Be(rootSet ? Root : null);
    }

    [Theory]
    [InlineData("vault")]
    [InlineData("credential-manager")]
    [InlineData("linux")]
    [InlineData("OS")]
    public void Read_SecretsStoreUnknownWord_InvalidFieldOneOfOsFile(string word)
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"secrets\": { \"root\": null }", "\"secrets\": { \"store\": \"" + word + "\" }", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("secrets.store");
        result.Detail.Should().Be("one of os, file");
    }

    [Fact]
    public void Read_SecretsStoreNotAString_InvalidFieldMustBeAString()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"secrets\": { \"root\": null }", "\"secrets\": { \"store\": 1 }", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("secrets.store");
        result.Detail.Should().Be("must be a string");
    }

    [Fact]
    public void Read_SecretsTokenKey_StillRefused()
    {
        // Act: the section names a store and a location, never a secret
        NodeConfigurationResult result = Read(Minimal.Replace("\"secrets\": { \"root\": null }", "\"secrets\": { \"store\": \"os\", \"token\": \"x\" }", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("secrets.token");
        result.Detail.Should().Be("secrets never in node.json");
    }

    [Fact]
    public void Read_SecretsRootSection_Allowed()
    {
        // Act: the documented section names a location, not a secret
        NodeConfigurationResult result = Read(Minimal.Replace("\"secrets\": { \"root\": null }", "\"secrets\": { \"root\": \"{root}\" }", StringComparison.Ordinal));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Secrets.Root.Should().Be(Root);
    }

    [Fact]
    public void ResolvePath_Precedence_OptionThenEnvThenDefault()
    {
        // Arrange
        var env = new Dictionary<string, string?> { ["ZYGGY_NODE_JSON"] = "/from/env/node.json", ["LOCALAPPDATA"] = "/local", ["HOME"] = "/home/u", ["XDG_CONFIG_HOME"] = "/xdg" };

        // Act
        string fromOption = NodeConfigurationReader.ResolvePath("/opt/node.json", env);
        string fromEnv = NodeConfigurationReader.ResolvePath(null, env);
        string fromDefault = NodeConfigurationReader.ResolvePath(null, new Dictionary<string, string?> { ["LOCALAPPDATA"] = "/local", ["HOME"] = "/home/u", ["XDG_CONFIG_HOME"] = "/xdg" });

        // Assert
        fromOption.Should().Be("/opt/node.json");
        fromEnv.Should().Be("/from/env/node.json");
        fromDefault.Should().Be(OperatingSystem.IsWindows() ? Path.Join("/local", "zyggy", "node.json") : Path.Join("/xdg", "zyggy", "node.json"));
    }

    [Fact]
    public void ResolvePath_Default_PerOs()
    {
        // Act: spec 04 Assumption A5 — ~/.config/zyggy/node.json on Linux (Central's directory), %LOCALAPPDATA%\zyggy\node.json on Windows
        string path = NodeConfigurationReader.ResolvePath(null, new Dictionary<string, string?> { ["LOCALAPPDATA"] = "/local", ["HOME"] = "/home/u" });

        // Assert
        path.Should().Be(OperatingSystem.IsWindows() ? Path.Join("/local", "zyggy", "node.json") : Path.Join("/home/u", ".config", "zyggy", "node.json"));
    }

    private const string ClaudeSection = """
        "claude": { "path": "/opt/claude/claude", "maxTurns": 40, "defaultTimeoutMinutes": 15, "defaultAllowedTools": ["Read", "Edit"], "maxBudgetUsd": 5 },
        """;

    [Fact]
    public void Read_ClaudeSection_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(ClaudeSection));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        ClaudeSettings claude = result.Configuration!.Claude;
        claude.Path.Should().Be("/opt/claude/claude");
        claude.MaxTurns.Should().Be(40);
        claude.DefaultTimeoutMinutes.Should().Be(15);
        claude.DefaultAllowedTools.Should().Equal("Read", "Edit");
        claude.EffectiveAllowedTools.Should().Equal("Read", "Edit");
        claude.MaxBudgetUsd.Should().Be(5m);
    }

    [Fact]
    public void Read_ClaudeAbsent_Defaults()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal);

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        NodeConfiguration cfg = result.Configuration!;
        cfg.Claude.MaxTurns.Should().Be(60);
        cfg.Claude.DefaultTimeoutMinutes.Should().Be(30);
        cfg.Claude.EffectiveAllowedTools.Should().Equal("Read", "Grep", "Glob");
        cfg.Claude.MaxBudgetUsd.Should().BeNull();
        cfg.Claude.Path.Should().BeNull();
        cfg.DevRoots.Should().BeEmpty();
        cfg.NodeDir.Should().BeNull();
    }

    [Theory]
    [InlineData("\"claude\": { \"maxTurns\": 0 },", "claude.maxTurns")]
    [InlineData("\"claude\": { \"defaultTimeoutMinutes\": 0 },", "claude.defaultTimeoutMinutes")]
    [InlineData("\"claude\": { \"maxBudgetUsd\": -1 },", "claude.maxBudgetUsd")]
    [InlineData("\"claude\": { \"maxBudgetUsd\": \"5\" },", "claude.maxBudgetUsd")]
    [InlineData("\"claude\": { \"defaultAllowedTools\": \"Read\" },", "claude.defaultAllowedTools")]
    [InlineData("\"claude\": { \"defaultAllowedTools\": [\"Read\", \"\"] },", "claude.defaultAllowedTools")]
    [InlineData("\"claude\": { \"path\": \"\" },", "claude.path")]
    [InlineData("\"claude\": \"x\",", "claude")]
    [InlineData("\"devRoots\": \"/src\",", "devRoots")]
    public void Read_ClaudeInvalid_InvalidFieldNamesKey(string insert, string field)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be(field);
    }

    // Spec 50 AC-3 (Q3): the optional node-side allow-list of job models; absent means any id that passed the shape rule.
    [Theory]
    [InlineData("\"claude\": { \"models\": [\"claude-opus-5-5\", \"claude-fable-5-2[1m]\"] },", "claude-opus-5-5 claude-fable-5-2[1m]")]
    [InlineData("\"claude\": { \"models\": null },", null)]
    [InlineData("\"claude\": { \"maxTurns\": 40 },", null)]
    public void Read_ClaudeModels_TypedOrNullWhenAbsent(string insert, string? expected)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        new { result.IsOk, result.Configuration?.Claude.Models }.Should().BeEquivalentTo(new { IsOk = true, Models = expected?.Split(' ') });
    }

    // Spec 50: an entry an envelope could never carry (alias, wrong shape), or an empty list, is refused naming the key — never ignored.
    [Theory]
    [InlineData("\"claude\": { \"models\": \"claude-opus-5-5\" },")]
    [InlineData("\"claude\": { \"models\": [] },")]
    [InlineData("\"claude\": { \"models\": [\"opus\"] },")]
    [InlineData("\"claude\": { \"models\": [\"Claude-Opus-5-5\"] },")]
    [InlineData("\"claude\": { \"models\": [5] },")]
    public void Read_ClaudeModelsInvalid_InvalidFieldClaudeModels(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        new { result.Error, result.Field }.Should().BeEquivalentTo(new { Error = (NodeConfigurationError?)NodeConfigurationError.InvalidField, Field = "claude.models" });
    }

    [Fact]
    public void Read_MaxBudgetUsdNull_Null()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"claude\": { \"maxBudgetUsd\": null },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Claude.MaxBudgetUsd.Should().BeNull();
    }

    [Fact]
    public void Read_DevRoots_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"devRoots\": [\"{root}/src\", \"{root}/work\"],"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.DevRoots.Should().Equal(Root + "/src", Root + "/work");
    }

    [Fact]
    public void Read_DevRootsRelativeEntry_InvalidField()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"devRoots\": [\"{root}/src\", \"relative/work\"],"));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("devRoots[1]");
        result.Detail.Should().Be("must be an absolute path");
    }

    [Fact]
    public void Read_NodeDir_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"nodeDir\": \"{root}/node\","));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.NodeDir.Should().Be(Root + "/node");
    }

    [Fact]
    public void Read_NodeDirRelative_InvalidField()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"nodeDir\": \"node\","));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("nodeDir");
    }

    [Fact]
    public void Read_Section10Example_WorkHoursConcurrencySafetyFetchAndLogTyped()
    {
        // Arrange: spec 07 AC-1 — the §10 example's service keys
        string json = WithTopLevel(Section10Keys).Replace("\"poll\": { \"activeSeconds\": 10, \"idleSeconds\": 60 }", "\"poll\": { \"activeSeconds\": 10, \"idleSeconds\": 60, \"safetyFetchMinutes\": 15 }", StringComparison.Ordinal);

        // Act
        NodeConfigurationResult result = Read(json);

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        NodeConfiguration cfg = result.Configuration!;
        cfg.WorkHours.Should().BeEquivalentTo(new WorkHoursSettings("Europe/Brussels", ["Mon", "Tue", "Wed", "Thu", "Fri"], "08:00", "19:00"));
        cfg.MaxConcurrentJobs.Should().Be(2);
        cfg.Poll.SafetyFetchMinutes.Should().Be(15);
        cfg.Log.Level.Should().Be("Information");
    }

    [Fact]
    public void Read_NewKeysAbsent_Defaults()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal);

        // Assert: spec 07 — absent workHours = always inside; 2 jobs; 15 min; Information
        result.IsOk.Should().BeTrue(result.ToString());
        NodeConfiguration cfg = result.Configuration!;
        cfg.WorkHours.Should().BeNull();
        cfg.MaxConcurrentJobs.Should().Be(2);
        cfg.Poll.SafetyFetchMinutes.Should().Be(15);
        cfg.Log.Should().Be(new LogSettings());
    }

    [Theory]
    [InlineData("\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [\"Mon\"], \"from\": \"19:00\", \"to\": \"08:00\" },", "workHours.to")]
    [InlineData("\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [\"Mon\"], \"from\": \"08:00\", \"to\": \"08:00\" },", "workHours.to")]
    [InlineData("\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [\"Monday\"], \"from\": \"08:00\", \"to\": \"19:00\" },", "workHours.days[0]")]
    [InlineData("\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [], \"from\": \"08:00\", \"to\": \"19:00\" },", "workHours.days")]
    [InlineData("\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [\"Mon\", \"Mon\"], \"from\": \"08:00\", \"to\": \"19:00\" },", "workHours.days")]
    [InlineData("\"workHours\": { \"timezone\": \"Mars/Olympus\", \"days\": [\"Mon\"], \"from\": \"08:00\", \"to\": \"19:00\" },", "workHours.timezone")]
    [InlineData("\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [\"Mon\"], \"from\": \"8:00\", \"to\": \"19:00\" },", "workHours.from")]
    [InlineData("\"workHours\": 5,", "workHours")]
    [InlineData("\"maxConcurrentJobs\": 0,", "maxConcurrentJobs")]
    [InlineData("\"log\": { \"level\": \"chatty\" },", "log.level")]
    [InlineData("\"log\": \"Debug\",", "log")]
    public void Read_NewKeysInvalid_InvalidFieldNamesKey(string insert, string field)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be(field);
    }

    [Fact]
    public void Read_WorkHoursTimezoneMissing_MissingFieldNamesKey()
    {
        // Act: present section, required part absent — the 04 rule for required keys
        NodeConfigurationResult result = Read(WithTopLevel("\"workHours\": { \"days\": [\"Mon\"], \"from\": \"08:00\", \"to\": \"19:00\" },"));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.MissingField);
        result.Field.Should().Be("workHours.timezone");
    }

    [Fact]
    public void Read_SafetyFetchMinutesZero_InvalidField()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal.Replace("\"idleSeconds\": 60", "\"idleSeconds\": 60, \"safetyFetchMinutes\": 0", StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("poll.safetyFetchMinutes");
    }

    [Fact]
    public void Read_WorkHoursOvernight_Refused()
    {
        // Act: no overnight windows in v1
        NodeConfigurationResult result = Read(WithTopLevel("\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [\"Mon\"], \"from\": \"22:00\", \"to\": \"06:00\" },"));

        // Assert
        result.Field.Should().Be("workHours.to");
        result.Detail.Should().Be("to must be after from");
    }

    [Fact]
    public void Read_TenantStillRequired_NoDefault()
    {
        // Act: the new keys present, the tenant absent
        NodeConfigurationResult result = Read(WithTopLevel(Section10Keys).Replace("\"tenant\": \"acme\",", string.Empty, StringComparison.Ordinal));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.MissingField);
        result.Field.Should().Be("tenant");
    }

    [Fact]
    public void Read_SignWithAbsent_StillOkForTheReader()
    {
        // Act: the host refuses a missing signWith (spec 07); the reader keeps it optional for `reach`
        NodeConfigurationResult result = Read(WithTopLevel(Section10Keys).Replace("\"signWith\": \"acme/1\",", string.Empty, StringComparison.Ordinal));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.SignWith.Should().BeNull();
    }

    // Spec 41 W41-15 / plan 41 A5: the laptop's `archive` object.
    [Fact]
    public void Read_ArchiveAbsent_Defaults()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal);

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Archive.ItemMaxBytes.Should().Be(10_485_760);
        result.Configuration.Archive.OneDriveFolder.Should().BeNull();
    }

    [Fact]
    public void Read_ArchiveSet_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"archive\": { \"itemMaxBytes\": 26214400, \"oneDriveFolder\": \"{root}/OneDrive - Example/Zyggy/archive\" },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Archive.ItemMaxBytes.Should().Be(ArchiveSettings.ItemCeiling);
        result.Configuration.Archive.OneDriveFolder.Should().Be(Root + "/OneDrive - Example/Zyggy/archive");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("26214401")]
    [InlineData("\"10\"")]
    [InlineData("1.5")]
    public void Read_ArchiveItemMaxBytesOutOfRange_RefusedNamesKey(string value)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"archive\": { \"itemMaxBytes\": " + value + " },"));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be("archive.itemMaxBytes");
        result.ToString().Should().Be("archive.itemMaxBytes: must be an integer from 1 to 26214400");
    }

    [Fact]
    public void Read_OneDriveFolderRelative_RefusedNamesKey()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"archive\": { \"oneDriveFolder\": \"OneDrive/Zyggy/archive\" },"));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.ToString().Should().Be("archive.oneDriveFolder: must be an absolute path");
    }

    [Fact]
    public void Read_OneDriveFolderNull_EqualsAbsent()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"archive\": { \"oneDriveFolder\": null },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Archive.Should().Be(new ArchiveSettings());
    }

    [Fact]
    public void Read_ArchiveNotAnObject_RefusedNamesKey()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"archive\": 5,"));

        // Assert
        result.ToString().Should().Be("archive: must be an object");
    }

    // Spec 14 A14-5 / plan 14 A6: the `discovery` object.
    [Fact]
    public void Read_DiscoveryAbsent_Defaults()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal);

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Discovery.Should().Be(new DiscoverySettings(60, 6, DiscoveryDetail.Full));
    }

    [Fact]
    public void Read_DiscoverySection10Example_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"intervalMinutes\": 60, \"lastSeenHours\": 6, \"detail\": \"full\" },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Discovery.Should().Be(new DiscoverySettings(60, 6, DiscoveryDetail.Full));
    }

    [Fact]
    public void Read_DiscoveryNames_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"intervalMinutes\": 15, \"lastSeenHours\": 24, \"detail\": \"names\" },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Discovery.Should().Be(new DiscoverySettings(15, 24, DiscoveryDetail.Names));
    }

    // Spec 45 AC-3: `discovery.depth` defaults to 2.
    [Fact]
    public void Read_DiscoveryDepthAbsent_Two()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"detail\": \"full\" },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Discovery.Depth.Should().Be(2);
    }

    // Spec 45 AC-3: `discovery.depth` in range is taken as given.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public void Read_DiscoveryDepthInRange_Typed(int depth)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(string.Create(CultureInfo.InvariantCulture, $"\"discovery\": {{ \"depth\": {depth} }},")));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Discovery.Depth.Should().Be(depth);
    }

    // Spec 45 AC-3: 0, 7, a string and a fraction are refused with the key named.
    [Theory]
    [InlineData("0")]
    [InlineData("7")]
    [InlineData("\"2\"")]
    [InlineData("1.5")]
    public void Read_DiscoveryDepthInvalid_FieldNamed(string value)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"depth\": " + value + " },"));

        // Assert
        result.ToString().Should().Be("discovery.depth: must be an integer from 1 to 6");
    }

    // Spec 45 AC-10: no `discovery.exclude` → no extra folders excluded.
    [Theory]
    [InlineData("\"discovery\": { },")]
    [InlineData("\"discovery\": { \"exclude\": null },")]
    public void Read_DiscoveryExcludeAbsent_Empty(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        result.Configuration!.Discovery.Exclude.Should().BeEmpty();
    }

    // Spec 45 AC-10: a list of folder-name globs is taken as given.
    [Fact]
    public void Read_DiscoveryExcludeList_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"exclude\": [\"archive*\", \"tmp?\"] },"));

        // Assert
        result.Configuration!.Discovery.Exclude.Should().Equal("archive*", "tmp?");
    }

    // Spec 45 AC-10: not an array, or an empty or non-string entry, is refused with the key named.
    [Theory]
    [InlineData("\"archive*\"")]
    [InlineData("{ }")]
    [InlineData("[\"\"]")]
    [InlineData("[1]")]
    [InlineData("[\"ok\", null]")]
    public void Read_DiscoveryExcludeInvalid_FieldNamed(string value)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"exclude\": " + value + " },"));

        // Assert
        result.ToString().Should().Be("discovery.exclude: must be an array of non-empty strings");
    }

    // Spec 45 AC-15: no `discovery.naming` → leaf.
    [Theory]
    [InlineData("\"discovery\": { },")]
    [InlineData("\"discovery\": { \"naming\": null },")]
    [InlineData("\"discovery\": { \"naming\": \"leaf\" },")]
    public void Read_DiscoveryNamingAbsentOrLeaf_Leaf(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        result.Configuration!.Discovery.Naming.Should().Be(DiscoveryNaming.Leaf);
    }

    // Spec 45 AC-15: `path` is taken.
    [Fact]
    public void Read_DiscoveryNamingPath_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"naming\": \"path\" },"));

        // Assert
        result.Configuration!.Discovery.Naming.Should().Be(DiscoveryNaming.Path);
    }

    // Spec 45 AC-15: anything else is refused with the key named.
    [Theory]
    [InlineData("\"full\"")]
    [InlineData("\"\"")]
    [InlineData("\"Path\"")]
    [InlineData("1")]
    public void Read_DiscoveryNamingInvalid_FieldNamed(string value)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": { \"naming\": " + value + " },"));

        // Assert
        result.ToString().Should().Be("discovery.naming: must be leaf or path");
    }

    [Theory]
    [InlineData("5", "discovery", "discovery: must be an object")]
    [InlineData("{ \"intervalMinutes\": 0 }", "discovery.intervalMinutes", "discovery.intervalMinutes: must be an integer from 1 to 1440")]
    [InlineData("{ \"intervalMinutes\": 1441 }", "discovery.intervalMinutes", "discovery.intervalMinutes: must be an integer from 1 to 1440")]
    [InlineData("{ \"lastSeenHours\": 0 }", "discovery.lastSeenHours", "discovery.lastSeenHours: must be an integer from 1 to 168")]
    [InlineData("{ \"lastSeenHours\": 169 }", "discovery.lastSeenHours", "discovery.lastSeenHours: must be an integer from 1 to 168")]
    [InlineData("{ \"detail\": \"all\" }", "discovery.detail", "discovery.detail: must be full or names")]
    public void Read_DiscoveryInvalid_FieldNamed(string section, string field, string message)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"discovery\": " + section + ","));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be(field);
        result.ToString().Should().Be(message);
    }

    // Spec 17 AC-15: `sweep.intervalMinutes`, read only on Central.
    [Theory]
    [InlineData("")]
    [InlineData("\"sweep\": null,")]
    [InlineData("\"sweep\": { },")]
    public void Read_CentralSweepAbsent_SixtyMinutes(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel(insert)));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Sweep.Should().Be(new SweepSettings(60));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1440)]
    public void Read_CentralSweepIntervalInRange_Typed(int minutes)
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel(string.Create(CultureInfo.InvariantCulture, $"\"sweep\": {{ \"intervalMinutes\": {minutes} }},"))));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Sweep.Should().Be(new SweepSettings(minutes));
    }

    [Theory]
    [InlineData("5", "sweep", "sweep: must be an object")]
    [InlineData("{ \"intervalMinutes\": 0 }", "sweep.intervalMinutes", "sweep.intervalMinutes: must be an integer from 1 to 1440")]
    [InlineData("{ \"intervalMinutes\": 1441 }", "sweep.intervalMinutes", "sweep.intervalMinutes: must be an integer from 1 to 1440")]
    [InlineData("{ \"intervalMinutes\": \"60\" }", "sweep.intervalMinutes", "sweep.intervalMinutes: must be an integer from 1 to 1440")]
    public void Read_CentralSweepInvalid_FieldNamed(string section, string field, string message)
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel("\"sweep\": " + section + ",")));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be(field);
        result.ToString().Should().Be(message);
    }

    [Fact]
    public void Read_LaptopSweepInvalid_IgnoredWithDefaults()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"sweep\": { \"intervalMinutes\": 0 },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Sweep.Should().Be(new SweepSettings(60));
    }

    // Spec 46 AC-15: `reminders.enabled` and `reminders.dayNotifyAt`, read only on Central.
    [Fact]
    public void Read_CentralRemindersSet_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel("\"reminders\": { \"enabled\": true, \"dayNotifyAt\": \"07:30\" },")));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Reminders.Should().Be(new ReminderSettings { Enabled = true, DayNotifyAt = new TimeOnly(7, 30) });
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"reminders\": null,")]
    [InlineData("\"reminders\": { },")]
    [InlineData("\"reminders\": { \"enabled\": null, \"dayNotifyAt\": null },")]
    public void Read_CentralRemindersAbsent_OffAtEight(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel(insert)));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Reminders.Should().Be(new ReminderSettings { Enabled = false, DayNotifyAt = new TimeOnly(8, 0) });
    }

    [Theory]
    [InlineData("5", "reminders", "reminders: must be an object")]
    [InlineData("{ \"enabled\": \"true\" }", "reminders.enabled", "reminders.enabled: must be true or false")]
    [InlineData("{ \"dayNotifyAt\": \"8:00\" }", "reminders.dayNotifyAt", "reminders.dayNotifyAt: must be a local time HH:MM")]
    [InlineData("{ \"dayNotifyAt\": \"24:00\" }", "reminders.dayNotifyAt", "reminders.dayNotifyAt: must be a local time HH:MM")]
    [InlineData("{ \"dayNotifyAt\": 8 }", "reminders.dayNotifyAt", "reminders.dayNotifyAt: must be a local time HH:MM")]
    public void Read_CentralRemindersInvalid_FieldNamed(string section, string field, string message)
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel("\"reminders\": " + section + ",")));

        // Assert
        new { result.Error, result.Field, Text = result.ToString() }
            .Should().BeEquivalentTo(new { Error = (NodeConfigurationError?)NodeConfigurationError.InvalidField, Field = field, Text = message });
    }

    [Fact]
    public void Read_LaptopReminders_IgnoredWithDefaults()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"reminders\": { \"enabled\": true, \"dayNotifyAt\": 5 },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Reminders.Should().Be(new ReminderSettings());
    }

    // Spec 46 AC-16: the `followups` section, read only on Central.
    [Fact]
    public void Read_CentralFollowUpsSet_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel(
            "\"followups\": { \"enabled\": true, \"locateWindowMinutes\": 60, \"bounceWindowHours\": 1, \"maxReplyDays\": 365 },")));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.FollowUps.Should().Be(new FollowUpSettings { Enabled = true, LocateWindowMinutes = 60, BounceWindowHours = 1, MaxReplyDays = 365 });
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"followups\": null,")]
    [InlineData("\"followups\": { \"enabled\": null },")]
    public void Read_CentralFollowUpsAbsent_OffWithDefaultWindows(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel(insert)));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.FollowUps.Should().Be(new FollowUpSettings { Enabled = false, LocateWindowMinutes = 10, BounceWindowHours = 48, MaxReplyDays = 60 });
    }

    [Theory]
    [InlineData("[]", "followups", "followups: must be an object")]
    [InlineData("{ \"enabled\": 1 }", "followups.enabled", "followups.enabled: must be true or false")]
    [InlineData("{ \"locateWindowMinutes\": 0 }", "followups.locateWindowMinutes", "followups.locateWindowMinutes: must be an integer from 1 to 60")]
    [InlineData("{ \"locateWindowMinutes\": 61 }", "followups.locateWindowMinutes", "followups.locateWindowMinutes: must be an integer from 1 to 60")]
    [InlineData("{ \"bounceWindowHours\": 169 }", "followups.bounceWindowHours", "followups.bounceWindowHours: must be an integer from 1 to 168")]
    [InlineData("{ \"maxReplyDays\": 366 }", "followups.maxReplyDays", "followups.maxReplyDays: must be an integer from 1 to 365")]
    public void Read_CentralFollowUpsInvalid_FieldNamed(string section, string field, string message)
    {
        // Act
        NodeConfigurationResult result = Read(AsCentral(WithTopLevel("\"followups\": " + section + ",")));

        // Assert
        new { result.Error, result.Field, Text = result.ToString() }
            .Should().BeEquivalentTo(new { Error = (NodeConfigurationError?)NodeConfigurationError.InvalidField, Field = field, Text = message });
    }

    [Fact]
    public void Read_LaptopFollowUps_IgnoredWithDefaults()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"followups\": { \"enabled\": true, \"locateWindowMinutes\": 0 },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.FollowUps.Should().Be(new FollowUpSettings());
    }

    // Spec 15 AC-12: `agentCore.path`, the zyggy-core checkout whose commit /health reports.
    [Theory]
    [InlineData("")]
    [InlineData("\"agentCore\": null,")]
    [InlineData("\"agentCore\": { },")]
    [InlineData("\"agentCore\": { \"path\": null },")]
    public void Read_AgentCorePathAbsent_Null(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.AgentCore.Should().Be(new AgentCoreSettings(null));
    }

    [Fact]
    public void Read_AgentCorePath_Typed()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"agentCore\": { \"path\": \"{root}/zyggy-core\" },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.AgentCore.Path.Should().Be(_dir.Replace('\\', '/') + "/zyggy-core");
    }

    [Theory]
    [InlineData("5", "agentCore", "agentCore: must be an object")]
    [InlineData("{ \"path\": 5 }", "agentCore.path", "agentCore.path: must be a string")]
    [InlineData("{ \"path\": \"\" }", "agentCore.path", "agentCore.path: must be an absolute path")]
    [InlineData("{ \"path\": \"agents/zyggy-core\" }", "agentCore.path", "agentCore.path: must be an absolute path")]
    public void Read_AgentCoreInvalid_FieldNamed(string section, string field, string message)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel("\"agentCore\": " + section + ","));

        // Assert
        result.Error.Should().Be(NodeConfigurationError.InvalidField);
        result.Field.Should().Be(field);
        result.ToString().Should().Be(message);
    }

    // AC-4 (spec 59 slice 2): node.json commands is the allow-list; argv as written, timeoutMinutes optional.
    [Fact]
    public void Read_Commands_ArgvAndTimeoutAsWritten()
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(
            "\"commands\": { \"run-tests\": { \"argv\": [\"dotnet\", \"test\", \"--no-build\"], \"timeoutMinutes\": 20 }, \"status\": { \"argv\": [\"git\", \"status\"] } },"));

        // Assert
        result.IsOk.Should().BeTrue(result.ToString());
        result.Configuration!.Commands.Should().BeEquivalentTo(new Dictionary<string, NodeCommand>
        {
            ["run-tests"] = new(["dotnet", "test", "--no-build"], 20),
            ["status"] = new(["git", "status"]),
        });
    }

    [Fact]
    public void Read_CommandsAbsent_EmptyAllowList()
    {
        // Act
        NodeConfigurationResult result = Read(Minimal);

        // Assert
        result.Configuration!.Commands.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\"commands\": [\"x\"],", "commands")]
    [InlineData("\"commands\": { \"Run\": { \"argv\": [\"dotnet\"] } },", "commands.Run")]
    [InlineData("\"commands\": { \"t\": [\"git\", \"status\"] },", "commands.t")]
    [InlineData("\"commands\": { \"t\": { \"argv\": [] } },", "commands.t")]
    [InlineData("\"commands\": { \"t\": { \"argv\": [\"dotnet\", 3] } },", "commands.t")]
    [InlineData("\"commands\": { \"t\": { \"argv\": [\"tools/run.sh\"] } },", "commands.t")]
    [InlineData("\"commands\": { \"t\": { \"timeoutMinutes\": 5 } },", "commands.t.argv")]
    [InlineData("\"commands\": { \"t\": { \"argv\": [\"dotnet\"], \"timeoutMinutes\": 31 } },", "commands.t.timeoutMinutes")]
    [InlineData("\"commands\": { \"t\": { \"argv\": [\"dotnet\"], \"timeoutMinutes\": 0 } },", "commands.t.timeoutMinutes")]
    public void Read_CommandsInvalid_RefusedNamesKey(string insert, string field)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        new { result.Error, result.Field }.Should().BeEquivalentTo(new { Error = NodeConfigurationError.InvalidField, Field = field }, result.ToString());
    }

    // The policy a node runs with carries the same allow-list.
    [Fact]
    public async Task PolicySource_Commands_PassedToNodePolicy()
    {
        // Arrange
        NodeConfiguration configuration = Read(WithTopLevel("\"commands\": { \"status\": { \"argv\": [\"git\", \"status\"] } },")).Configuration!;

        // Act
        NodePolicy policy = await new NodeJsonPolicySource(configuration).GetAsync(TestContext.Current.CancellationToken);

        // Assert
        policy.Commands.Keys.Should().Equal("status");
    }

    // Spec 59 configuration: jobs.fetchMaxBytes as written; absent or null is 1,048,576.
    [Theory]
    [InlineData("", 1_048_576)]
    [InlineData("\"jobs\": null,", 1_048_576)]
    [InlineData("\"jobs\": { },", 1_048_576)]
    [InlineData("\"jobs\": { \"fetchMaxBytes\": null },", 1_048_576)]
    [InlineData("\"jobs\": { \"fetchMaxBytes\": 2048 },", 2048)]
    public void Read_JobsFetchMaxBytes_AsWrittenOrDefault(string insert, int expected)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        result.Configuration!.FetchMaxBytes.Should().Be(expected, result.ToString());
    }

    [Theory]
    [InlineData("\"jobs\": 5,", "jobs")]
    [InlineData("\"jobs\": { \"fetchMaxBytes\": 0 },", "jobs.fetchMaxBytes")]
    [InlineData("\"jobs\": { \"fetchMaxBytes\": -1 },", "jobs.fetchMaxBytes")]
    [InlineData("\"jobs\": { \"fetchMaxBytes\": \"1MB\" },", "jobs.fetchMaxBytes")]
    [InlineData("\"jobs\": { \"fetchMaxBytes\": 1.5 },", "jobs.fetchMaxBytes")]
    public void Read_JobsInvalid_RefusedNamesKey(string insert, string field)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        new { result.Error, result.Field }.Should().BeEquivalentTo(new { Error = NodeConfigurationError.InvalidField, Field = field }, result.ToString());
    }

    // Spec 62 AC-15: the sender's jobs.attachMaxBytes as written, from 1 to 25 MB; absent or null is 1,048,576.
    [Theory]
    [InlineData("", 1_048_576)]
    [InlineData("\"jobs\": { \"fetchMaxBytes\": 2048 },", 1_048_576)]
    [InlineData("\"jobs\": { \"attachMaxBytes\": null },", 1_048_576)]
    [InlineData("\"jobs\": { \"attachMaxBytes\": 1 },", 1)]
    [InlineData("\"jobs\": { \"attachMaxBytes\": 26214400 },", 26_214_400)]
    public void Read_JobsAttachMaxBytes_AsWrittenOrDefault(string insert, int expected)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        result.Configuration!.AttachMaxBytes.Should().Be(expected, result.ToString());
    }

    // Spec 62 AC-15: a cap outside 1 – 26,214,400 refuses the file, naming the key.
    [Theory]
    [InlineData("\"jobs\": { \"attachMaxBytes\": 0 },")]
    [InlineData("\"jobs\": { \"attachMaxBytes\": 26214401 },")]
    [InlineData("\"jobs\": { \"attachMaxBytes\": \"1MB\" },")]
    [InlineData("\"jobs\": { \"attachMaxBytes\": 1.5 },")]
    public void Read_JobsAttachMaxBytesOutOfRange_RefusedNamesKey(string insert)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        new { result.Error, result.Field }.Should().BeEquivalentTo(new { Error = NodeConfigurationError.InvalidField, Field = "jobs.attachMaxBytes" }, result.ToString());
    }

    // The policy a node runs with carries the configured fetch size limit.
    [Fact]
    public async Task PolicySource_FetchMaxBytes_PassedToNodePolicy()
    {
        // Arrange
        NodeConfiguration configuration = Read(WithTopLevel("\"jobs\": { \"fetchMaxBytes\": 4096 },")).Configuration!;

        // Act
        NodePolicy policy = await new NodeJsonPolicySource(configuration).GetAsync(TestContext.Current.CancellationToken);

        // Assert
        policy.FetchMaxBytes.Should().Be(4096);
    }

    // Spec 62 AC-19: the target's projects.cloneFrom as written, through the policy the job runner reads; absent, null or a section
    // without the key is the empty list, which refuses every project_add.
    [Theory]
    [InlineData("", new string[0])]
    [InlineData("\"projects\": null,", new string[0])]
    [InlineData("\"projects\": { },", new string[0])]
    [InlineData("\"projects\": { \"cloneFrom\": [\"https://github.com/alice/\", \"git@github.com:alice/\"] },", new[] { "https://github.com/alice/", "git@github.com:alice/" })]
    public async Task PolicySource_ProjectsCloneFrom_AsWrittenOrEmpty(string insert, string[] expected)
    {
        // Arrange
        NodeConfiguration configuration = Read(WithTopLevel(insert)).Configuration!;

        // Act
        NodePolicy policy = await new NodeJsonPolicySource(configuration).GetAsync(TestContext.Current.CancellationToken);

        // Assert
        policy.CloneFrom.Should().Equal(expected);
    }

    // Spec 62 AC-19: a projects section that is not an object, or a cloneFrom that is not a list of non-blank texts, refuses the file,
    // naming the key.
    [Theory]
    [InlineData("\"projects\": [],", "projects")]
    [InlineData("\"projects\": { \"cloneFrom\": \"https://github.com/alice/\" },", "projects.cloneFrom")]
    [InlineData("\"projects\": { \"cloneFrom\": [\"\"] },", "projects.cloneFrom")]
    [InlineData("\"projects\": { \"cloneFrom\": [1] },", "projects.cloneFrom")]
    public void Read_ProjectsCloneFromNotTextList_RefusedNamesKey(string insert, string field)
    {
        // Act
        NodeConfigurationResult result = Read(WithTopLevel(insert));

        // Assert
        new { result.Error, result.Field }.Should().BeEquivalentTo(new { Error = NodeConfigurationError.InvalidField, Field = field }, result.ToString());
    }

    private const string Section10Keys = "\"workHours\": { \"timezone\": \"Europe/Brussels\", \"days\": [\"Mon\",\"Tue\",\"Wed\",\"Thu\",\"Fri\"], \"from\": \"08:00\", \"to\": \"19:00\" }, \"maxConcurrentJobs\": 2, \"log\": { \"level\": \"Information\" },";

    private static string AsCentral(string json) =>
        json.Replace("\"machine\": \"home-laptop\"", "\"machine\": \"central\"", StringComparison.Ordinal);

    private static string WithTopLevel(string insert) =>
        Minimal.Replace("\"tenant\": \"acme\",", "\"tenant\": \"acme\", " + insert, StringComparison.Ordinal);

    private NodeConfigurationResult Read(string json)
    {
        string path = Path.Combine(_dir, "node.json");
        File.WriteAllText(path, json.Replace("{root}", _dir.Replace('\\', '/'), StringComparison.Ordinal));
        return NodeConfigurationReader.Read(path);
    }
}
