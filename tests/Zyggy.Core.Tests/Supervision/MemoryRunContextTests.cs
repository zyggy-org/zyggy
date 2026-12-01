using Zyggy.Core.Envelope;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Tests.Supervision;

// Spec 48 AC-25: the user-level Claude folder stops a memory run in the three cases of Q12, fail-closed on the shape it reads; the run
// starts in an empty folder of its own that is removed afterwards.
public sealed class MemoryRunContextTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zyggy-memctx", Guid.NewGuid().ToString("N"));

    public MemoryRunContextTests() => Directory.CreateDirectory(Claude);

    private string Claude => Path.Combine(_root, "claude");

    private string NodeDir => Path.Combine(_root, "node");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("CLAUDE.md", "anything\n")]
    [InlineData("settings.json", """{ "hooks": { "SessionStart": [] } }""")]
    [InlineData("settings.json", """{ "enabledPlugins": { "superpowers@market": true } }""")]
    [InlineData("settings.json", """{ "hooks": [] }""")]
    [InlineData("settings.json", """{ "enabledPlugins": { "superpowers@market": "yes" } }""")]
    [InlineData("settings.json", """[ 1 ]""")]
    [InlineData("settings.json", "not json")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2, "plugins": { "a@m": [ { "scope": "user" } ] } }""")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2, "plugins": { "a@m": [ { "scope": "managed" } ] } }""")]
    [InlineData("plugins/installed_plugins.json", "not json")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 3, "plugins": {} }""")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2, "plugins": { "a@m": [ { "projectPath": "x" } ] } }""")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2, "plugins": { "a@m": [ { "scope": 1 } ] } }""")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2, "plugins": { "a@m": [ "project" ] } }""")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2, "plugins": { "a@m": { "scope": "project" } } }""")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2 }""")]
    [InlineData("plugins/installed_plugins.json", """{ "version": 2, "plugins": [] }""")]
    [InlineData("plugins/installed_plugins.json", """[ 2 ]""")]
    public void IsIsolated_OneFileNotIsolated_False(string file, string content)
    {
        // Arrange
        Write(file, content);

        // Act
        bool isolated = MemoryRunContext.IsIsolated(Claude);

        // Assert
        isolated.Should().BeFalse(file + ": " + content);
    }

    [Fact]
    public void IsIsolated_ProjectAndLocalInstallsOnly_SettingsWithoutHooksOrEnabledPlugins_True()
    {
        // Arrange: the shape Central has for playwright and document-skills, with their files under plugins/
        Write("settings.json", """{ "hooks": {}, "enabledPlugins": { "playwright@m": false }, "env": { "A": "b" } }""");
        Write("plugins/cache/playwright/plugin.json", "not even json");
        Write("plugins/installed_plugins.json", """
            { "version": 2, "extra": true, "plugins": {
              "playwright@m": [ { "scope": "project", "projectPath": "/srv/instance" } ],
              "document-skills@m": [ { "scope": "local", "projectPath": "/srv/instance" } ] } }
            """);

        // Act
        bool isolated = MemoryRunContext.IsIsolated(Claude);

        // Assert
        isolated.Should().BeTrue();
    }

    [Fact]
    public void IsIsolated_FolderMissing_True()
    {
        // Act
        bool isolated = MemoryRunContext.IsIsolated(Path.Combine(_root, "absent"));

        // Assert
        isolated.Should().BeTrue();
    }

    [Fact]
    public void UserClaudeDirectory_ConfigDirInTheModelEnvironment_ThatFolder_ElseTheProcessOnes()
    {
        // Act
        string named = MemoryRunContext.UserClaudeDirectory(new Dictionary<string, string> { ["CLAUDE_CONFIG_DIR"] = Claude });
        string fallback = MemoryRunContext.UserClaudeDirectory(new Dictionary<string, string>());

        // Assert
        new { Named = named, Fallback = fallback }.Should().BeEquivalentTo(new
        {
            Named = Claude,
            Fallback = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } set
                ? set
                : Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
        });
    }

    [Fact]
    public void PrepareFolder_LeftoverFromAnEarlierRun_EmptyFolderUnderTheNodeDirectory()
    {
        // Arrange
        var id = EnvelopeId.Parse("01M8KSE2A0MMMMMMMMMMMMMMMM");
        string leftover = Path.Combine(NodeDir, "memory-runs", "acme", id.Value);
        Directory.CreateDirectory(Path.Combine(leftover, "sub"));
        File.WriteAllText(Path.Combine(leftover, "note.md"), "x");

        // Act
        string folder = MemoryRunContext.PrepareFolder(NodeDir, TenantId.Parse("acme"), id);

        // Assert
        new { Folder = folder, Entries = Directory.GetFileSystemEntries(folder).Length }.Should().BeEquivalentTo(new { Folder = leftover, Entries = 0 });
    }

    [Fact]
    public void RemoveFolder_AfterTheRun_Gone()
    {
        // Arrange
        string folder = MemoryRunContext.PrepareFolder(NodeDir, TenantId.Parse("acme"), EnvelopeId.Parse("01M8KSE2A0MMMMMMMMMMMMMMMM"));
        File.WriteAllText(Path.Combine(folder, "capture.bin"), "x");

        // Act
        MemoryRunContext.RemoveFolder(folder);

        // Assert
        Directory.Exists(folder).Should().BeFalse();
    }

    private void Write(string relative, string content)
    {
        string path = Path.Combine(Claude, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
