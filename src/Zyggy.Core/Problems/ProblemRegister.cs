using System.Globalization;
using System.Text.Json.Nodes;

using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Problems;

/// <summary>
/// Central's problem register (deliverable 48, Behavior §2): one JSON line per submitted problem in
/// <c>&lt;nodeDir&gt;/problems/register.jsonl</c> — the job id, machine, project, title and when — and never a problem text. The source of
/// <c>zyggy problem list</c>.
/// </summary>
internal sealed class ProblemRegister
{
    private readonly string _path;
    private readonly TimeProvider _clock;

    public ProblemRegister(NodeConfiguration configuration, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _path = Path.Combine(configuration.EffectiveNodeDir, "problems", "register.jsonl");
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>Appends the entry of a submitted problem.</summary>
    /// <param name="id">The job id.</param>
    /// <param name="machine">The machine it went to.</param>
    /// <param name="project">The project.</param>
    /// <param name="title">The title (the job's <c>description</c>).</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task AddAsync(EnvelopeId id, MachineName machine, string project, string title, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(machine);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string line = new JsonObject
        {
            ["id"] = id.Value,
            ["machine"] = machine.Value,
            ["project"] = project,
            ["title"] = title,
            ["submitted"] = _clock.GetUtcNow().ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        }.ToJsonString();
        await File.AppendAllTextAsync(_path, line + "\n", ct).ConfigureAwait(false);
    }
}
