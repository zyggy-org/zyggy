using Zyggy.Core.Supervision;

namespace Zyggy.Core.Tests.Supervision;

// Spec 63 slice 1, AC-3: the readiness check returns the first cause in the order 1-6, ready otherwise; claudeAuthOk null is not a cause.
public sealed class SupervisionReadinessTests
{
    private const string ProjectRemedy = "zyggy settings set supervision.project <name> (first zyggy settings add devRoots <parent> --exclude <home folder> when no project is found)";

    public static TheoryData<bool, string?, string?, bool, string, string, string, string> Causes => new()
    {
        // every cause holds: the first wins
        { false, null, null, true, "down", "supervision.enabled is false", "Settings", "set supervision.enabled to true in node.json and restart the node" },
        { true, null, "", true, "down", "supervision.project is not set", "Settings", ProjectRemedy },
        { true, "shop", "desk,web", true, "down", "supervision.project shop is not a project of this machine (projects: desk, web)", "Settings", ProjectRemedy },
        { true, "shop", "", false, "none", "supervision.project shop is not a project of this machine (projects: none)", "Settings", ProjectRemedy },
        { true, "shop", null, false, "none", "supervision.project shop is not a project of this machine (projects: scan failed)", "Settings", ProjectRemedy },
        { true, "shop", "shop", true, "down", "stopped by the owner", "Settings", "zyggy supervise start" },
        { true, "shop", "shop", false, "down", "node not answering", "Runtime", "start the node service" },
        { true, "shop", "shop", false, "expired", "claude login expired", "Runtime", "claude auth login as the node's user" },
    };

    // AC-3: each cause, with every later cause holding too, is the one reported, with its kind and remedy.
    [Theory]
    [MemberData(nameof(Causes))]
    public void Check_CausesHold_FirstInOrderReported(bool enabled, string? project, string? found, bool stopped, string health, string text, string kind, string remedy)
    {
        // Act
        SupervisionReadiness readiness = SupervisionReadiness.Check(enabled, project, Names(found), stopped, Health(health));

        // Assert
        new { readiness.IsReady, readiness.Text, Kind = readiness.Kind.ToString(), readiness.Remedy }
            .Should().BeEquivalentTo(new { IsReady = false, Text = text, Kind = kind, Remedy = remedy });
    }

    // AC-3: no cause holds: ready in the project; no health (the node), an answer not probed yet, or a valid login are no cause.
    [Theory]
    [InlineData("none")]
    [InlineData("ok")]
    [InlineData("not-probed")]
    public void Check_NoCause_ReadyInTheProject(string health)
    {
        // Act
        SupervisionReadiness readiness = SupervisionReadiness.Check(true, "shop", ["desk", "shop"], false, Health(health));

        // Assert
        new { readiness.IsReady, readiness.Text, readiness.Kind, readiness.Remedy }
            .Should().BeEquivalentTo(new { IsReady = true, Text = "ready in shop", Kind = (SupervisionCauseKind?)null, Remedy = (string?)null });
    }

    private static string[]? Names(string? found) => found?.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private static SupervisionHealth? Health(string health) => health switch
    {
        "down" => new SupervisionHealth(false, null),
        "expired" => new SupervisionHealth(true, false),
        "ok" => new SupervisionHealth(true, true),
        "not-probed" => new SupervisionHealth(true, null),
        _ => null,
    };
}
