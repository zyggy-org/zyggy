using Zyggy.Core.M365.Graph;
using Zyggy.Core.Tests.M365;

namespace Zyggy.Core.Tests.Reminders;

// AC-21: the reply watch's conversation read (metadata only) through the real Graph reader over the stubbed Graph: a message without a
// sender reads as an empty sender, never as a recipient, and a next-page chain that never ends fails with its own text after the cap.
public sealed class FollowUpConversationReadTests : IDisposable
{
    private const string ConversationRoute = @"/messages\?\$filter=conversationId eq 'CONV1'";

    private readonly GraphFixture _graph = new(retries: 0);

    public void Dispose() => _graph.Dispose();

    [Fact]
    public async Task Conversation_MessageWithoutFrom_EmptySender()
    {
        // Arrange
        _graph.Stub.Always("GET", ConversationRoute, 200, """{"value":[{"receivedDateTime":"2026-09-30T14:00:00Z"}]}""");

        // Act
        var read = await _graph.Reader.ConversationAsync("CONV1", TestContext.Current.CancellationToken);

        // Assert
        read.Value.Should().Equal(new ConversationMessage(string.Empty, "2026-09-30T14:00:00Z"));
    }

    [Fact]
    public async Task Conversation_NextPagesNeverEnd_FailsAfterFiftyPagesWithItsText()
    {
        // Arrange
        var next = $"https://graph.microsoft.com/v1.0/users/{_graph.Configuration.Mailbox}/messages?$skiptoken=P2";
        var endless = $$"""{"value":[],"@odata.nextLink":"{{next}}"}""";
        _graph.Stub.Always("GET", ConversationRoute, 200, endless);
        _graph.Stub.Always("GET", @"\$skiptoken=P2", 200, endless);

        // Act
        var read = await _graph.Reader.ConversationAsync("CONV1", TestContext.Current.CancellationToken);

        // Assert
        read.Failure.Should().Be(new GraphFailure(6, "conversation listing did not end within 50 pages"));
    }
}
