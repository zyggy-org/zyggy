using Zyggy.Core.Tests.Memory;

namespace Zyggy.Core.Tests.Reminders;

/// <summary>
/// AC-5 (the <c>remind</c> family): with <c>ZYGGY_HOOKS=off</c> every verb but <c>list</c> exits 5 with
/// <c>remind: refused in an unattended run</c> and changes nothing. AC-6: a text or ref matching a secret pattern → exit 5,
/// nothing stored; control characters are flattened. And the configuration the verb needs (<c>ZYGGY_TIMEZONE</c>) → exit 3.
/// </summary>
public sealed class RemindVerbRefusalTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    public static TheoryData<string[]> Writers() => new()
    {
        { ["add", "--due", "2026-12-14", "--text", "injected"] },
        { ["change", "R1", "--text", "injected"] },
        { ["done", "R1"] },
        { ["cancel", "R1"] },
        { ["repair"] },
    };

    public void Dispose() => _harness.Dispose();

    // AC-5
    [Theory]
    [MemberData(nameof(Writers))]
    public async Task HooksOff_Writer_ExitsFiveStoreUnchanged(string[] args)
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");
        var before = _harness.StoreText();
        _harness.Environment["ZYGGY_HOOKS"] = "off";

        // Act
        var (exit, console) = await _harness.RunAsync(args);

        // Assert
        (exit, console.Stdout, console.Stderr, _harness.StoreText()).Should().Be((5, string.Empty, "remind: refused in an unattended run\n", before));
    }

    // AC-5: the refusal comes before anything is read, so a run without a time zone is refused the same way
    [Fact]
    public async Task HooksOff_AddWithoutTimeZone_StillRefusedFive()
    {
        // Arrange
        _harness.Environment["ZYGGY_HOOKS"] = "off";
        _harness.Environment.Remove("ZYGGY_TIMEZONE");

        // Act
        var (exit, _) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "injected");

        // Assert
        (exit, _harness.StoreExists).Should().Be((5, false));
    }

    // AC-5
    [Fact]
    public async Task HooksOff_List_Works()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");
        _harness.Environment["ZYGGY_HOOKS"] = "off";

        // Act
        var (exit, console) = await _harness.RunAsync("list");

        // Assert
        (exit, console.Stdout).Should().Be((0, "R1 due Mon 14 Dec 2026 (day) open: pay\n"));
    }

    // AC-6
    [Theory]
    [MemberData(nameof(SecretPatternsTests.SecretSamples), MemberType = typeof(SecretPatternsTests))]
    public async Task Add_SecretInText_ExitsFiveNamesPatternNothingStored(string name, string sample)
    {
        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", sample);

        // Assert
        (exit, console.Stdout, console.Stderr, _harness.StoreExists).Should().Be((5, string.Empty, $"remind: refused: matches secret pattern {name}\n", false));
    }

    // AC-6
    [Fact]
    public async Task Add_SecretInRef_ExitsFiveNothingStored()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay", "--ref", "AKIAABCDEFGHIJKLMNOP");

        // Assert
        (exit, console.Stderr.Contains("AKIAABCDEFGHIJKLMNOP", StringComparison.Ordinal), _harness.StoreExists).Should().Be((5, false, false));
    }

    // AC-6: change runs the same check
    [Fact]
    public async Task Change_SecretInText_ExitsFiveUnchanged()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Act
        var (exit, _) = await _harness.RunAsync("change", "R1", "--text", "AKIAABCDEFGHIJKLMNOP");

        // Assert
        (exit, _harness.Items()[0]["text"]).Should().Be((5, "pay"));
    }

    // AC-6
    [Theory]
    [MemberData(nameof(SecretPatternsTests.BenignSamples), MemberType = typeof(SecretPatternsTests))]
    public async Task Add_BenignSample_Stored(string sample)
    {
        // Act
        var (exit, _) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", sample);

        // Assert
        exit.Should().Be(0);
    }

    // AC-6
    [Fact]
    public async Task Add_ControlCharacters_FlattenedToSingleSpaces()
    {
        // Act
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", " pay\u0007the\u001b[31m\r\ninvoice\t\u0085now ", "--ref", "a\u0000b");

        // Assert
        (_harness.Items()[0]["text"], _harness.Items()[0]["ref"]).Should().Be(("pay the [31m invoice now", "a b"));
    }

    // Configuration: no guessing of UTC
    [Fact]
    public async Task Add_TimeZoneUnset_ExitsThreeNamingIt()
    {
        // Arrange
        _harness.Environment.Remove("ZYGGY_TIMEZONE");

        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Assert
        (exit, console.Stderr, _harness.StoreExists).Should().Be((3, "remind: configuration error: ZYGGY_TIMEZONE is not set\n", false));
    }

    // Configuration: an empty ZYGGY_TIMEZONE counts as not set, never as a zone id to look up
    [Fact]
    public async Task Add_TimeZoneEmpty_ExitsThreeNotSet()
    {
        // Arrange
        _harness.Environment["ZYGGY_TIMEZONE"] = string.Empty;

        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Assert
        (exit, console.Stderr, _harness.StoreExists).Should().Be((3, "remind: configuration error: ZYGGY_TIMEZONE is not set\n", false));
    }

    // Configuration
    [Fact]
    public async Task List_UnknownTimeZone_ExitsThree()
    {
        // Arrange
        _harness.Environment["ZYGGY_TIMEZONE"] = "Mars/Olympus_Mons";

        // Act
        var (exit, console) = await _harness.RunAsync("list");

        // Assert
        (exit, console.Stderr).Should().Be((3, "remind: configuration error: ZYGGY_TIMEZONE 'Mars/Olympus_Mons' is not a known time zone\n"));
    }

    // Configuration: the secret patterns fail closed
    [Fact]
    public async Task Add_SecretPatternsMissing_ExitsThreeNothingStored()
    {
        // Arrange
        _harness.Environment["ZYGGY_SECRET_PATTERNS"] = Path.Combine(_harness.Root, "no-such-patterns.txt");

        // Act
        var (exit, _) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Assert
        (exit, _harness.StoreExists).Should().Be((3, false));
    }

    // An unknown verb is a usage error
    [Fact]
    public async Task UnknownVerb_ExitsFour()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("snooze", "R1");

        // Assert
        (exit, console.Stderr).Should().Be((4, "remind: unknown verb 'snooze' (usage: zyggy remind add|list|change|done|cancel ...)\n"));
    }

    // AC-7 (the verb's half): a writer that cannot get the lock changes nothing
    [Fact]
    public async Task Add_LockHeldThroughTheWait_ExitsThreeBusyNothingStored()
    {
        // Arrange
        _harness.LockWait = TimeSpan.FromMilliseconds(100);
        using var other = _harness.HoldLock();

        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Assert
        (exit, console.Stderr, _harness.StoreExists).Should().Be((3, $"remind: store busy: {_harness.LockFile}\n", false));
    }

    // AC-7 (the verb's half): a writer waits for the other one and then writes
    [Fact]
    public async Task Add_LockReleasedDuringTheWait_Stored()
    {
        // Arrange
        _harness.LockWait = TimeSpan.FromSeconds(20);
        var other = _harness.HoldLock();

        // Act: the verb reaches the lock synchronously, finds it held and waits; only then is the lock released.
        var run = _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");
        var waitingWhileHeld = !run.IsCompleted && !_harness.StoreExists;
        await other.DisposeAsync();
        var (exit, _) = await run;

        // Assert
        (waitingWhileHeld, exit, _harness.Items().Count).Should().Be((true, 0, 1));
    }

    // AC-7 (the verb's half; slice 2 proves it through the binary): an unreadable store is never overwritten
    [Theory]
    [InlineData("{not json")]
    [InlineData("""{"schema":2,"next":1,"items":[]}""")]
    [InlineData("""{"next":1,"items":[]}""")]
    [InlineData("""{"schema":1,"next":0,"items":[]}""")]
    [InlineData("""{"schema":1,"next":1,"items":{}}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"R1","text":"t","due_utc":"2026-12-13T23:00:00Z","due_local":"2026-12-14","kind":"week","state":"open","created":"2026-11-29T10:00:00Z","changed":"2026-11-29T10:00:00Z"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"R1","text":"t","due_utc":"2026-12-13T23:00:00Z","due_local":"2026-12-14","kind":"day","state":"snoozed","created":"2026-11-29T10:00:00Z","changed":"2026-11-29T10:00:00Z"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"R1","text":"t","due_utc":"tomorrow","due_local":"2026-12-14","kind":"day","state":"open","created":"2026-11-29T10:00:00Z","changed":"2026-11-29T10:00:00Z"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"X1","text":"t","due_utc":"2026-12-13T23:00:00Z","due_local":"2026-12-14","kind":"day","state":"open","created":"2026-11-29T10:00:00Z","changed":"2026-11-29T10:00:00Z"}]}""")]
    [InlineData("""{"schema":1,"next":1,"items":[{"id":"R1","text":"t","due_utc":"2026-12-13T23:00:00Z","due_local":"2026-12-14","kind":"day","state":"open","created":"2026-11-29T10:00:00Z","changed":"2026-11-29T10:00:00Z"}]}""")]
    public async Task Add_StoreUnreadableOrNewerSchema_ExitsThreeFileUntouched(string content)
    {
        // Arrange
        _harness.WriteStore(content);

        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Assert
        (exit, console.Stderr, _harness.StoreText()).Should().Be((3, $"remind: store unreadable: {_harness.StoreFile}\n", content));
    }
}
