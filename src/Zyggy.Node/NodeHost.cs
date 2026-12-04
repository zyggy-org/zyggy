using System.Collections;
using System.Reflection;

using Microsoft.Extensions.Options;

using Serilog;
using Serilog.Events;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Health;
using Zyggy.Core.Jobs;
using Zyggy.Core.Memory;
using Zyggy.Core.Models;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Reminders;
using Zyggy.Core.Setup;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

namespace Zyggy.Node;

/// <summary>
/// The <c>zyggy-node</c> entry point (spec 07 Contracts → Hosting): parses <c>--version</c>/<c>--config</c>, reads <c>node.json</c>
/// (exit 3 on refusal, <c>signWith</c> mandatory), creates the log directory under the node directory (exit 6 when it cannot),
/// and builds the generic host: Serilog (daily rolling file + console, <c>tenant</c>/<c>machine</c> enriched), the Windows-service
/// and systemd lifetimes (no-ops outside a service manager), the host options, and the hosted services. Holds no state of its own.
/// </summary>
public static class NodeHost
{
    private const string ConfigOption = "--config";

    private const string VersionOption = "--version";

    /// <summary>Spec 61 slice 8: the node stops when the process that started it (the scheduled task's wrapper) ends.</summary>
    private const string ExitWithParentOption = "--exit-with-parent";

    /// <summary>Spec 61 slice 7: the test hook that moves <c>/health</c> off 4711 for a node run as a process by a test; never a <c>node.json</c> key.</summary>
    private const string HealthPortVariable = "ZYGGY_NODE_HEALTH_PORT";

    /// <summary>The job runner's body prefix for a model run refused for authentication (spec 06 report mapping: <c>claude_error: auth</c>).</summary>
    private static ReadOnlySpan<byte> AuthFailurePrefix => "claude_error: auth"u8;

