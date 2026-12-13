using Zyggy.Core.Envelope;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Tests.Supervision;

// Spec 67 slice 3, AC-5 (BR-5): the `changed` event of a running job — its line, which facts make it, the rate of tellMinutes, the
// horizon, and one waiting line per job.
public sealed class JobWatchChangedTests : IDisposable
{
    private static readonly MachineName Home = MachineName.Parse("home-laptop");

    private static readonly EnvelopeId Id = EnvelopeId.Parse("01J8Y3N7Q2X9Z4A5B6C7D8E9F0");

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zyggy-unit", Guid.NewGuid().ToString("N"));

    public JobWatchChangedTests() => Directory.CreateDirectory(_dir);

    private string File1 => JobWatch.FileFor(_dir, TenantId.Parse("acme"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // BR-5: each part only when its fact is there and above 0; tests when either number is; no line when every part is left out.
    [Theory]
    [InlineData(2, null, null, null, 0, 0, "2 commit(s)")]
    [InlineData(0, 3, null, null, 0, 0, "3 file(s) changed")]
    [InlineData(1, 0, 0, 0, 0, 0, "1 commit(s)")]
    [InlineData(null, null, 0, 2, 0, 0, "tests 0 passed 2 failed")]
    [InlineData(null, null, 4, 0, 0, 0, "tests 4 passed 0 failed")]
    [InlineData(0, null, null, null, 2, 0, "2 question(s) settled")]
    [InlineData(0, null, null, null, 0, 3, "3 blocked")]
    [InlineData(1, 2, 3, 4, 5, 6, "1 commit(s), 2 file(s) changed, tests 3 passed 4 failed, 5 question(s) settled, 6 blocked")]
    [InlineData(0, 0, 0, 0, 0, 0, null)]
    public void Record_RecordWithFacts_LineHoldsOnlyThePartsAboveZero(int? commits, int? files, int? passed, int? failed, int decided, int blocked, string? parts)
    {
        // Act
        JobWatch.Record(File1, Input(Job(commits, files, passed, failed, decided, blocked)), 15, 5, Now);

        // Assert
        Changed().Should().Equal(parts is null ? [] : ["- job " + Id.Value + " (shop) on home-laptop: " + parts + ": zyggy status --id " + Id.Value]);
    }

    // BR-5: a job whose project is not known is told without the parentheses.
    [Fact]
    public void Record_ProjectUnknown_LineWithoutProject()
    {
        // Act
        JobWatch.Record(File1, Input(Job(1, null, null, null, 0, 0) with { Project = null }), 15, 5, Now);

        // Assert
        Changed().Should().Equal("- job " + Id.Value + " on home-laptop: 1 commit(s): zyggy status --id " + Id.Value);
    }

    // AC-5: a record from a node that publishes none of the new facts is not told, whatever its other facts.
    [Fact]
    public void Record_OlderNodeRecord_NotTold()
    {
        // Act
        JobWatch.Record(File1, Input(Job(null, null, null, null, 3, 2)), 15, 5, Now);

        // Assert
        Changed().Should().BeEmpty();
    }

    // AC-5: the first line comes when tellMinutes passed since the run started, not a second before.
    [Theory]
    [InlineData(299, false)]
    [InlineData(300, true)]
    public void Record_SinceTheStart_ToldOnlyAtTellMinutes(int seconds, bool told)
    {
        // Act
        JobWatch.Record(File1, Input(Job(1, null, null, null, 0, 0, started: Now.AddSeconds(-seconds))), 15, 5, Now);

        // Assert
        Changed().Should().HaveCount(told ? 1 : 0);
    }

    // AC-5: a record older than the horizon is never told.
    [Fact]
    public void Record_RecordPastTheHorizon_NotTold()
    {
        // Act
        JobWatch.Record(File1, Input(Job(1, null, null, null, 0, 0, created: Now.AddHours(-25), started: Now.AddHours(-26))), 15, 5, Now);

        // Assert
        Changed().Should().BeEmpty();
    }

    // AC-5: after a line was told, the same facts are not told again, and other facts only once tellMinutes passed since it.
    [Theory]
    [InlineData(10, false, false)]
    [InlineData(4, true, false)]
    [InlineData(5, true, true)]
    public void Record_AfterALine_AgainOnlyChangedAndAfterTellMinutes(int minutes, bool changed, bool told)
    {
        // Arrange
        JobWatch.Record(File1, Input(Job(1, null, null, null, 0, 0)), 15, 5, Now);
        JobWatch.Take(File1);
        WatchedJob next = Job(1, null, null, null, 0, 0) with { NewestStep = changed ? "10:03Z another step" : null };

        // Act
        JobWatch.Record(File1, Input(next), 15, 5, Now.AddMinutes(minutes));

        // Assert
        Changed().Should().HaveCount(told ? 1 : 0);
    }

    // AC-5: while nobody takes the lines, a newer changed line replaces the waiting one: one line per job, the newest.
    [Fact]
    public void Record_TwoChangesNotTaken_OneLineTheNewest()
    {
        // Arrange
        JobWatch.Record(File1, Input(Job(1, null, null, null, 0, 0)), 15, 5, Now);

        // Act
        JobWatch.Record(File1, Input(Job(2, null, null, null, 0, 0)), 15, 5, Now.AddMinutes(5));

        // Assert
        Changed().Should().Equal("- job " + Id.Value + " (shop) on home-laptop: 2 commit(s): zyggy status --id " + Id.Value);
    }

    private static JobWatchInput Input(WatchedJob job) => new([job], [], []);

    private static WatchedJob Job(int? commits, int? files, int? passed, int? failed, int decided, int blocked, DateTimeOffset? created = null, DateTimeOffset? started = null)
    {
        DateTimeOffset at = created ?? Now;
        var record = new ProgressFields(1, started ?? Now.AddMinutes(-10), 1, 600, 1, 600, at, blocked, decided)
        {
            Commits = commits,
            FilesTouched = files,
            TestsPassed = passed,
            TestsFailed = failed,
        };
        return new WatchedJob(Id, Home, at, record) { Project = "shop" };
    }

    private string[] Changed() => [.. JobWatch.Take(File1).Where(l => l.Key.StartsWith("changed:", StringComparison.Ordinal)).Select(l => l.Line)];
}
