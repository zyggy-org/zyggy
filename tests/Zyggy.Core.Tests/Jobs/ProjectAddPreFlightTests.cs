using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Registry;
using Zyggy.Core.Runs;
using Zyggy.Core.Tests.Registry;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>
/// Spec 62 slice 10, AC-19: the node's own checks of a <c>project_add</c> job, before any process starts — the URL against its own
/// <c>projects.cloneFrom</c>, the root against its <c>devRoots</c> (the first entry when the job names none), the name that must not
/// resolve, and the target folder that must not exist. Each refusal carries the reason and detail of the spec's Failure modes table.
/// </summary>
public sealed class ProjectAddPreFlightTests : IDisposable
{
    private const string Prefix = "https://git.example.test/alice/";

    private readonly DirectoryInfo _scratch = Directory.CreateTempSubdirectory("zyggy-project-add-");

    private readonly string _first;

    private readonly string _second;

    public ProjectAddPreFlightTests()
    {
        _first = _scratch.CreateSubdirectory("src").FullName;
        _second = _scratch.CreateSubdirectory("work").FullName;
    }

    public void Dispose() => _scratch.Delete(recursive: true);

    // AC-19: a URL that starts with no prefix of this node's list is refused; an empty list refuses every project_add (Q3).
    [Theory]
    [InlineData("https://elsewhere.example.test/bob/shop.git", Prefix)]
    [InlineData("https://git.example.test/alice-other/shop.git", Prefix)]
    [InlineData(Prefix + "shop.git", null)]
    public void Check_UrlOutsideCloneFrom_SchemaUnsupportedCloneUrl(string url, string? prefix)
    {
        // Act
        PreFlightResult result = Check(Job(url), cloneFrom: prefix is null ? [] : [prefix]);

        // Assert
        result.Should().Be(new PreFlightResult.Rejected(RunFailureReason.SchemaUnsupported, "clone_url"));
    }

    // AC-19: a root the node does not list, or no root at all, is outside devRoots.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Check_RootOutsideDevRoots_UnknownProjectOutsideDevRoots(bool nodeHasRoots)
    {
        // Arrange
        string elsewhere = _scratch.CreateSubdirectory("elsewhere").FullName;

        // Act
        PreFlightResult result = Check(Job(devRoot: nodeHasRoots ? elsewhere : null), devRoots: nodeHasRoots ? [_first, _second] : []);

        // Assert
        result.Should().Be(new PreFlightResult.Rejected(RunFailureReason.UnknownProject, "outside devRoots"));
    }

    // AC-19: a name the node already routes — to one folder or to two — is a project that exists.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Check_NameResolves_SchemaUnsupportedExists(bool ambiguous)
    {
        // Arrange
        var snapshot = new RegistrySnapshot();
        snapshot.Replace(
            RegistryDocumentTests.Central(),
            ambiguous ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(StringComparer.Ordinal) { ["shop"] = Path.Combine(_second, "shop") },
            ambiguous ? new HashSet<string>(StringComparer.Ordinal) { "shop" } : new HashSet<string>(StringComparer.Ordinal));

        // Act
        PreFlightResult result = Check(Job(), registry: snapshot);

        // Assert
        result.Should().Be(new PreFlightResult.Rejected(RunFailureReason.SchemaUnsupported, "exists"));
    }

    // AC-19: a folder or a file already at the target is never written into.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Check_TargetExists_SchemaUnsupportedExists(bool folder)
    {
        // Arrange
        string target = Path.Combine(_first, "shop");
        _ = folder ? Directory.CreateDirectory(target).FullName : WriteFile(target);

        // Act
        PreFlightResult result = Check(Job());

        // Assert
        result.Should().Be(new PreFlightResult.Rejected(RunFailureReason.SchemaUnsupported, "exists"));
    }

    // AC-19: every check passes — the target is the named root (the first entry by default) joined with the project's name.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Check_EveryCheckPasses_OkAtTargetUnderRoot(bool namesSecondRoot)
    {
        // Act
        PreFlightResult result = Check(Job(devRoot: namesSecondRoot ? _second + Path.DirectorySeparatorChar : null));

        // Assert
        result.Should().Be(new PreFlightResult.Ok(Path.Combine(namesSecondRoot ? _second : _first, "shop"), null));
    }

    private static string WriteFile(string path)
    {
        File.WriteAllText(path, "x");
        return path;
    }

    private static JobFields Job(string url = Prefix + "shop.git", string? devRoot = null) =>
        new("shop", Kind: JobKind.ProjectAdd, CloneUrl: url, DevRoot: devRoot);

    private PreFlightResult Check(JobFields job, RegistrySnapshot? registry = null, IReadOnlyList<string>? devRoots = null, IReadOnlyList<string>? cloneFrom = null) =>
        ProjectAddPreFlight.Check(job, registry ?? new RegistrySnapshot(), devRoots ?? [_first, _second], cloneFrom ?? [Prefix]);
}
