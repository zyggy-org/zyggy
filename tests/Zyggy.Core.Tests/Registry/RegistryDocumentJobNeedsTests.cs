using System.Text;

using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Tests.Registry;

/// <summary>Spec 70 slice 11 (AC-11, BR-11): the optional per-project mapping <c>job_needs</c> of a registry file.</summary>
public sealed class RegistryDocumentJobNeedsTests
{
    private const string Head = "machine: home-laptop\nos: windows\nprojects:\n  - agents: []\n    name: shop\n    skills: []\n";

    private const string Tail = "schema: 1\ntenant: acme\n";

    private static RegistryDocument WithNeeds() => new(
        TenantId.Parse("acme"),
        MachineName.Parse("home-laptop"),
        RegistryOs.Windows,
        null,
        null,
        null,
        [
            new RegistryProject("plain", "C:/dev/plain", null, [], [], null),
            new RegistryProject("shop", "C:/dev/shop", "main", [], [], null)
            {
                JobNeeds = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    ["verify"] = ["Bash: dotnet test Zyggy.slnx"],
                    ["build"] = ["Agent", "Bash: dotnet test Zyggy.slnx"],
                },
            },
        ]);

    private static byte[] Golden() => File.ReadAllBytes(Path.Combine(Infrastructure.Golden.Directory, "registry-job-needs.yaml"));

    // AC-11: kinds in name order, calls in the file's order; a project without needs omits the key.
    [Fact]
    public void Serialize_WithNeeds_EqualsGolden()
    {
        // Act
        byte[] bytes = WithNeeds().Serialize();

        // Assert
        Encoding.UTF8.GetString(bytes).Should().Be(Encoding.UTF8.GetString(Golden()));
    }

    [Fact]
    public void Parse_Golden_RoundTrips()
    {
        // Act
        RegistryParse parse = RegistryDocument.Parse(Golden());

        // Assert
        parse.Document.Should().Be(WithNeeds(), parse.Detail);
    }

    [Theory]
    [InlineData("    job_needs: [Agent]\n")]
    [InlineData("    job_needs:\n      build: Agent\n")]
    [InlineData("    job_needs:\n      deploy: [Agent]\n")]
    [InlineData("    job_needs:\n      build: ['']\n")]
    public void Parse_NeedsBroken_Refused(string needs)
    {
        // Act
        RegistryParse parse = RegistryDocument.Parse(Encoding.UTF8.GetBytes(Head + needs + Tail));

        // Assert
        (parse.Document, parse.Field).Should().Be((null, "projects[0].job_needs"));
    }

    [Fact]
    public void Parse_FortyOneCalls_Refused()
    {
        // Arrange
        string needs = "    job_needs:\n      build: [" + string.Join(", ", Enumerable.Range(1, 41).Select(i => "c" + i)) + "]\n";

        // Act
        RegistryParse parse = RegistryDocument.Parse(Encoding.UTF8.GetBytes(Head + needs + Tail));

        // Assert
        parse.Field.Should().Be("projects[0].job_needs");
    }

    [Fact]
    public void Equals_NeedsDiffer_False()
    {
        // Arrange
        RegistryProject a = WithNeeds().Projects[1];
        RegistryProject other = a with { JobNeeds = new Dictionary<string, IReadOnlyList<string>> { ["build"] = ["Agent"] } };

        // Act + Assert
        (a.Equals(other), a.GetHashCode() == other.GetHashCode(), a.Equals(WithNeeds().Projects[1])).Should().Be((false, false, true));
    }

    [Theory]
    [InlineData("Bash: dotnet test", true)]
    [InlineData("", false)]
    [InlineData("a\tb", false)]
    [InlineData("a\u2028b", false)]
    public void IsValidNeed_Rows(string call, bool expected)
    {
        // Act + Assert
        RegistryText.IsValidNeed(call).Should().Be(expected);
    }

    [Fact]
    public void IsValidNeed_TwoHundredAndTwoHundredOne_OnlyFirstValid()
    {
        // Act + Assert
        (RegistryText.IsValidNeed(new string('a', 200)), RegistryText.IsValidNeed(new string('a', 201))).Should().Be((true, false));
    }
}
