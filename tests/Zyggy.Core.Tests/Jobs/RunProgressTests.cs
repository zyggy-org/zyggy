using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Models;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>
/// Spec 65 slice 1, AC-4 (BR-3) and AC-7: when a running job's next progress record is due. The first goes out once the run has a stream
/// line; after that one is due when <c>progressMinutes</c> (2 here) passed and a fact moved, or when 10 minutes passed with nothing moved.
/// </summary>
public sealed class RunProgressTests : IDisposable
{
    private static readonly EnvelopeId Job = EnvelopeId.Parse("01J8Y3N7Q2X9Z4A5B6C7D8E9F0");

    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static readonly StreamFacts Before = new(3, T0, "Bash", T0);

    private readonly FakeTimeProvider _clock = new(T0);

    private readonly string _blocked = Path.Combine(Path.GetTempPath(), "zyggy-progress-" + Guid.NewGuid().ToString("N") + ".blocked");

    public void Dispose() => File.Delete(_blocked);

    // AC-4: the rate, one row per fact of BR-3 moving alone, and the rows where nothing is due.
    [Theory]
    [InlineData("every fact", 1, false)]
    [InlineData("last_activity", 2, true)]
    [InlineData("turns", 2, true)]
    [InlineData("tool", 2, true)]
    [InlineData("tool_since", 2, true)]
    [InlineData("blocked", 2, true)]
    [InlineData("nothing", 2, false)]
    [InlineData("nothing", 9, false)]
    [InlineData("nothing", 10, true)]
    public void Due_AfterAFirstRecord_OnlyWhenTheRateAllows(string moved, int minutes, bool due)
    {
        // Arrange
        var progress = new RunProgress(_clock);
        using IDisposable run = Started(progress);
        progress.Observe(Job, Before);
        progress.Published(Job, progress.Due().Single().Fields);
        _clock.Advance(TimeSpan.FromMinutes(minutes));
        progress.Observe(Job, Moved(moved));

        // Act
        IReadOnlyList<DueRecord> records = progress.Due();

        // Assert
        records.Should().HaveCount(due ? 1 : 0, moved + " after " + minutes + " min");
    }

    // AC-4: the record of a silent job ten minutes on carries the new elapsed minutes, the old last activity and the next seq.
    [Fact]
    public void Due_TenMinutesNothingMoved_NewElapsedOldActivityNextSeq()
    {
        // Arrange
        var progress = new RunProgress(_clock);
        using IDisposable run = Started(progress);
        progress.Observe(Job, Before);
        progress.Published(Job, progress.Due().Single().Fields);
        _clock.Advance(TimeSpan.FromMinutes(10));

        // Act
        ProgressFields fields = progress.Due().Single().Fields;

        // Assert
        fields.Should().Be(new ProgressFields(2, T0, 10, 30, 3, 60, T0, 0, 0, "Bash", T0));
    }

    // AC-4: no record before the run's first stream line; the first one at once after it, seq 1, its facts as observed.
    [Fact]
    public void Due_FirstStreamLine_FirstRecordAtOnce()
    {
        // Arrange
        var progress = new RunProgress(_clock);
        using IDisposable run = Started(progress);
        int before = progress.Due().Count;
        progress.Observe(Job, Before);

        // Act
        IReadOnlyList<DueRecord> records = progress.Due();

        // Assert
        new { Before = before, Records = records }.Should().BeEquivalentTo(new
        {
            Before = 0,
            Records = new[] { new DueRecord(Job, new ProgressFields(1, T0, 0, 30, 3, 60, T0, 0, 0, "Bash", T0)) },
        });
    }

    // AC-7: supervision.enabled false publishes nothing, also when a record would be due.
    [Fact]
    public void Due_Disabled_NothingEver()
    {
        // Arrange
        var progress = new RunProgress(_clock, enabled: false);
        using IDisposable run = Started(progress);
        progress.Observe(Job, Before);
        _clock.Advance(TimeSpan.FromMinutes(10));

        // Act
        IReadOnlyList<DueRecord> records = progress.Due();

        // Assert
        records.Should().BeEmpty();
    }

    // BR-7 / the end of a run: once its handle is disposed the run has no record due.
    [Fact]
    public void Due_RunEnded_NothingDue()
    {
        // Arrange
        var progress = new RunProgress(_clock);
        IDisposable run = Started(progress);
        progress.Observe(Job, Before);
        run.Dispose();

        // Act
        IReadOnlyList<DueRecord> records = progress.Due();

        // Assert
        records.Should().BeEmpty();
    }

    private IDisposable Started(RunProgress progress) =>
        progress.Start(Job, new RunLimits(T0, 30, 60, _blocked, () => _clock.GetUtcNow() - T0));

    private StreamFacts Moved(string fact)
    {
        if (fact is "blocked" or "every fact")
        {
            File.WriteAllText(_blocked, "Bash: not_allowed (rm)\n");
        }

        return fact switch
        {
            "last_activity" => Before with { LastActivity = T0.AddMinutes(1) },
            "turns" => Before with { Turns = 4 },
            "tool" => Before with { Tool = "Read" },
            "tool_since" => Before with { ToolSince = T0.AddSeconds(1) },
            "every fact" => new StreamFacts(4, T0.AddMinutes(1), "Read", T0.AddMinutes(1)),
            _ => Before,
        };
    }
}