    private const string OutputTemplate = "{utc} [{Level:u3}] {tenant} {machine} {phase} {jobId} {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// Runs the node to completion: <c>--version</c> prints the informational version and returns 0 without reading <c>node.json</c>;
    /// otherwise the host built by <see cref="Build"/> runs until <paramref name="cancellationToken"/> or the loop stops it, and the
    /// exit code is the one the loop decided (0 when it decided none). A <see cref="NodeStartupException"/> becomes one stderr line and its code.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="cancellationToken">Stops the host (the process-level SIGINT/SIGTERM handling is the generic host's own).</param>
    /// <param name="configure">Test hook (plan 07 A8): applied to the services after the production registrations.</param>
    /// <param name="environment">The environment <c>node.json</c>'s location and Central's pickup configuration are read from (plan 13 A6); <see langword="null"/> means the process environment.</param>
    /// <returns>The process exit code (<see cref="NodeExitCodes"/>).</returns>
    public static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken, Action<IServiceCollection>? configure = null, IReadOnlyDictionary<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Contains(VersionOption, StringComparer.Ordinal))
        {
            Console.Out.WriteLine(InformationalVersion());
            return NodeExitCodes.Ok;
        }

        IHost host;
        try
        {
            host = Build(args, configure, environment);
        }
        catch (NodeStartupException ex)
        {
            Console.Error.WriteLine(ex.ExitCode == NodeExitCodes.Configuration ? "zyggy-node: configuration error: " + ex.Message : "zyggy-node: " + ex.Message);
            return ex.ExitCode;
        }

        // RunAsync disposes the host when it returns; the exit state is a singleton resolved before that.
        NodeExitState exitState = host.Services.GetRequiredService<NodeExitState>();
        try
        {
            await host.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelled before the host had started: a normal stop.
        }

        return exitState.Code;
    }

    /// <summary>
    /// Builds the host for the <c>node.json</c> named by <c>--config</c>, then <c>ZYGGY_NODE_JSON</c>, then the per-user default.
    /// Nothing of the command line reaches <c>IConfiguration</c>; <c>node.json</c> is the single configuration file (§10).
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="configure">Test hook (plan 07 A8): applied to the services after the production registrations.</param>
    /// <param name="environment">The environment <c>node.json</c>'s location and Central's pickup configuration are read from (plan 13 A6); <see langword="null"/> means the process environment.</param>
    /// <returns>The built, not yet started host.</returns>
    /// <exception cref="NodeStartupException">A refused <c>node.json</c>, a missing <c>signWith</c> or an unknown argument (exit 3); a log directory that cannot be created (exit 6).</exception>
    public static IHost Build(string[] args, Action<IServiceCollection>? configure = null, IReadOnlyDictionary<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? configOption = ParseConfigOption(args);
        environment ??= ProcessEnvironment();
        string path = NodeConfigurationReader.ResolvePath(configOption, environment);
        NodeConfigurationResult result = NodeConfigurationReader.Read(path);
        if (!result.IsOk)
        {
            throw new NodeStartupException(NodeExitCodes.Configuration, result.ToString());
        }

        NodeConfiguration configuration = result.Configuration!;
        if (configuration.SignWith is null)
        {
            throw new NodeStartupException(NodeExitCodes.Configuration, "signWith missing: the node must sign its reports");
        }

        // Spec 13 (A13-8): only Central picks up, and it refuses to start without the drop-in's variables.
        PickupConfigurationResult? pickup = null;
        if (configuration.Machine == MachineName.Central)
        {
            pickup = PickupConfiguration.Load(environment, configuration);
            if (pickup.Error is { } detail)
            {
                throw new NodeStartupException(NodeExitCodes.Configuration, "pickup: " + detail);
            }

            // Deliverable 48 (AC-7): a recall.reach entry that leaves the principal through a link refuses the start.
            if (Core.Supervision.MemoryRequest.ReachStartError(configuration.RecallReach, pickup.Paths!.PrincipalDirectory) is { } reachError)
            {
                throw new NodeStartupException(NodeExitCodes.Configuration, reachError);
            }
        }

        string logDirectory = LogDirectory(configuration.EffectiveNodeDir);
        try
        {
            Directory.CreateDirectory(logDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new NodeStartupException(NodeExitCodes.Startup, $"cannot create the log directory {logDirectory}: {ex.Message}");
        }

        var options = new NodeHostOptions();
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [], DisableDefaults = true });
        builder.Logging.ClearProviders();
        Serilog.Core.Logger logger = CreateLogger(configuration, logDirectory);
        logger.ForContext<NodeHostMarker>().Debug("node.json read from {Path}", path);
        builder.Services.AddSerilog(logger, dispose: true);
        builder.Services.AddWindowsService();
        builder.Services.AddSystemd();
        builder.Services.Configure<HostOptions>(o =>
        {
            o.ShutdownTimeout = options.ShutdownTimeout;
            o.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.StopHost;
        });
        builder.Services.AddOptions<NodeHostOptions>();

        // Plan 14 A11: the discovery scanner publishes descriptions only with the secret patterns; their absence is no start-up refusal
        // (the scanner publishes names only and warns once).
        _ = builder.Services.AddSecretPatterns(environment);
        builder.Services.AddNodeServices(configuration);

        // Spec 61 slice 7: two test hooks, so a test can run this binary as a process (zyggy node stop ends a real node): /health on the
        // port in ZYGGY_NODE_HEALTH_PORT (a port only: the server binds loopback whatever the value), the doorbell at the bus API test hook
        // (Core's one reader, loopback URLs only). Neither is a node.json key; never a production override.
        if (environment.TryGetValue(HealthPortVariable, out string? portText)
            && int.TryParse(portText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int port)
            && port is > 0 and <= 65535)
        {
            builder.Services.Configure<NodeHostOptions>(o => o.HealthPort = port);
        }

        builder.Services.AddBusApiBaseTestHook(environment);

        // Spec 61 slice 8: the node records the model processes it starts (the CLI never registers this), and ends a killed node's
        // leftovers at start; with --exit-with-parent it stops when the process that started it ends.
        builder.Services.AddSingleton(sp => new ModelProcessRecords(
            ModelProcessRecords.DirectoryFor(configuration.EffectiveNodeDir, configuration.Tenant),
            sp.GetRequiredService<IOptions<ClaudeCodeOptions>>().Value.Path,
            OsProcessTable.Instance,
            sp.GetRequiredService<ILogger<ModelProcessRecords>>()));
        if (args.Contains(ExitWithParentOption, StringComparer.Ordinal))
        {
            builder.Services.AddSingleton<IHostedService>(sp => new ParentExitService(
                new ParentWatch(OsProcessTable.Instance, ParentProcess.Of, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<ParentWatch>>()),
                sp.GetRequiredService<IHostApplicationLifetime>()));
        }

        // Spec 55: the node looks at its own node.json while it runs and applies the five keys it may change without a restart.
        builder.Services.AddSettingsInUse(path);
        if (pickup is not null)
        {
            builder.Services.AddBusPickup(pickup);

            // Spec 17 (D1): Central's node service sweeps after its start-up pickup and every sweep.intervalMinutes; no other machine does.
            builder.Services.AddBusSweep();

            // Deliverable 18: Central's node wakes its supervisor after every pickup pass; supervision.enabled false means no wake.
            if (configuration.Supervision.Enabled)
            {
                builder.Services.AddSupervisorWake(pickup.Paths);
            }
            else
            {
                // Spec 63: no wake is registered, so the node says once at start why no supervisor run will ever start.
                logger.ForContext<NodeHostMarker>().Warning("supervisor: off, supervision.enabled is false");
            }

            // Spec 46 slice 6: Central's due check tells the owner of a due reminder through the owner mail of deliverable 18 (INotifier,
            // registered by AddBusPickup when Central has an M365 instance); reminders.enabled false means no check at all. Slice 9: with
            // followups.enabled the same timer runs the follow-up check (locate the sent copy, find its NDR, tell the owner).
            if (configuration.Reminders.Enabled)
            {
                IReadOnlyDictionary<string, string?> reminderEnvironment = environment;
                TimeOnly dayNotifyAt = configuration.Reminders.DayNotifyAt;
                FollowUpSettings followUps = configuration.FollowUps;
                builder.Services.AddSingleton<IHostedService>(sp => new ReminderNoticeTimer(
                    sp.GetService<INotifier>() is { } notifier
                        ? new ReminderDueNotices(
                            notifier,
                            sp.GetRequiredService<TimeProvider>(),
                            reminderEnvironment,
                            TimeZoneInfo.FindSystemTimeZoneById,
                            dayNotifyAt,
                            sp.GetRequiredService<ILogger<ReminderDueNotices>>())
                        : null,
                    sp.GetRequiredService<TimeProvider>(),
                    sp.GetRequiredService<ILogger<ReminderNoticeTimer>>(),
                    followUps.Enabled && sp.GetService<INotifier>() is { } owner ? () => OpenFollowUps(sp, owner, reminderEnvironment, followUps) : null));
            }
        }
        builder.Services.AddJobDispatcher();
        builder.Services.AddSingleton<NodeExitState>();
        builder.Services.AddSingleton<NodeStatus>();
        // Spec 15: the zyggy-core checkout whose commit /health reports — `agentCore.path`, else the checkout `zyggy setup` makes.
        string agentCorePath = configuration.AgentCore.Path ?? SetupPaths.DefaultCorePath(environment);
        builder.Services.AddSingleton(sp => new AgentCoreCommit(
            new GitClient(sp.GetRequiredService<IProcessRunner>(), new GitClientOptions(), sp.GetRequiredService<TimeProvider>()),
            agentCorePath,
            sp.GetRequiredService<IOptions<DiscoveryOptions>>().Value.Interval,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<AgentCoreCommit>>()));
        builder.Services.AddSingleton<HealthServer>();
        builder.Services.AddSingleton<ClaudeAuthProbe>();
        // The runner's handler, decorated: a run that failed with an authentication error asks the login probe to look again (spec 07 ex-Q3).
        builder.Services.AddSingleton<JobHandler>(sp =>
        {
            JobRunner runner = sp.GetRequiredService<JobRunner>();
            ClaudeAuthProbe probe = sp.GetRequiredService<ClaudeAuthProbe>();
            return async (job, ct) =>
            {
                JobReply reply = await runner.RunAsync(job, ct).ConfigureAwait(false);
                if (reply.Status == ReportStatus.Failed && reply.Body.Span.StartsWith(AuthFailurePrefix))
                {
                    probe.RequestProbe();
                }

                return reply;
            };
        });
        // The loop's constructor takes internal types, so the container cannot discover it; the factory resolves them (test hooks registered later still win).
        builder.Services.AddSingleton<IHostedService>(sp => new PollLoop(
            sp.GetRequiredService<BusListener>(),
            sp.GetRequiredService<PollModeSelector>(),
            sp.GetRequiredService<NodeStatus>(),
            sp.GetRequiredService<NodeExitState>(),
            sp.GetRequiredService<IHostApplicationLifetime>(),
            configuration,
            sp.GetRequiredService<HealthServer>(),
            sp.GetRequiredService<ClaudeAuthProbe>(),
            sp.GetRequiredService<DiscoveryLoop>(),
            sp.GetRequiredService<ILogger<PollLoop>>(),
            sp.GetService<ModelProcessRecords>()));
        // Spec 14: registered after the loop, which awaits its first scan before admitting any job (plan A1).
        builder.Services.AddSingleton<IHostedService>(sp => new DiscoveryTimer(
            sp.GetRequiredService<DiscoveryLoop>(),
            sp.GetRequiredService<AgentCoreCommit>(),
            sp.GetRequiredService<SettingsInUse>(),
            sp.GetRequiredService<NodeStatus>(),
            sp.GetRequiredService<HealthServer>(),
            sp.GetRequiredService<PollOptions>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<JobRunner>()));
        configure?.Invoke(builder.Services);
        return builder.Build();
    }

    /// <summary>The informational version of this binary without build metadata (<c>1.2.3-alpha.4</c>, never the <c>+sha</c> part).</summary>
    /// <returns>The version text.</returns>
    public static string InformationalVersion() =>
        typeof(NodeHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>The one place the log directory is derived from the node directory (§11: <c>&lt;nodeDir&gt;/logs/</c>).</summary>
    internal static string LogDirectory(string nodeDir) => Path.GetFullPath(Path.Join(nodeDir, "logs"));

    /// <summary>
    /// Spec 46 slice 9: Central's follow-up check over the instance's read-only Graph reader (metadata GETs only) and the owner mail; a
    /// reader that does not open is the reason there is no check yet.
    /// </summary>
    private static (FollowUpBounceCheck? Check, string? Error) OpenFollowUps(
        IServiceProvider sp, INotifier owner, IReadOnlyDictionary<string, string?> environment, FollowUpSettings settings)
    {
        TimeProvider clock = sp.GetRequiredService<TimeProvider>();
        (Core.M365.Graph.IGraphReader? reader, string? error) = Core.Bus.ServiceCollectionExtensions.OpenGraphReader(
            environment, clock, sp.GetRequiredService<IProcessRunner>(), sp.GetRequiredService<ItemDriveOptions>());
        return reader is null
            ? (null, error)
            : (new FollowUpBounceCheck(reader, owner, clock, environment, TimeZoneInfo.FindSystemTimeZoneById, settings, sp.GetRequiredService<ILogger<FollowUpBounceCheck>>()), null);
    }

    private static Serilog.Core.Logger CreateLogger(NodeConfiguration configuration, string logDirectory) =>
        new LoggerConfiguration()
            .MinimumLevel.Is(configuration.Log.ToLogLevel() switch
            {
                LogLevel.Debug => LogEventLevel.Debug,
                LogLevel.Warning => LogEventLevel.Warning,
                LogLevel.Error => LogEventLevel.Error,
                _ => LogEventLevel.Information,
            })
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            // The hosting infrastructure's own failure line duplicates the loop's "refusing to start" (the nested health host, spec 07 A2).
            .MinimumLevel.Override("Microsoft.Extensions.Hosting", LogEventLevel.Fatal)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.With<UtcTimestampEnricher>()
            .Enrich.WithProperty("tenant", configuration.Tenant.Value)
            .Enrich.WithProperty("machine", configuration.Machine.Value)
            .WriteTo.File(
                Path.Join(logDirectory, "zyggy-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: false,
                outputTemplate: OutputTemplate)
            .WriteTo.Console(outputTemplate: OutputTemplate)
            .CreateLogger();

    /// <summary>The category of the host's own Serilog lines (<c>Zyggy.Node.NodeHost</c>); a static class cannot be a type argument.</summary>
    private sealed class NodeHostMarker;

    private static string? ParseConfigOption(string[] args)
    {
        string? value = null;
        for (var i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, ConfigOption, StringComparison.Ordinal))
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new NodeStartupException(NodeExitCodes.Configuration, "--config: path missing");
                }

                value = args[++i];
            }
            else if (string.Equals(arg, ExitWithParentOption, StringComparison.Ordinal))
            {
                // Spec 61 slice 8: read by Build; no value.
            }
            else if (arg.StartsWith(ConfigOption + "=", StringComparison.Ordinal))
            {
                value = arg[(ConfigOption.Length + 1)..];
            }
            else
            {
                throw new NodeStartupException(NodeExitCodes.Configuration, "unknown argument: " + arg);
            }
        }

        return value;
    }

    private static Dictionary<string, string?> ProcessEnvironment()
    {
        var variables = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            variables[(string)entry.Key] = entry.Value as string;
        }

        return variables;
    }
}
