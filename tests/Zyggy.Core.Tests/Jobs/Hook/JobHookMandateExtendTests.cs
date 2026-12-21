using System.Text.Json;

using Zyggy.Core.Jobs.Hook;

namespace Zyggy.Core.Tests.Jobs.Hook;

// Spec 70 AC-10 (BR-10): the job hook refuses any shell command that runs zyggy mandate extend, before any allow rule is read, under a
// tool list that holds a bare Bash and Bash(zyggy *); show and steps pass.
public sealed class JobHookMandateExtendTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "zyggy-hook-root", "extend");

    [Theory]
    [InlineData("Bash", "zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "zyggy.exe mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "/usr/local/bin/zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "C:\\Users\\alice\\AppData\\Local\\Programs\\Zyggy\\zyggy.exe mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "env zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "command zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "echo x && zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "echo 01M9T710FFFFFFFFFFFFFFFFFF | xargs zyggy mandate extend")]
    [InlineData("Bash", "zyggy \"mandate\" 'extend' 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "ZYGGY_HOOKS= ZYGGY_JOB= zyggy mandate   extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "zyggy mandate\\\n\nextend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "zyggy mandate\\\r\n\nextend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("Bash", "zyggy mandate ex\\tend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("PowerShell", "& zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    [InlineData("PowerShell", "& 'C:/tools/zyggy.exe' mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s --jobs 2")]
    public void Decide_RunsMandateExtend_DeniedWhateverTheRules(string tool, string command)
    {
        // Act
        HookDecision decision = Decide(tool, command, "Bash", "PowerShell", "Bash(zyggy *)");

        // Assert
        (decision.Allowed, decision.Rule).Should().Be((false, HookDecision.MandateExtendRule));
    }

    [Theory]
    [InlineData("zyggy mandate show")]
    [InlineData("zyggy mandate steps 01M9T710FFFFFFFFFFFFFFFFFF")]
    [InlineData("zyggy mandate resume 01M9T710FFFFFFFFFFFFFFFFFF")]
    public void Decide_OtherMandateVerbs_NotRefusedByThisRule(string command)
    {
        // Act
        HookDecision decision = Decide("Bash", command, "Bash(zyggy *)");

        // Assert
        decision.Allowed.Should().BeTrue();
    }

    private static HookDecision Decide(string tool, string command, params string[] rules)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new { command }));
        return new JobHookPolicy(Root, rules, ignoreCase: true).Decide(tool, document.RootElement, Root);
    }
}
