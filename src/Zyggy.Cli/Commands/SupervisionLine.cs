using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Configuration;
using Zyggy.Core.Health;
using Zyggy.Core.Registry;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

namespace Zyggy.Cli.Commands;

/// <summary>
/// Spec 63 ("The verbs (Central)"): Central's supervisor readiness as a verb sees it — the file's settings, a discovery scan with the real
/// <see cref="DiscoveryScanner"/> built for those settings (as <c>zyggy settings</c> checks a project), the owner's stop marker, then the
/// node's <c>/health</c> (<see cref="BusHost.HealthUrlVariable"/> honoured, loopback only). The causes are looked at in order and the later ones only when
/// the earlier ones do not hold, so a settings cause costs no scan or request it does not need. Rendering only; the check is Core's
/// <see cref="SupervisionReadiness.Check"/>.
/// </summary>
internal static class SupervisionLine
{
    /// <summary>The readiness on Central; <see langword="null"/> on any other machine (Central's settings are not visible there).</summary>
    public static async Task<SupervisionReadiness?> ReadAsync(NodeConfiguration configuration, IServiceProvider services, CliEnvironment environment, CancellationToken ct)
    {
        if (configuration.Machine != MachineName.Central)
        {
            return null;
        }

        SupervisionSettings settings = configuration.Supervision;
        if (!settings.Enabled || settings.Project is null)
        {
            return SupervisionReadiness.Check(settings.Enabled, settings.Project, [], stopped: false, health: null);
        }

        IReadOnlyList<string>? found = Scan(configuration, services, ct);
        SupervisionReadiness readiness = SupervisionReadiness.Check(true, settings.Project, found, SupervisionSwitch.IsStopped(configuration.EffectiveNodeDir), health: null);
        if (!readiness.IsReady)
        {
            return readiness;
        }

        return SupervisionReadiness.Check(true, settings.Project, found, stopped: false, await HealthAsync(services, environment, ct));
    }

    /// <summary>The line the verbs print first: <c>supervisor: ready in &lt;project&gt;</c> or <c>supervisor: cannot run: &lt;cause&gt; — &lt;remedy&gt;</c>.</summary>
    public static string Render(SupervisionReadiness readiness) =>
        readiness.IsReady ? "supervisor: " + readiness.Text : "supervisor: cannot run: " + readiness.Text + " — " + readiness.Remedy;

    /// <summary>Spec 63 (AC-6): the grant's refusal on a settings cause.</summary>
    public static string Refusal(SupervisionReadiness readiness) =>
        "zyggy: refused: supervision cannot run: " + readiness.Text + " — " + readiness.Remedy;

    /// <summary>Spec 63 (AC-7): the grant's warning on a runtime cause; the mandate is granted.</summary>
    public static string Warning(SupervisionReadiness readiness) =>
        "zyggy: warning: the supervisor cannot run now: " + readiness.Text + " — " + readiness.Remedy;

    /// <summary>Names only; a scan that fails is cause 3 with <c>(projects: scan failed)</c>.</summary>
    private static IReadOnlyList<string>? Scan(NodeConfiguration configuration, IServiceProvider services, CancellationToken ct)
    {
        try
        {
            return [.. services.GetRequiredService<DiscoveryScanner>().FindProjects(configuration.DevRoots, ct).Select(p => p.Name)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What <c>/health</c> says; a URL that is not loopback is never requested and counts as no node answering.</summary>
    private static async Task<SupervisionHealth> HealthAsync(IServiceProvider services, CliEnvironment environment, CancellationToken ct)
    {
        try
        {
            Uri url = environment.Get(BusHost.HealthUrlVariable) is { } text ? new Uri(text) : HealthClient.DefaultUrl;
            using var client = new HealthClient(url, services.GetRequiredService<TimeProvider>());
            return await client.ReadAsync(ct) is Reachable reachable
                ? new SupervisionHealth(true, reachable.Health.ClaudeAuthOk)
                : new SupervisionHealth(false, null);
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            return new SupervisionHealth(false, null);
        }
    }
}
