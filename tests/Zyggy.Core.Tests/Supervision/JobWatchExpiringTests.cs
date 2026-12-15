using Zyggy.Core.Envelope;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Tests.Supervision;

// Spec 67 slice 11, AC-15 (BR-14): a live mandate within 24 hours of its expiry is told once, with its line; one further away or already
// expired is not.
public sealed class JobWatchExpiringTests : IDisposable
{
    private static readonly MachineName Home = MachineName.Parse("home-laptop");

    private static readonly EnvelopeId First = EnvelopeId.Parse("01J8Y3N7Q2X9Z4A5B6C7D8E9F0");

    private static readonly EnvelopeId Second = EnvelopeId.Parse("01J8Y3N7Q2X9Z4A5B6C7D8E9F1");

    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zyggy-unit", Guid.NewGuid().ToString("N"));

    public JobWatchExpiringTests() => Directory.CreateDirectory(_dir);

    private string File1 => JobWatch.FileFor(_dir, TenantId.Parse("acme"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // BR-14: told exactly at 24 hours and inside; not a second more, not at or after expiry.
    [Theory]
    [InlineData(24 * 3600, "24")]
    [InlineData((23 * 3600) + 1, "24")]
    [InlineData(23 * 3600, "23")]
    [InlineData(1, "1")]
    [InlineData((24 * 3600) + 1, null)]
    [InlineData(0, null)]
    [InlineData(-60, null)]
    public void Record_MandateExpiringIn_ToldOnlyWithinADay(int seconds, string? hours)
    {
        // Act
        JobWatch.Record(File1, Input(Mandate(First, Now.AddSeconds(seconds))), 15, 5, Now);

        // Assert
        Lines().Should().Equal(hours is null ? [] : [Line(First, hours)]);
    }

    // BR-14: told once: a second pass adds nothing.
    [Fact]
    public void Record_SecondPass_NotToldAgain()
    {
        // Arrange
        JobWatch.Record(File1, Input(Mandate(First, Now.AddHours(20))), 15, 5, Now);
        JobWatch.Take(File1);

        // Act
        int added = JobWatch.Record(File1, Input(Mandate(First, Now.AddHours(20))), 15, 5, Now.AddMinutes(10));

        // Assert
        added.Should().Be(0);
    }

    // BR-14: two mandates near their expiry are each told.
    [Fact]
    public void Record_TwoMandates_EachTold()
    {
        // Act
        JobWatch.Record(File1, Input(Mandate(First, Now.AddHours(5)), Mandate(Second, Now.AddHours(6))), 15, 5, Now);

        // Assert
        Lines().Should().Equal(Line(First, "5"), Line(Second, "6"));
    }

    private static WatchedMandate Mandate(EnvelopeId id, DateTimeOffset expires) => new(id, Home, "shop", expires, 3, 20);

    private static JobWatchInput Input(params WatchedMandate[] mandates) => new([], [], []) { Mandates = mandates };

    private static string Line(EnvelopeId id, string hours) =>
        "- mandate " + id.Value + " (shop on home-laptop) expires in " + hours + " h, 3 of 20 jobs used: zyggy mandate renew " + id.Value + " --expires 7d";

    private string[] Lines() => [.. JobWatch.Take(File1).Select(l => l.Line)];
}
