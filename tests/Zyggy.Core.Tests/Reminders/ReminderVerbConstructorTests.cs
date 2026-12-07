using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Reminders;

namespace Zyggy.Core.Tests.Reminders;

// Public API guard clauses (.claude/rules/public-api.md): the public constructors of `zyggy remind` and `zyggy followup` refuse a
// null environment or clock at construction, not at the first use.
public sealed class ReminderVerbConstructorTests
{
    private static readonly Dictionary<string, string?> Environment = new(StringComparer.Ordinal);

    private static readonly FakeTimeProvider Clock = new();

    public static TheoryData<string, Func<object>, string> NullArguments => new()
    {
        { "remind, no environment", () => new RemindVerb(null!, Clock), "environment" },
        { "remind, no clock", () => new RemindVerb(Environment, null!), "clock" },
        { "followup, no environment", () => new FollowUpVerb(null!, Clock), "environment" },
        { "followup, no clock", () => new FollowUpVerb(Environment, null!), "clock" },
    };

    [Theory]
    [MemberData(nameof(NullArguments))]
    public void Constructor_NullArgument_ThrowsArgumentNullNamingIt(string because, Func<object> construct, string parameter)
    {
        // Act
        var act = () => construct();

        // Assert
        act.Should().Throw<ArgumentNullException>(because).Which.ParamName.Should().Be(parameter);
    }
}
