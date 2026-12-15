using System.Text;

using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Registry;

/// <summary>Spec 67 slice 10 (AC-14, BR-13): the optional per-project list <c>walls</c> of a registry file, and the shipped list.</summary>
public sealed class RegistryDocumentWallsTests
{
    private static RegistryDocument WithWalls() => new(
        TenantId.Parse("acme"),
        MachineName.Parse("work-laptop"),
        RegistryOs.Windows,
        null,
        null,
        null,
        [
            new RegistryProject("calizr", null, "main", [], [], null) { Walls = ["no-origin", "ask-rule"] },
            new RegistryProject("plain", null, null, [], [], null),
        ]);

    private static byte[] Golden() => File.ReadAllBytes(Path.Combine(Infrastructure.Golden.Directory, "registry-walls.yaml"));

    // AC-14: the ids in name order under names detail; a project without walls omits the key.
    [Fact]
    public void Serialize_WithWalls_EqualsGolden()
    {
        // Act
        byte[] bytes = WithWalls().Serialize();

        // Assert
        Encoding.UTF8.GetString(bytes).Should().Be(Encoding.UTF8.GetString(Golden()));
    }

    [Fact]
    public void Parse_Golden_ReadsWallsInOrder()
    {
        // Act
        RegistryParse parse = RegistryDocument.Parse(Golden());

        // Assert
        parse.IsOk.Should().BeTrue(parse.Detail);
        parse.Document!.Projects[0].Walls.Should().Equal("ask-rule", "no-origin");
        parse.Document.Projects[1].Walls.Should().BeEmpty();
    }

    [Theory]
    [InlineData("    walls: [Ask Rule]\n")]
    [InlineData("    walls: ask-rule\n")]
    [InlineData("    walls:\n      - name: ask-rule\n")]
    public void Parse_WallsNotLabels_Refused(string walls)
    {
        // Arrange
        string yaml = "machine: home-laptop\nos: windows\nprojects:\n  - agents: []\n    name: calizr\n    skills: []\n" + walls + "schema: 1\ntenant: acme\n";

        // Act
        RegistryParse parse = RegistryDocument.Parse(Encoding.UTF8.GetBytes(yaml));

        // Assert
        parse.Document.Should().BeNull();
        parse.Field.Should().Be("projects[0].walls");
        parse.Detail.Should().Be("not a list of labels");
    }

    [Fact]
    public void Equals_WallsDiffer_False()
    {
        // Arrange
        RegistryProject a = WithWalls().Projects[0];

        // Act + Assert
        a.Equals(a with { Walls = ["ask-rule"] }).Should().BeFalse();
        a.Equals(a with { Walls = ["no-origin", "ask-rule"] }).Should().BeTrue();
        a.GetHashCode().Should().NotBe((a with { Walls = ["ask-rule"] }).GetHashCode());
    }

    [Fact]
    public void KnownWalls_MissingResource_ThrowsNamingIt()
    {
        // Act
        Action act = () => KnownWalls.Load("Zyggy.Core.Registry.absent.md");

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("The embedded resource Zyggy.Core.Registry.absent.md is missing.");
    }

    [Fact]
    public void KnownWalls_ShippedList_HasTheSpecsEntriesAndFindsById()
    {
        // Act
        string[] ids = [.. KnownWalls.All.Select(w => w.Id)];

        // Assert
        ids.Should().Equal("ask-rule", "no-origin", "task-tool-name", "root-needed", "outside-project", "dev-guard");
        KnownWalls.Find("no-origin")!.Note("calizr").Should().StartWith("zyggy: wall no-origin on calizr: the project has no origin remote").And.Contain(". Fix: add an origin remote");
        KnownWalls.Find("unknown-wall").Should().BeNull();
    }
}
