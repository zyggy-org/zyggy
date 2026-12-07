using System.Globalization;
using System.Runtime.Versioning;
using System.Text.Json;

using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 46 slice 2 (AC-5, AC-7, AC-8) from the built binary: <c>zyggy remind …</c> as the reminders skill's Bash call runs it, against a
/// temp <c>ZYGGY_STATE_DIR</c>, the real clock and <c>ZYGGY_TIMEZONE=UTC</c> (IANA ids need ICU, which the invariant build lacks off Linux).
/// </summary>
public sealed class RemindCommandTests : IDisposable
{
    private readonly ScratchDirectory _scratch = new();

    public static bool IsLinux => OperatingSystem.IsLinux();

    public void Dispose() => _scratch.Dispose();

    private string State => Path.Combine(_scratch.Path, "state");

    private string ReminderDir => Path.Combine(State, "reminders");

    private string StoreFile => Path.Combine(ReminderDir, "reminders.json");

    private static string Tomorrow => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private Dictionary<string, string?> Env(bool unattended = false) => new()
    {
        ["HOME"] = Path.Combine(_scratch.Path, "home"),
        ["ZYGGY_STATE_DIR"] = State,
        ["ZYGGY_TIMEZONE"] = "UTC",
        ["ZYGGY_SECRET_PATTERNS"] = Path.Combine(Golden.Directory, "secret-patterns", "secret-patterns.txt"),
        ["ZYGGY_HOOKS"] = unattended ? "off" : null,
    };

    private Task<ZyggyRun> Remind(params string[] args) => RemindAs(Env(), args);

    private Task<ZyggyRun> RemindAs(Dictionary<string, string?> env, params string[] args) =>
        ZyggyCli.RunAsync(["remind", .. args], env, null, _scratch.Path, TestContext.Current.CancellationToken);

    private void WriteStore(string json)
    {
        Directory.CreateDirectory(ReminderDir);
        File.WriteAllText(StoreFile, json);
    }

    // AC-8: the store lives under <ZYGGY_STATE_DIR>/reminders/ and nowhere else.
    [Fact]
    public async Task Add_DayTomorrow_PrintsDueLineStoreUnderStateDirOnly()
    {
        // Act
        var run = await Remind("add", "--due", Tomorrow, "--text", "pay the acme invoice");

        // Assert
        run.ExitCode.Should().Be(0, run.Stderr);
        run.Stdout.Should().MatchRegex(@"^R1 due \w{3} .+ \(day\)\n$");
        Directory.GetFileSystemEntries(State).Should().Equal(ReminderDir);
        Directory.GetFiles(ReminderDir).Select(Path.GetFileName).Should().BeEquivalentTo("reminders.json", "reminders.lock");
    }

    // AC-8: on Linux the store file is 0600 in a 0700 directory.
    [Fact(SkipUnless = nameof(IsLinux), Skip = "Unix file modes: Linux only")]
    [SupportedOSPlatform("linux")]
    public async Task Add_OnLinux_Store0600Dir0700()
    {
        // Act
        var run = await Remind("add", "--due", Tomorrow, "--text", "pay the acme invoice");

        // Assert
        run.ExitCode.Should().Be(0, run.Stderr);
        (File.GetUnixFileMode(ReminderDir), File.GetUnixFileMode(StoreFile)).Should().Be(
            (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, UnixFileMode.UserRead | UnixFileMode.UserWrite));
    }

    // AC-7: concurrent writers are serialised by the lock; no update is lost.
    [Fact]
    public async Task Add_SixProcessesAtOnce_AllPersistWithDistinctIds()
    {
        // Act
        var runs = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => Remind("add", "--due", Tomorrow, "--text", $"task {i}")));

        // Assert
        runs.Select(r => r.ExitCode).Should().AllBeEquivalentTo(0);
        using var store = JsonDocument.Parse(File.ReadAllText(StoreFile));
        store.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString())
            .Should().BeEquivalentTo("R1", "R2", "R3", "R4", "R5", "R6");
    }

    // AC-7: an unreadable or newer-schema store stops every writer with exit 3 and stays untouched.
    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"schema":2,"next":1,"items":[]}""")]
    public async Task Add_UnreadableStore_ExitThreeFileUntouched(string content)
    {
        // Arrange
        WriteStore(content);

        // Act
        var run = await Remind("add", "--due", Tomorrow, "--text", "pay the acme invoice");

        // Assert
        (run.ExitCode, run.Stderr, File.ReadAllText(StoreFile)).Should().Be((3, $"remind: store unreadable: {StoreFile}\n", content));
    }

    // AC-7: repair sets the unreadable file aside as *.corrupt-<utc>, kept, and starts an empty store.
    [Fact]
    public async Task Repair_CorruptStore_SetAsideKeptEmptyStoreStarted()
    {
        // Arrange
        WriteStore("{ not json");

        // Act
        var run = await Remind("repair");

        // Assert
        run.ExitCode.Should().Be(0, run.Stderr);
        var aside = Directory.GetFiles(ReminderDir, "reminders.json.corrupt-*").Should().ContainSingle().Subject;
        Path.GetFileName(aside).Should().MatchRegex(@"^reminders\.json\.corrupt-\d{8}T\d{6}Z$");
        run.Stdout.Should().Be($"{StoreFile} set aside as {aside}; an empty store started\n");
        (File.ReadAllText(aside), (await Remind("list")).Stdout).Should().Be(("{ not json", "no reminders\n"));
    }

    // AC-7: a readable (or missing) store has nothing to repair: exit 3, nothing renamed.
    [Fact]
    public async Task Repair_ReadableStore_ExitThreeNothingRenamed()
    {
        // Arrange
        await Remind("add", "--due", Tomorrow, "--text", "pay the acme invoice");

        // Act
        var run = await Remind("repair");

        // Assert
        (run.ExitCode, run.Stderr, Directory.GetFiles(ReminderDir, "*.corrupt-*").Length).Should().Be((3, $"remind: nothing to repair: {StoreFile} is readable\n", 0));
    }

    // AC-5: an unattended run (ZYGGY_HOOKS=off) may not add or repair; nothing changes.
    [Theory]
    [InlineData("add")]
    [InlineData("repair")]
    public async Task Unattended_ChangingVerb_ExitFiveStoreUntouched(string verb)
    {
        // Arrange
        WriteStore("{ not json");
        string[] args = verb == "add" ? ["add", "--due", Tomorrow, "--text", "pay the acme invoice"] : ["repair"];

        // Act
        var run = await RemindAs(Env(unattended: true), args);

        // Assert
        (run.ExitCode, run.Stderr, File.ReadAllText(StoreFile), Directory.GetFiles(ReminderDir).Length).Should().Be((5, "remind: refused in an unattended run\n", "{ not json", 1));
    }

    // AC-5: an unattended run may list.
    [Fact]
    public async Task Unattended_List_ShowsReminders()
    {
        // Arrange
        await Remind("add", "--due", Tomorrow, "--text", "pay the acme invoice");

        // Act
        var run = await RemindAs(Env(unattended: true), "list");

        // Assert
        run.ExitCode.Should().Be(0, run.Stderr);
        run.Stdout.Should().MatchRegex(@"^R1 due .+ \(day\) open: pay the acme invoice\n$");
    }

    [Fact]
    public async Task Help_ListsRemind()
    {
        // Act
        var run = await ZyggyCli.RunAsync(["--help"], Env(), null, _scratch.Path, TestContext.Current.CancellationToken);

        // Assert
        run.ExitCode.Should().Be(0);
        run.Stdout.Should().Contain("remind").And.Contain("zyggy remind add");
    }
}
