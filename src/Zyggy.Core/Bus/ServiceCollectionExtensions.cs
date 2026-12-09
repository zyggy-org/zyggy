using System.Net;
using System.Reflection;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Zyggy.Core.Brief;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Jobs;
using Zyggy.Core.M365;
using Zyggy.Core.M365.Graph;
using Zyggy.Core.Memory;
using Zyggy.Core.Models;
using Zyggy.Core.Policy;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Secrets;
using Zyggy.Core.Supervision;

namespace Zyggy.Core.Bus;

/// <summary>Registers the bus layer of <c>Zyggy.Core</c> (founding spec §5, §9).</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers Central's <see cref="BusPickup"/> (spec 13) over the registered <see cref="BusRepository"/> and envelope signer,
    /// writing into the memory inbox <paramref name="configuration"/> names. Only Central's node calls this.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">A loaded pickup configuration.</param>
    /// <returns><paramref name="services"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="configuration"/> carries an error.</exception>
    public static IServiceCollection AddBusPickup(this IServiceCollection services, PickupConfigurationResult configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.Paths is not { } paths || configuration.Zone is not { } zone || configuration.Patterns is not { } patterns)
        {
            throw new ArgumentException("The pickup configuration did not load: " + configuration.Error, nameof(configuration));
        }

        services.TryAddSingleton(new ItemDriveOptions());

        // Deliverable 18 ("Mail", "Record"): with an M365 instance, Central's node mails the owner through Graph — the edge opened on the
        // first send — and hands its decisions to the morning brief in the brief directory. Without one, neither exists.
        if (configuration.Environment is { } instance
            && instance.TryGetValue("ZYGGY_INSTANCE_DIR", out string? instanceDir) && !string.IsNullOrEmpty(instanceDir))
        {
            services.TryAddSingleton(new OwnerViewPaths(new BriefPaths(instance).Decided));
            services.TryAddSingleton<INotifier>(sp =>
            {
                TimeProvider clock = sp.GetRequiredService<TimeProvider>();
                IProcessRunner processes = sp.GetRequiredService<IProcessRunner>();
                ItemDriveOptions driveOptions = sp.GetRequiredService<ItemDriveOptions>();
                return new LazyNotifier(() => OpenMail(instance, clock, processes, driveOptions));
            });
        }

        services.TryAddSingleton(sp =>
        {
            ILogger<BusPickup> log = sp.GetService<ILoggerFactory>()?.CreateLogger<BusPickup>() ?? NullLogger<BusPickup>.Instance;
            TimeProvider clock = sp.GetRequiredService<TimeProvider>();

            // Spec 41 (plan A8): the item path's one archive writer, over the pickup's memory paths; absent when archive.json did not load.
            ItemFiler? items = null;
            ItemDriveFetcher? drive = null;
            if (configuration.Archive is { } archive && configuration.Environment is { } environment)
            {
                IProcessRunner processes = sp.GetRequiredService<IProcessRunner>();
                var publisher = new MemoryPublisher(new GitClient(processes, new GitClientOptions(), clock));
                var service = new ArchiveService(paths, zone, clock, patterns, archive, SourceDenyList.Build(environment, archive, paths), publisher, paths.RootDirectory);
                items = new ItemFiler(service, archive);

                // Spec 41 (plan A13): the read-only Graph reader for OneDrive-route items, built once on first use from the node's environment.
                ItemDriveOptions driveOptions = sp.GetRequiredService<ItemDriveOptions>();
                var graph = new Lazy<(IGraphReader? Reader, string? Error)>(() => OpenGraphReader(environment, clock, processes, driveOptions));
                drive = new ItemDriveFetcher(() => graph.Value, archive, clock, log);
            }

            return new BusPickup(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                new PickupInbox(paths, zone, clock),
                patterns,
                log,
                sp.GetService<KeyId>(),
                items,
                configuration.ArchiveError ?? (items is null ? "archive configuration missing (ZYGGY_INSTANCE_DIR not set)" : null),
                drive);
        });
        return services;
    }

    /// <summary>
    /// Registers Central's <see cref="BusSweep"/> (spec 17) over the registered <see cref="BusRepository"/>, envelope signer and
    /// <see cref="NodeConfiguration"/>: Central signs what it writes with <c>signWith</c>, and a claim that names no <c>timeout_minutes</c>
    /// gets <c>claude.defaultTimeoutMinutes</c>. Only Central calls this (the verb on demand, the node service on its interval).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns><paramref name="services"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is null.</exception>
    public static IServiceCollection AddBusSweep(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(sp =>
        {
            NodeConfiguration node = sp.GetRequiredService<NodeConfiguration>();
            ILogger<BusSweep> log = sp.GetService<ILoggerFactory>()?.CreateLogger<BusSweep>() ?? NullLogger<BusSweep>.Instance;
            return new BusSweep(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                new SweepOptions(node.SignWith, node.Claude.DefaultTimeoutMinutes),
                log);
        });
        return services;
    }

    /// <summary>
    /// Registers Central's supervisor wake (deliverable 18, "The supervisor run") over the registered bus, <see cref="IModelRunner"/>,
    /// <see cref="IPolicySource"/>, <see cref="IProcessRunner"/> and <see cref="NodeConfiguration"/>: after every pickup pass the
    /// listener lets it write the decisions that need no model and start at most one supervisor run in <c>supervision.project</c>.
    /// Only Central's node calls this.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="memory">The memory paths of Central's pickup: a memory question (deliverable 48) is answered from them; <see langword="null"/>: none is.</param>
    /// <returns><paramref name="services"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is null.</exception>
    public static IServiceCollection AddSupervisorWake(this IServiceCollection services, MemoryPaths? memory = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<JobRunnerOptions>();
        services.TryAddSingleton(sp =>
        {
            NodeConfiguration node = sp.GetRequiredService<NodeConfiguration>();
            JobRunnerOptions runs = sp.GetRequiredService<IOptions<JobRunnerOptions>>().Value;
            ILogger<SupervisorWake> log = sp.GetService<ILoggerFactory>()?.CreateLogger<SupervisorWake>() ?? NullLogger<SupervisorWake>.Instance;
            string nodeDir = runs.NodeDir ?? node.EffectiveNodeDir;
            OwnerMailOptions mail = sp.GetService<IOptions<OwnerMailOptions>>()?.Value ?? new OwnerMailOptions();
            OwnerNotifier? owner = sp.GetService<INotifier>() is { } notifier
                ? new OwnerNotifier(
                    notifier,
                    sp.GetRequiredService<TimeProvider>(),
                    Path.Join(nodeDir, "owner-mail.json"),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<OwnerNotifier>() ?? NullLogger<OwnerNotifier>.Instance,
                    mail)
                : null;
            return new SupervisorWake(
                sp.GetRequiredService<BusInventory>(),
                sp.GetRequiredService<DecisionWriter>(),
                sp.GetRequiredService<IModelRunner>(),
                sp.GetRequiredService<IPolicySource>(),
                sp.GetRequiredService<IProcessRunner>(),
                sp.GetService<RegistrySnapshot>() ?? new RegistrySnapshot(),
                sp.GetRequiredService<BusRepository>().Me,
                new SupervisorWakeOptions(
                    node.Supervision.Project,
                    node.Supervision.RunsPerHour,
                    node.Supervision.WorkMachines,
                    node.Supervision.OutboundPaths,
                    sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value.CheckoutRoot ?? throw Missing(nameof(GitHubBusOptions.CheckoutRoot)),
                    nodeDir,
                    runs.HookExecutable ?? TranscriptPaths.DefaultHookExecutable(),
                    runs.ModelEnvironment,
                    runs.TimeoutOverride)
                {
                    RecallReach = node.RecallReach,
                    PrincipalDirectory = memory?.PrincipalDirectory,
                    SilentMinutes = node.Supervision.SilentMinutes,
                },
                sp.GetRequiredService<TimeProvider>(),
                log,
                sp.GetRequiredService<SettingsInUse>(),
                owner,
                sp.GetService<OwnerViewPaths>()?.DecidedFile,
                mail);
        });
        services.TryAddSettingsInUse();
        return services;
    }

    /// <summary>
    /// Spec 41 (plan A13, A14; founding spec §8 Graph-certificate row as amended by W41-12): the instance's M365 session and its Graph
    /// reader with no throttling retries — the key read only by <see cref="GraphTokenClient"/>; the drive writer is never taken from the
    /// parts. A load error is the "not configured" detail.
    /// </summary>
    /// <summary>
    /// Deliverable 18 (D7; founding spec §8 m365 rule as amended): the owner mail over the instance's M365 session — the key read only by
    /// <see cref="GraphTokenClient"/>, no throttling retries, the recipient the instance's own mailbox. A load error is the reason the send fails.
    /// </summary>
    private static (INotifier? Notifier, string? Error) OpenMail(
        IReadOnlyDictionary<string, string?> environment, TimeProvider clock, IProcessRunner processes, ItemDriveOptions options)
    {
        var context = new M365VerbContext(environment, clock, TimeZoneInfo.FindSystemTimeZoneById, processes, options.GraphHandlerFactory?.Invoke(), options.CheckKeyOwnership);
        (M365Session? session, _, string? error) = M365Session.Load(context, baseOnly: false);
        if (session is null)
        {
            return (null, error ?? "the M365 configuration did not load");
        }

        GraphParts parts = session.CreateGraph(context, retries: 0);
        return (new MailNotifier(parts.Tokens, parts.Http, session.Configuration.Mailbox), null);
    }

    /// <summary>
    /// The instance's read-only Graph reader (spec 41 A13; spec 46 slice 9 for the node's follow-up check), no throttling retries; a load
    /// error is the reason it is absent.
    /// </summary>
    internal static (IGraphReader? Reader, string? Error) OpenGraphReader(
        IReadOnlyDictionary<string, string?> environment, TimeProvider clock, IProcessRunner processes, ItemDriveOptions options)
    {
        var context = new M365VerbContext(environment, clock, TimeZoneInfo.FindSystemTimeZoneById, processes, options.GraphHandlerFactory?.Invoke(), options.CheckKeyOwnership);
        (M365Session? session, _, string? error) = M365Session.Load(context, baseOnly: false);
        return session is null ? (null, error ?? "the M365 configuration did not load") : (session.CreateGraph(context, retries: 0).Reader, null);
    }

    /// <summary>
    /// Registers the GitHub implementation of <see cref="IBusProvider"/>, the git client with this machine's commit identity
    /// (<c>zyggy (&lt;machine&gt;) &lt;machine&gt;@zyggy.org</c>, §5) and the <see cref="BusRepository"/> as singletons. Requires
    /// <see cref="ISecretStore"/>, <see cref="IProcessRunner"/>, <see cref="TimeProvider"/> and the envelope signer to be
    /// registered, and <see cref="GitHubBusOptions.Remote"/>, <see cref="GitHubBusOptions.Identity"/> and
    /// <see cref="GitHubBusOptions.CheckoutRoot"/> to be set — there is no hidden default.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">The options; normally filled from <c>node.json</c>.</param>
    /// <returns><paramref name="services"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is null.</exception>
    public static IServiceCollection AddGitHubBus(this IServiceCollection services, Action<GitHubBusOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<GitHubBusOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddSingleton(sp =>
        {
            GitHubBusOptions options = sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value;
            BusIdentity identity = options.Identity ?? throw Missing(nameof(GitHubBusOptions.Identity));
            var gitOptions = new GitClientOptions
            {
                Identity = new GitIdentity("zyggy (" + identity.Machine.Value + ")", identity.Machine.Value + "@zyggy.org"),
                Environment = options.GitEnvironment ?? new Dictionary<string, string?>(),
            };
            return new GitClient(sp.GetRequiredService<IProcessRunner>(), gitOptions, sp.GetRequiredService<TimeProvider>());
        });
        services.TryAddSingleton(sp =>
        {
            GitHubBusOptions options = sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value;
            BusIdentity identity = options.Identity ?? throw Missing(nameof(GitHubBusOptions.Identity));
            string checkoutRoot = options.CheckoutRoot ?? throw Missing(nameof(GitHubBusOptions.CheckoutRoot));
            ILogger<BusRepository> log = sp.GetService<ILoggerFactory>()?.CreateLogger<BusRepository>() ?? NullLogger<BusRepository>.Instance;
            return new BusRepository(
                sp.GetRequiredService<GitClient>(),
                sp.GetRequiredService<IBusProvider>(),
                identity,
                checkoutRoot,
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<TimeProvider>(),
                options.Jitter ?? Random.Shared.NextDouble,
                log);
        });
        services.TryAddSingleton(sp =>
        {
            GitHubBusOptions options = sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value;
            string checkoutRoot = options.CheckoutRoot ?? throw Missing(nameof(GitHubBusOptions.CheckoutRoot));
            ILogger<Probe.ReachabilityCheck> log = sp.GetService<ILoggerFactory>()?.CreateLogger<Probe.ReachabilityCheck>() ?? NullLogger<Probe.ReachabilityCheck>.Instance;
            return new Probe.ReachabilityCheck(sp.GetRequiredService<IBusProvider>(), sp.GetRequiredService<GitClient>(), checkoutRoot, log);
        });
        services.TryAddTransient(sp =>
        {
            GitHubBusOptions options = sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value;
            ILogger<BusListener> log = sp.GetService<ILoggerFactory>()?.CreateLogger<BusListener>() ?? NullLogger<BusListener>.Instance;
            BusIdentity identity = options.Identity ?? throw Missing(nameof(GitHubBusOptions.Identity));
            string? nodeDir = sp.GetService<IOptions<JobRunnerOptions>>()?.Value.NodeDir ?? sp.GetService<NodeConfiguration>()?.EffectiveNodeDir;
            return new BusListener(
                sp.GetRequiredService<IBusProvider>(),
                sp.GetRequiredService<BusRepository>(),
                sp.GetService<PollOptions>() ?? PollOptions.Default,
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetService<Random>() ?? Random.Shared,
                sp.GetRequiredService<JobHandler>(),
                log,
                sp.GetService<JobGate>(),
                sp.GetService<BusPickup>(),
                sp.GetService<BusSweep>(),
                SweepInterval(sp))
            {
                Mandates = new MandateIntake(
                    sp.GetRequiredService<BusInventory>(),
                    identity.Machine,
                    sp.GetService<NodeConfiguration>()?.Supervision.Enabled ?? true,
                    sp.GetRequiredService<TimeProvider>(),
                    log,
                    nodeDir),
                Wake = sp.GetService<SupervisorWake>(),
                Kept = string.IsNullOrEmpty(nodeDir) ? null : new KeptReports(nodeDir, identity.Tenant),
                Done = string.IsNullOrEmpty(nodeDir) ? null : new ReportedDone(nodeDir, identity.Tenant),
                Running = string.IsNullOrEmpty(nodeDir) ? null : new RunningJobs(nodeDir, identity.Tenant),
                Withdrawals = sp.GetService<RunWithdrawals>(),
                Progress = sp.GetService<RunProgress>(),
                // Spec 61 §5: only the job runner's listener (the node) cleans its leftover worktrees.
                Leftovers = string.IsNullOrEmpty(nodeDir) || sp.GetService<RunWithdrawals>() is null
                    ? null
                    : new LeftoverWorktrees(
                        sp.GetRequiredService<GitClient>(),
                        nodeDir,
                        identity.Tenant,
                        new GitIdentity("zyggy (" + identity.Machine.Value + ")", identity.Machine.Value + "@zyggy.org"),
                        sp.GetService<ILoggerFactory>()?.CreateLogger<LeftoverWorktrees>() ?? NullLogger<LeftoverWorktrees>.Instance),
                Owner = new ListenerOwner(
                    options.CheckoutRoot ?? throw Missing(nameof(GitHubBusOptions.CheckoutRoot)),
                    sp.GetRequiredService<IProcessTable>(),
                    options.Version ?? InformationalVersion(),
                    sp.GetRequiredService<TimeProvider>()),
            };
        });
        // Spec 61 §4: the process table zyggy status and zyggy node stop check the listener against; tests substitute it.
        services.TryAddSingleton<IProcessTable>(OsProcessTable.Instance);
        // Deliverable 08: the sender side. Resolving without a registered KeyId throws (the verb checks signWith first, as probe send does).
        services.TryAddSingleton(sp =>
        {
            ILogger<JobSubmitter> log = sp.GetService<ILoggerFactory>()?.CreateLogger<JobSubmitter>() ?? NullLogger<JobSubmitter>.Instance;
            return new JobSubmitter(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        // Spec 61 slice 5: the sender side of `zyggy withdraw`. Resolving without a registered KeyId throws (the verb checks signWith first).
        services.TryAddSingleton(sp => new JobWithdrawer(
            sp.GetRequiredService<BusRepository>(),
            sp.GetRequiredService<BusInventory>(),
            sp.GetRequiredService<EnvelopeSigner>(),
            sp.GetRequiredService<KeyId>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<ILoggerFactory>()?.CreateLogger<JobWithdrawer>() ?? NullLogger<JobWithdrawer>.Instance));
        // Deliverable 12: the context sender. Resolving without a KeyId or the secret patterns throws (the verb checks both first — fail closed).
        services.TryAddSingleton(sp =>
        {
            ILogger<ContextSubmitter> log = sp.GetService<ILoggerFactory>()?.CreateLogger<ContextSubmitter>() ?? NullLogger<ContextSubmitter>.Instance;
            return new ContextSubmitter(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<SecretPatterns>(),
                sp.GetService<ContextEnvelopeOptions>() ?? new ContextEnvelopeOptions(),
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        // Deliverable 18: the status sender of the session hooks. Resolving without a KeyId or the secret patterns throws (the hook reports it and writes nothing).
        services.TryAddSingleton(sp =>
        {
            ILogger<WorkStatusPublisher> log = sp.GetService<ILoggerFactory>()?.CreateLogger<WorkStatusPublisher>() ?? NullLogger<WorkStatusPublisher>.Instance;
            SupervisionSettings supervision = sp.GetRequiredService<NodeConfiguration>().Supervision;
            return new WorkStatusPublisher(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<SecretPatterns>(),
                new WorkStatusOptions(supervision.Detail, supervision.Enabled),
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        // Deliverable 18: the question and decision senders. Resolving without a KeyId or the secret patterns throws (the verbs check both first — fail closed).
        services.TryAddSingleton(sp =>
        {
            ILogger<QuestionAsker> log = sp.GetService<ILoggerFactory>()?.CreateLogger<QuestionAsker>() ?? NullLogger<QuestionAsker>.Instance;
            return new QuestionAsker(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<SecretPatterns>(),
                sp.GetRequiredService<NodeConfiguration>().Supervision.Enabled,
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        services.TryAddSingleton(sp =>
        {
            ILogger<DecisionWriter> log = sp.GetService<ILoggerFactory>()?.CreateLogger<DecisionWriter>() ?? NullLogger<DecisionWriter>.Instance;
            return new DecisionWriter(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<SecretPatterns>(),
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        // Deliverable 18: the owner's grant and revoke, and Central's submit under a mandate. Resolving without a KeyId throws (the verbs check signWith first).
        services.TryAddSingleton(sp =>
        {
            ILogger<MandateGranter> log = sp.GetService<ILoggerFactory>()?.CreateLogger<MandateGranter>() ?? NullLogger<MandateGranter>.Instance;
            return new MandateGranter(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<BusInventory>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<TimeProvider>(),
                log,
                OriginBranchCheckOf(sp));
        });
        services.TryAddSingleton(sp =>
        {
            ILogger<MandateSubmission> log = sp.GetService<ILoggerFactory>()?.CreateLogger<MandateSubmission>() ?? NullLogger<MandateSubmission>.Instance;
            return new MandateSubmission(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<BusInventory>(),
                sp.GetRequiredService<JobSubmitter>(),
                sp.GetRequiredService<NodeConfiguration>().Supervision.WorkMachines,
                sp.GetRequiredService<TimeProvider>(),
                log,
                OriginBranchCheckOf(sp));
        });
        // Deliverable 48: Central's problem intake and register. Resolving without the secret patterns throws (the verb registers them first — fail closed).
        services.TryAddSingleton(sp => new Problems.ProblemIntake(sp.GetRequiredService<NodeConfiguration>(), sp.GetRequiredService<SecretPatterns>()));
        services.TryAddSingleton(sp => new Problems.ProblemRegister(sp.GetRequiredService<NodeConfiguration>(), sp.GetRequiredService<TimeProvider>()));

        // Deliverable 41: the item sender. Resolving without a KeyId, the secret patterns or ItemSubmitterOptions throws (the verb registers them first — fail closed).
        services.TryAddSingleton(sp =>
        {
            ILogger<ItemSubmitter> log = sp.GetService<ILoggerFactory>()?.CreateLogger<ItemSubmitter>() ?? NullLogger<ItemSubmitter>.Instance;
            NodeConfiguration node = sp.GetRequiredService<NodeConfiguration>();
            ItemSubmitterOptions options = sp.GetRequiredService<ItemSubmitterOptions>();
            return new ItemSubmitter(
                sp.GetRequiredService<BusRepository>(),
                sp.GetRequiredService<EnvelopeSigner>(),
                sp.GetRequiredService<KeyId>(),
                sp.GetRequiredService<SecretPatterns>(),
                node,
                SourceDenyList.ForNode(options.Environment, node, options.NodeJsonPath),
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        // Deliverable 12: the SessionEnd flush over the spool and the context sender.
        services.TryAddSingleton(sp =>
        {
            ILogger<ContextFlusher> log = sp.GetService<ILoggerFactory>()?.CreateLogger<ContextFlusher>() ?? NullLogger<ContextFlusher>.Instance;
            return new ContextFlusher(
                sp.GetRequiredService<ContextSpool>(),
                sp.GetRequiredService<ContextSubmitter>(),
                sp.GetRequiredService<SecretPatterns>(),
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        // Deliverable 08: the read side of `zyggy status` over the same checkout.
        services.TryAddSingleton(sp =>
        {
            GitHubBusOptions options = sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value;
            string checkoutRoot = options.CheckoutRoot ?? throw Missing(nameof(GitHubBusOptions.CheckoutRoot));
            ILogger<BusInventory> log = sp.GetService<ILoggerFactory>()?.CreateLogger<BusInventory>() ?? NullLogger<BusInventory>.Instance;
            return new BusInventory(sp.GetRequiredService<BusRepository>(), checkoutRoot, sp.GetRequiredService<EnvelopeSigner>(), sp.GetRequiredService<TimeProvider>(), log);
        });
        services.TryAddSingleton(sp =>
        {
            GitHubBusOptions options = sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value;
            string checkoutRoot = options.CheckoutRoot ?? throw Missing(nameof(GitHubBusOptions.CheckoutRoot));
            ILogger<BusAuditor> log = sp.GetService<ILoggerFactory>()?.CreateLogger<BusAuditor>() ?? NullLogger<BusAuditor>.Instance;
            return new BusAuditor(sp.GetRequiredService<BusRepository>(), checkoutRoot, sp.GetRequiredService<EnvelopeSigner>(), sp.GetRequiredService<TimeProvider>(), log);
        });
        services.TryAddSingleton<IBusProvider>(sp =>
        {
            GitHubBusOptions options = sp.GetRequiredService<IOptions<GitHubBusOptions>>().Value;
            BusRemote remote = options.Remote ?? throw Missing(nameof(GitHubBusOptions.Remote));
            BusIdentity identity = options.Identity ?? throw Missing(nameof(GitHubBusOptions.Identity));
            string checkoutRoot = options.CheckoutRoot ?? throw Missing(nameof(GitHubBusOptions.CheckoutRoot));
            ILogger<GitHubBusProvider> log = sp.GetService<ILoggerFactory>()?.CreateLogger<GitHubBusProvider>() ?? NullLogger<GitHubBusProvider>.Instance;
            return new GitHubBusProvider(
                options.HandlerFactory?.Invoke() ?? CreateHandler(),
                sp.GetRequiredService<GitClient>(),
                remote,
                sp.GetRequiredService<ISecretStore>(),
                identity,
                checkoutRoot,
                options.Version ?? InformationalVersion(),
                options.ApiBaseUri,
                sp.GetRequiredService<TimeProvider>(),
                log);
        });
        return services;
    }

    /// <summary>
    /// The one place an HTTP handler for the bus is created (§5 item 7): the system proxy with the user's default credentials
    /// (the corporate proxy on the work laptop), no automatic redirects. The product's other HTTP clients bypass the proxy; the bus must not.
    /// </summary>
    internal static SocketsHttpHandler CreateHandler() => new()
    {
        UseProxy = true,
        DefaultProxyCredentials = CredentialCache.DefaultCredentials,
        AllowAutoRedirect = false,
    };

    /// <summary>Spec 17: the sweep interval of the node service — a test's override, else <c>sweep.intervalMinutes</c>, else 60 minutes.</summary>
    private static TimeSpan? SweepInterval(IServiceProvider sp) =>
        sp.GetService<IOptions<SweepScheduleOptions>>()?.Value.IntervalOverride
        ?? (sp.GetService<NodeConfiguration>() is { } node ? TimeSpan.FromMinutes(node.Sweep.IntervalMinutes) : null);

    /// <summary>
    /// Spec 59 slice 3 (Q5): the sender's base check, which looks a project up in this machine's own scan of its <c>devRoots</c> (never
    /// the bus registry) and asks that checkout's origin with a git client of its own (the user's credentials, not the bus's).
    /// <see langword="null"/> when the host registers no discovery scanner.
    /// </summary>
    private static OriginBranchCheck? OriginBranchCheckOf(IServiceProvider sp)
    {
        if (sp.GetService<DiscoveryScanner>() is not { } scanner || sp.GetService<NodeConfiguration>() is not { } node)
        {
            return null;
        }

        var git = new GitClient(sp.GetRequiredService<IProcessRunner>(), new GitClientOptions(), sp.GetRequiredService<TimeProvider>());
        return new OriginBranchCheck(
            git,
            (name, ct) => scanner.FindProjects(node.DevRoots, ct).FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal))?.Path);
    }

    private static InvalidOperationException Missing(string option) =>
        new($"GitHubBusOptions.{option} is not set: the bus has no default remote, identity or checkout (configure it from node.json).");

    /// <summary>
    /// Spec 61 slice 7: the one reader of the test hook <c>ZYGGY_BUS_API_BASE</c> (deliverable 04), for the CLI and the node — a loopback URL
    /// rings the doorbell there, so a test can run <c>zyggy</c> or <c>zyggy-node</c> as a process without the network; any other value
    /// (another host, not a URL) is ignored. Never a production override.
    /// </summary>
    internal static IServiceCollection AddBusApiBaseTestHook(this IServiceCollection services, IReadOnlyDictionary<string, string?> environment)
    {
        if (environment.TryGetValue("ZYGGY_BUS_API_BASE", out string? text) && Uri.TryCreate(text, UriKind.Absolute, out Uri? url) && url.IsLoopback)
        {
            services.Configure<GitHubBusOptions>(o => o.ApiBaseUri = url);
        }

        return services;
    }

    /// <summary>The entry assembly's informational version without build metadata (the bus provider's User-Agent and <c>/health</c>'s <c>version</c>).</summary>
    internal static string InformationalVersion() =>
        (Assembly.GetEntryAssembly() ?? typeof(ServiceCollectionExtensions).Assembly)
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
}
