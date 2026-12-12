using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Git;
using Zyggy.Core.Models;
using Zyggy.Core.Policy;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;

namespace Zyggy.Core.Jobs;

/// <summary>Registers the job runner of <c>Zyggy.Core</c> (founding spec §6) as the bus listener's <see cref="JobHandler"/>.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the singleton <see cref="JobRunner"/> and its <see cref="JobRunner.RunAsync"/> as the <see cref="JobHandler"/>.
    /// Requires an <see cref="IModelRunner"/>, an <see cref="IPolicySource"/> and an <see cref="IProcessRunner"/> — resolving throws
    /// without them, there is no hidden default; registers <see cref="TimeProvider.System"/> when no clock is registered. The runner
    /// gets its own identity-less git client (for <c>rev-parse</c> only), so this and <c>AddGitHubBus</c> may be called in either order.
    /// When <see cref="JobRunnerOptions.NodeDir"/> is left unset, a registered <see cref="NodeConfiguration"/>'s <c>nodeDir</c> fills it.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional configuration; production leaves the test-only options empty.</param>
    /// <returns><paramref name="services"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is null.</exception>
    public static IServiceCollection AddJobRunner(this IServiceCollection services, Action<JobRunnerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = services.AddOptions<JobRunnerOptions>();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        options.PostConfigure<IServiceProvider>((o, sp) =>
        {
            o.NodeDir ??= sp.GetService<NodeConfiguration>()?.NodeDir;
            o.BusCheckout ??= sp.GetService<NodeConfiguration>()?.Bus.LocalPath;
        });
        services.TryAddSingleton(TimeProvider.System);

        // Spec 61 slice 5: the withdrawal signal the listener raises and the runner reads, one per node.
        services.TryAddSingleton<RunWithdrawals>();

        // Deliverable 65: the live runs' facts the runner feeds and the listener publishes, one per node, under supervision.enabled and
        // supervision.progressMinutes of the registered node.json (the defaults without one). Slice 3: the job's lines pass the registered
        // secret patterns (the Node host calls AddSecretPatterns); without them no line is kept.
        services.TryAddSingleton(sp =>
        {
            SupervisionSettings? supervision = sp.GetService<NodeConfiguration>()?.Supervision;
            return new RunProgress(
                sp.GetRequiredService<TimeProvider>(),
                supervision?.Enabled ?? true,
                supervision?.ProgressMinutes ?? 2,
                sp.GetService<Memory.SecretPatterns>(),
                new Git.GitClient(sp.GetRequiredService<IProcessRunner>(), new GitClientOptions(), sp.GetRequiredService<TimeProvider>()));
        });
        services.AddSingleton(sp =>
        {
            var clock = sp.GetRequiredService<TimeProvider>();
            return new JobRunner(
                sp.GetRequiredService<IModelRunner>(),
                sp.GetRequiredService<IPolicySource>(),
                new GitClient(sp.GetRequiredService<IProcessRunner>(), new GitClientOptions(), clock),
                sp.GetRequiredService<IProcessRunner>(),
                sp.GetService<RegistrySnapshot>() ?? new RegistrySnapshot(),
                sp.GetRequiredService<IOptions<JobRunnerOptions>>(),
                clock,
                sp.GetService<ILoggerFactory>()?.CreateLogger<JobRunner>() ?? NullLogger<JobRunner>.Instance,
                sp.GetRequiredService<RunWithdrawals>(),
                sp.GetRequiredService<RunProgress>());
        });
        services.AddSingleton<JobHandler>(sp => sp.GetRequiredService<JobRunner>().RunAsync);
        return services;
    }

    /// <summary>
    /// Registers the singleton <see cref="JobDispatcher"/> (§6 admission rules), its rules as the listener's <see cref="JobGate"/>, and the
    /// <see cref="PollModeSelector"/> derived from the node's <c>workHours</c> (spec 07, plan A6). Requires an <see cref="IPolicySource"/>
    /// and, for the selector, a <see cref="NodeConfiguration"/> — resolving throws without them; registers <see cref="TimeProvider.System"/>
    /// when no clock is registered. Called by the Node host only; the probe verbs keep admit-all and <see cref="PollMode.Active"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns><paramref name="services"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is null.</exception>
    public static IServiceCollection AddJobDispatcher(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(sp => new JobDispatcher(
            sp.GetRequiredService<IPolicySource>(),
            sp.GetService<RegistrySnapshot>() ?? new RegistrySnapshot(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<ILoggerFactory>()?.CreateLogger<JobDispatcher>() ?? NullLogger<JobDispatcher>.Instance));
        services.AddSingleton<JobGate>(sp => sp.GetRequiredService<JobDispatcher>().AsGate());
        services.AddSingleton<PollModeSelector>(sp => WorkHours.ModeSelector(WorkHours.FromSettings(sp.GetRequiredService<NodeConfiguration>().WorkHours)));
        return services;
    }
}
