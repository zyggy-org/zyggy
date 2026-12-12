using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using TimeZoneConverter;

using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Configuration;

/// <summary>
/// Reads <c>node.json</c> (founding spec §10, as amended by deliverable 04): the minimal keys typed and validated, unknown keys
/// ignored, and any key that names a secret (<c>pat</c>, <c>token</c>, <c>hmac</c>, <c>secret</c>, <c>password</c>; any depth,
/// any case) refused — secrets never live in <c>node.json</c>. A missing <c>tenant</c> is a refusal: there is no default tenant.
/// Deliverable 07 adds the service keys: <c>poll.safetyFetchMinutes</c>, <c>workHours</c>, <c>maxConcurrentJobs</c>, <c>log.level</c>.
/// </summary>
public static partial class NodeConfigurationReader
{
    /// <summary>The environment variable that names the file when <c>--config</c> is not given.</summary>
    public const string PathVariable = "ZYGGY_NODE_JSON";

    private const string FileName = "node.json";

    private static readonly string[] SecretKeyWords = ["pat", "token", "hmac", "secret", "password"];

    private static readonly JsonDocumentOptions DocumentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    /// Resolves where <c>node.json</c> is read from: <c>--config</c>, then <see cref="PathVariable"/>, then
    /// <c>%LOCALAPPDATA%\zyggy\node.json</c> on Windows or <c>$XDG_CONFIG_HOME/zyggy/node.json</c> (<c>~/.config/zyggy/node.json</c>) elsewhere.
    /// </summary>
    /// <param name="configOption">The <c>--config</c> value, when given.</param>
    /// <param name="environment">The process environment; an empty value counts as unset.</param>
    /// <returns>The path.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="environment"/> is null.</exception>
    public static string ResolvePath(string? configOption, IReadOnlyDictionary<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (!string.IsNullOrEmpty(configOption))
        {
            return configOption;
        }

        if (environment.TryGetValue(PathVariable, out string? fromEnvironment) && !string.IsNullOrEmpty(fromEnvironment))
        {
            return fromEnvironment;
        }

        if (OperatingSystem.IsWindows())
        {
            string local = environment.TryGetValue("LOCALAPPDATA", out string? appData) && !string.IsNullOrEmpty(appData)
                ? appData
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Join(local, "zyggy", FileName);
        }

        string config = environment.TryGetValue("XDG_CONFIG_HOME", out string? xdg) && !string.IsNullOrEmpty(xdg)
            ? xdg
            : Path.Join(environment.TryGetValue("HOME", out string? home) && !string.IsNullOrEmpty(home) ? home : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Join(config, "zyggy", FileName);
    }

    /// <summary>Reads and validates the file at <paramref name="path"/>.</summary>
    /// <param name="path">The file path.</param>
    /// <returns>The typed configuration or the first refusal.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is null or empty.</exception>
    public static NodeConfigurationResult Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            return NodeConfigurationResult.Fail(NodeConfigurationError.FileMissing, null, "node.json not found at " + path);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllBytes(path), DocumentOptions);
        }
        catch (JsonException ex)
        {
            return NodeConfigurationResult.Fail(NodeConfigurationError.Malformed, null, "node.json is not valid JSON: " + ex.Message);
        }

        using (document)
        {
            return Interpret(document.RootElement);
        }
    }

    private static NodeConfigurationResult Interpret(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return NodeConfigurationResult.Fail(NodeConfigurationError.Malformed, null, "node.json must be a JSON object");
        }

        if (FindSecretKey(root, string.Empty) is { } secretKey)
        {
            return NodeConfigurationResult.Fail(NodeConfigurationError.InvalidField, secretKey, "secrets never in node.json");
        }

        if (!TryRequiredString(root, "tenant", out string? tenantText, out NodeConfigurationResult? failure))
        {
            return failure;
        }

        if (!TenantId.TryParse(tenantText, out TenantId? tenant))
        {
            return Invalid("tenant", "tenant invalid: must be a lowercase label");
        }

        if (!TryRequiredString(root, "machine", out string? machineText, out failure))
        {
            return failure;
        }

        if (!MachineName.TryParse(machineText, out MachineName? machine))
        {
            return Invalid("machine", "must be a lowercase label");
        }

        KeyId? signWith = null;
        if (TryOptionalString(root, "signWith", out string? signWithText, out failure) is false)
        {
            return failure!;
        }

        if (signWithText is not null)
        {
            if (!KeyId.TryParse(signWithText, out signWith))
            {
                return Invalid("signWith", "must be <tenant>/<n>");
            }

            if (signWith.Tenant != tenant)
            {
                return Invalid("signWith", "tenant differs");
            }
        }

        if (!root.TryGetProperty("bus", out JsonElement bus) || bus.ValueKind != JsonValueKind.Object)
        {
            return NodeConfigurationResult.Fail(NodeConfigurationError.MissingField, "bus", "bus section missing");
        }

        if (!TryRequiredString(bus, "owner", out string? owner, out failure, "bus.")
            || !TryRequiredString(bus, "repo", out string? repo, out failure, "bus.")
            || !TryRequiredString(bus, "localPath", out string? localPath, out failure, "bus.")
            || !TryRequiredString(bus, "remote", out string? remote, out failure, "bus."))
        {
            return failure;
        }

        if (TryOptionalString(bus, "branch", out string? branch, out failure, "bus.") is false)
        {
            return failure!;
        }

        if (!Path.IsPathRooted(localPath))
        {
            return Invalid("bus.localPath", "must be an absolute path");
        }

        var poll = new PollSettings();
        if (root.TryGetProperty("poll", out JsonElement pollElement))
        {
            if (pollElement.ValueKind != JsonValueKind.Object)
            {
                return Invalid("poll", "must be an object");
            }

            if (!TryPositiveInt(pollElement, "activeSeconds", poll.ActiveSeconds, out int active, out failure, "poll.")
                || !TryPositiveInt(pollElement, "idleSeconds", poll.IdleSeconds, out int idle, out failure, "poll.")
                || !TryPositiveInt(pollElement, "safetyFetchMinutes", poll.SafetyFetchMinutes, out int safetyFetch, out failure, "poll."))
            {
                return failure;
            }

            poll = new PollSettings(active, idle, safetyFetch);
        }

        if (!TryWorkHours(root, out WorkHoursSettings? workHours, out failure)
            || !TryPositiveInt(root, "maxConcurrentJobs", 2, out int maxConcurrentJobs, out failure, string.Empty)
            || !TryLog(root, out LogSettings log, out failure))
        {
            return failure;
        }

        var secrets = new SecretsSettings();
        if (root.TryGetProperty("secrets", out JsonElement secretsElement))
        {
            if (secretsElement.ValueKind != JsonValueKind.Object)
            {
                return Invalid("secrets", "must be an object");
            }

            if (TryOptionalString(secretsElement, "store", out string? storeWord, out failure, "secrets.") is false)
            {
                return failure!;
            }

            var store = SecretStoreKind.Os;
            if (storeWord is not null && !SecretStoreKindWire.TryParse(storeWord, out store))
            {
                return Invalid("secrets.store", "one of os, file");
            }

            if (TryOptionalString(secretsElement, "root", out string? secretsRoot, out failure, "secrets.") is false)
            {
                return failure!;
            }

            secrets = new SecretsSettings(store, secretsRoot);
        }

        if (!TryClaude(root, out ClaudeSettings claude, out failure)
            || !TryAbsolutePaths(root, "devRoots", out IReadOnlyList<string> devRoots, out failure))
        {
            return failure;
        }

        if (TryOptionalString(root, "nodeDir", out string? nodeDir, out failure) is false)
        {
            return failure!;
        }

        if (nodeDir is not null && !Path.IsPathFullyQualified(nodeDir))
        {
            return Invalid("nodeDir", "must be an absolute path");
        }

        if (!TryArchive(root, out ArchiveSettings archive, out failure)
            || !TryDiscovery(root, out DiscoverySettings discovery, out failure)
            || !TrySweep(root, machine, out SweepSettings sweep, out failure)
            || !TryReminders(root, machine, out ReminderSettings reminders, out failure)
            || !TryFollowUps(root, machine, out FollowUpSettings followUps, out failure)
            || !TrySupervision(root, machine, discovery, out SupervisionSettings supervision, out failure)
            || !TryRecall(root, machine, out IReadOnlyList<string> recallReach, out failure)
            || !TryProblems(root, machine, out IReadOnlyList<string> problemsAllowedTools, out failure)
            || !TryAgentCore(root, out AgentCoreSettings agentCore, out failure)
            || !TryCommands(root, out IReadOnlyDictionary<string, Policy.NodeCommand> commands, out failure)
            || !TryJobs(root, out int fetchMaxBytes, out int attachMaxBytes, out failure)
            || !TryProjects(root, out IReadOnlyList<string> cloneFrom, out failure))
        {
            return failure;
        }

        return NodeConfigurationResult.Ok(new NodeConfiguration(
            tenant,
            machine,
            signWith,
            new BusSettings(owner!, repo!, string.IsNullOrEmpty(branch) ? "main" : branch, localPath!, remote!),
            poll,
            secrets)
        {
            Claude = claude,
            DevRoots = devRoots,
            NodeDir = nodeDir,
            WorkHours = workHours,
            MaxConcurrentJobs = maxConcurrentJobs,
            Log = log,
            Archive = archive,
            Discovery = discovery,
            Sweep = sweep,
            Supervision = supervision,
            RecallReach = recallReach,
            ProblemsAllowedTools = problemsAllowedTools,
            AgentCore = agentCore,
            Commands = commands,
            FetchMaxBytes = fetchMaxBytes,
            AttachMaxBytes = attachMaxBytes,
            CloneFrom = cloneFrom,
            Outlook = OutlookSection(root),
            Reminders = reminders,
            FollowUps = followUps,
        });
    }

    /// <summary>
    /// The <c>projects</c> section (spec 62 §8): absent or <c>null</c> means no clone source; <c>cloneFrom</c> a list of non-blank URL
    /// prefixes, absent or <c>null</c> meaning none. Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TryProjects(JsonElement root, out IReadOnlyList<string> cloneFrom, out NodeConfigurationResult failure)
    {
        cloneFrom = [];
        failure = null!;
        if (!root.TryGetProperty("projects", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("projects", "must be an object");
            return false;
        }

        if (!section.TryGetProperty("cloneFrom", out JsonElement list) || list.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (list.ValueKind != JsonValueKind.Array
            || list.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString())))
        {
            failure = Invalid("projects.cloneFrom", "must be a list of URL prefixes");
            return false;
        }

        cloneFrom = [.. list.EnumerateArray().Select(item => item.GetString()!)];
        return true;
    }

    /// <summary>
    /// The <c>outlook</c> section (spec 58): kept as a cloned element for the outlook tools, which read it with their own defaults
    /// and never refuse the file; absent, <c>null</c> or not an object means no section.
    /// </summary>
    private static JsonElement? OutlookSection(JsonElement root) =>
        root.TryGetProperty("outlook", out JsonElement section) && section.ValueKind == JsonValueKind.Object ? section.Clone() : null;

    /// <summary>
    /// The <c>jobs</c> section (spec 59): absent or <c>null</c> means the defaults; <c>fetchMaxBytes</c> a positive integer, absent or
    /// <c>null</c> meaning 1,048,576; <c>attachMaxBytes</c> (spec 62 §7) an integer from 1 to 26,214,400, absent or <c>null</c> meaning
    /// 1,048,576. Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TryJobs(JsonElement root, out int fetchMaxBytes, out int attachMaxBytes, out NodeConfigurationResult failure)
    {
        fetchMaxBytes = Policy.NodePolicy.DefaultFetchMaxBytes;
        attachMaxBytes = NodeConfiguration.DefaultAttachMaxBytes;
        failure = null!;
        if (!root.TryGetProperty("jobs", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("jobs", "must be an object");
            return false;
        }

        return TryBytes(section, "fetchMaxBytes", int.MaxValue, "must be a positive integer", ref fetchMaxBytes, out failure)
            && TryBytes(section, "attachMaxBytes", NodeConfiguration.MaxAttachMaxBytes, "must be an integer from 1 to 26214400", ref attachMaxBytes, out failure);
    }

    // One byte cap of the jobs section: absent or null keeps the default; otherwise an integer from 1 to maximum.
    private static bool TryBytes(JsonElement section, string key, int maximum, string rule, ref int bytes, out NodeConfigurationResult failure)
    {
        failure = null!;
        if (!section.TryGetProperty(key, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int read) || read < 1 || read > maximum)
        {
            failure = Invalid("jobs." + key, rule);
            return false;
        }

        bytes = read;
        return true;
    }

    /// <summary>
    /// The <c>commands</c> section (spec 59 slice 2): absent or <c>null</c> means none; otherwise an object of name (<c>[a-z0-9-]</c>, at
    /// most 64 characters) → <c>{ "argv": [program, args…], "timeoutMinutes": 1–30 }</c>. The program is a bare
    /// name on PATH or an absolute path; every argv item a non-empty string. Nothing runs through a shell.
    /// </summary>
    private static bool TryCommands(JsonElement root, out IReadOnlyDictionary<string, Policy.NodeCommand> commands, out NodeConfigurationResult failure)
    {
        var map = new Dictionary<string, Policy.NodeCommand>(StringComparer.Ordinal);
        commands = map;
        failure = null!;
        if (!root.TryGetProperty("commands", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("commands", "must be an object of name to argv");
            return false;
        }

        foreach (JsonProperty entry in section.EnumerateObject())
        {
            var key = "commands." + entry.Name;
            if (!Envelope.JobCommands.IsName(entry.Name))
            {
                failure = Invalid(key, "the name must be a-z, 0-9 and -");
                return false;
            }

            if (entry.Value.ValueKind != JsonValueKind.Object)
            {
                failure = Invalid(key, "must be an object with argv and an optional timeoutMinutes");
                return false;
            }

            if (!entry.Value.TryGetProperty("argv", out JsonElement argvElement))
            {
                failure = Invalid(key + ".argv", "is required");
                return false;
            }

            int? timeout = null;
            if (entry.Value.TryGetProperty("timeoutMinutes", out JsonElement t) && t.ValueKind != JsonValueKind.Null)
            {
                if (t.ValueKind != JsonValueKind.Number || !t.TryGetInt32(out int minutes) || minutes < 1 || minutes > 30)
                {
                    failure = Invalid(key + ".timeoutMinutes", "must be an integer from 1 to 30");
                    return false;
                }

                timeout = minutes;
            }

            if (argvElement.ValueKind != JsonValueKind.Array || argvElement.GetArrayLength() == 0)
            {
                failure = Invalid(key, "argv must be a non-empty array of strings");
                return false;
            }

            var argv = new List<string>();
            foreach (JsonElement item in argvElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(item.GetString()))
                {
                    failure = Invalid(key, "argv must be a non-empty array of strings");
                    return false;
                }

                argv.Add(item.GetString()!);
            }

            var program = argv[0];
            if ((program.Contains('/', StringComparison.Ordinal) || program.Contains('\\', StringComparison.Ordinal)) && !Path.IsPathFullyQualified(program))
            {
                failure = Invalid(key, "the program must be a bare name on PATH or an absolute path");
                return false;
            }

            map[entry.Name] = new Policy.NodeCommand(argv, timeout);
        }

        return true;
    }

    /// <summary>
    /// The <c>agentCore</c> section (spec 15): absent or <c>null</c> means the default checkout; <c>path</c> an absolute path, <c>null</c>
    /// equal to absent. Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TryAgentCore(JsonElement root, out AgentCoreSettings agentCore, out NodeConfigurationResult failure)
    {
        agentCore = new AgentCoreSettings();
        failure = null!;
        if (!root.TryGetProperty("agentCore", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("agentCore", "must be an object");
            return false;
        }

        if (TryOptionalString(section, "path", out string? path, out NodeConfigurationResult? pathFailure, "agentCore.") is false)
        {
            failure = pathFailure!;
            return false;
        }

        if (path is not null && !Path.IsPathFullyQualified(path))
        {
            failure = Invalid("agentCore.path", "must be an absolute path");
            return false;
        }

        agentCore = new AgentCoreSettings(path);
        return true;
    }

    /// <summary>
    /// The <c>discovery</c> section (spec 14, A14-5): absent or <c>null</c> means the defaults; <c>intervalMinutes</c> an integer 1–1440,
    /// <c>lastSeenHours</c> an integer 1–168, <c>detail</c> <c>full</c> or <c>names</c>, <c>depth</c> an integer 1–6 (spec 45, default 2),
    /// <c>exclude</c> an array of non-empty folder-name globs (spec 45, default empty), <c>naming</c> <c>leaf</c> or <c>path</c> (spec 45,
    /// default <c>leaf</c>).
    /// Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TryDiscovery(JsonElement root, out DiscoverySettings discovery, out NodeConfigurationResult failure)
    {
        discovery = new DiscoverySettings();
        failure = null!;
        if (!root.TryGetProperty("discovery", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("discovery", "must be an object");
            return false;
        }

        if (!TryRangedInt(section, "discovery", "intervalMinutes", 1, 1440, discovery.IntervalMinutes, out int interval, out failure)
            || !TryRangedInt(section, "discovery", "lastSeenHours", 1, 168, discovery.LastSeenHours, out int lastSeen, out failure)
            || !TryRangedInt(section, "discovery", "depth", 1, 6, discovery.Depth, out int depth, out failure))
        {
            return false;
        }

        DiscoveryDetail detail = discovery.Detail;
        if (section.TryGetProperty("detail", out JsonElement detailElement) && detailElement.ValueKind != JsonValueKind.Null)
        {
            (bool ok, detail) = detailElement.ValueKind == JsonValueKind.String ? detailElement.GetString() switch
            {
                "full" => (true, DiscoveryDetail.Full),
                "names" => (true, DiscoveryDetail.Names),
                _ => (false, detail),
            }
            : (false, detail);
            if (!ok)
            {
                failure = Invalid("discovery.detail", "must be full or names");
                return false;
            }
        }

        IReadOnlyList<string> exclude = discovery.Exclude;
        if (section.TryGetProperty("exclude", out JsonElement excludeElement) && excludeElement.ValueKind != JsonValueKind.Null)
        {
            if (excludeElement.ValueKind != JsonValueKind.Array
                || excludeElement.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(e.GetString())))
            {
                failure = Invalid("discovery.exclude", "must be an array of non-empty strings");
                return false;
            }

            exclude = [.. excludeElement.EnumerateArray().Select(e => e.GetString()!)];
        }

        DiscoveryNaming naming = discovery.Naming;
        if (section.TryGetProperty("naming", out JsonElement namingElement) && namingElement.ValueKind != JsonValueKind.Null)
        {
            (bool ok, naming) = namingElement.ValueKind == JsonValueKind.String ? namingElement.GetString() switch
            {
                "leaf" => (true, DiscoveryNaming.Leaf),
                "path" => (true, DiscoveryNaming.Path),
                _ => (false, naming),
            }
            : (false, naming);
            if (!ok)
            {
                failure = Invalid("discovery.naming", "must be leaf or path");
                return false;
            }
        }

        discovery = new DiscoverySettings(interval, lastSeen, detail, depth) { Exclude = exclude, Naming = naming };
        return true;
    }

    /// <summary>
    /// The <c>supervision</c> section (deliverable 18): absent or <c>null</c> means the defaults; <c>enabled</c> a boolean,
    /// <c>statusMinutes</c> an integer 1–120, <c>detail</c> <c>full</c> or <c>fixed</c>. An absent <c>detail</c> is <c>fixed</c> on a machine
    /// whose <c>discovery.detail</c> is <c>names</c> (the work laptop, §8), so such a machine never publishes more by omission.
    /// Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TrySupervision(JsonElement root, MachineName machine, DiscoverySettings discovery, out SupervisionSettings supervision, out NodeConfigurationResult failure)
    {
        SupervisionDetail detail = discovery.Detail == DiscoveryDetail.Names ? SupervisionDetail.Fixed : SupervisionDetail.Full;
        supervision = new SupervisionSettings(Detail: detail);
        failure = null!;
        if (!root.TryGetProperty("supervision", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("supervision", "must be an object");
            return false;
        }

        bool enabled = supervision.Enabled;
        if (section.TryGetProperty("enabled", out JsonElement enabledElement) && enabledElement.ValueKind != JsonValueKind.Null)
        {
            if (enabledElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                failure = Invalid("supervision.enabled", "must be true or false");
                return false;
            }

            enabled = enabledElement.GetBoolean();
        }

        if (!TryRangedInt(section, "supervision", "statusMinutes", 1, 120, supervision.StatusMinutes, out int statusMinutes, out failure))
        {
            return false;
        }

        if (section.TryGetProperty("detail", out JsonElement detailElement) && detailElement.ValueKind != JsonValueKind.Null)
        {
            (bool ok, detail) = detailElement.ValueKind == JsonValueKind.String ? detailElement.GetString() switch
            {
                "full" => (true, SupervisionDetail.Full),
                "fixed" => (true, SupervisionDetail.Fixed),
                _ => (false, detail),
            }
            : (false, detail);
            if (!ok)
            {
                failure = Invalid("supervision.detail", "must be full or fixed");
                return false;
            }
        }

        var workMachines = new List<MachineName>();
        if (section.TryGetProperty("workMachines", out JsonElement machinesElement) && machinesElement.ValueKind != JsonValueKind.Null)
        {
            if (machinesElement.ValueKind != JsonValueKind.Array)
            {
                failure = Invalid("supervision.workMachines", "must be a list of machine names");
                return false;
            }

            foreach (JsonElement item in machinesElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !MachineName.TryParse(item.GetString(), out MachineName? workMachine))
                {
                    failure = Invalid("supervision.workMachines", "must be a list of machine names");
                    return false;
                }

                workMachines.Add(workMachine);
            }
        }

        // Slice 10: Central's wake — the project a supervisor run starts in, and the most runs it starts within 60 minutes.
        string? project = null;
        if (section.TryGetProperty("project", out JsonElement projectElement) && projectElement.ValueKind != JsonValueKind.Null)
        {
            project = projectElement.ValueKind == JsonValueKind.String ? projectElement.GetString() : null;
            if (string.IsNullOrWhiteSpace(project))
            {
                failure = Invalid("supervision.project", "must be a project name");
                return false;
            }
        }

        if (!TryRangedInt(section, "supervision", "runsPerHour", 1, 120, supervision.RunsPerHour, out int runsPerHour, out failure))
        {
            return false;
        }

        // Deliverable 65 (BR-3): the least minutes between two progress records of a running job whose facts moved.
        if (!TryRangedInt(section, "supervision", "progressMinutes", 1, 10, supervision.ProgressMinutes, out int progressMinutes, out failure))
        {
            return false;
        }

        // Deliverable 65 slice 4: on Central, how old a running job's activity or record may be before its session is told it is silent.
        int silentMinutes = supervision.SilentMinutes;
        if (machine == MachineName.Central && !TryRangedInt(section, "supervision", "silentMinutes", 15, 120, supervision.SilentMinutes, out silentMinutes, out failure))
        {
            return false;
        }

        // Spec 67 BR-5: on Central, the least minutes between two changed lines of one running job.
        int tellMinutes = supervision.TellMinutes;
        if (machine == MachineName.Central && !TryRangedInt(section, "supervision", "tellMinutes", 1, 30, supervision.TellMinutes, out tellMinutes, out failure))
        {
            return false;
        }

        // Slice 11: the folders a supervisor run may read while it answers a work machine; Central cannot answer one without them.
        var outboundPaths = new List<string>();
        if (section.TryGetProperty("outboundPaths", out JsonElement outboundElement) && outboundElement.ValueKind != JsonValueKind.Null)
        {
            if (outboundElement.ValueKind != JsonValueKind.Array
                || outboundElement.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String || !Path.IsPathFullyQualified(item.GetString()!)))
            {
                failure = Invalid("supervision.outboundPaths", "must be a list of absolute folders");
                return false;
            }

            outboundPaths.AddRange(outboundElement.EnumerateArray().Select(item => item.GetString()!));
        }

        if (machine == MachineName.Central && workMachines.Count > 0 && outboundPaths.Count == 0)
        {
            failure = Invalid("supervision.outboundPaths", "must name at least one folder when supervision.workMachines is set");
            return false;
        }

        supervision = new SupervisionSettings(enabled, statusMinutes, detail) { Project = project, RunsPerHour = runsPerHour, ProgressMinutes = progressMinutes, SilentMinutes = silentMinutes, TellMinutes = tellMinutes };
        if (workMachines.Count > 0)
        {
            supervision = supervision with { WorkMachines = workMachines };
        }

        if (outboundPaths.Count > 0)
        {
            supervision = supervision with { OutboundPaths = outboundPaths };
        }

        return true;
    }

    /// <summary>
    /// <c>recall.reach</c> (deliverable 48): read only on Central — elsewhere the default is kept. Each entry a folder relative to the memory
    /// principal, with no <c>..</c> segment, that is not the principal itself and does not lie in <c>inbox/</c>, <c>auto/</c>, <c>.dream/</c>
    /// or <c>archive/</c>. A folder that does not exist yet is accepted; links are judged at start against the principal.
    /// </summary>
    private static bool TryRecall(JsonElement root, MachineName machine, out IReadOnlyList<string> reach, out NodeConfigurationResult failure)
    {
        reach = NodeConfiguration.DefaultRecallReach;
        failure = null!;
        if (machine != MachineName.Central
            || !root.TryGetProperty("recall", out JsonElement section) || section.ValueKind == JsonValueKind.Null
            || (section.ValueKind == JsonValueKind.Object && (!section.TryGetProperty("reach", out JsonElement list) || list.ValueKind == JsonValueKind.Null)))
        {
            return true;
        }

        const string Rule = "must be a list of folders relative to the principal, never inbox/, auto/, .dream/ or archive/";
        if (section.ValueKind != JsonValueKind.Object
            || section.GetProperty("reach") is not { ValueKind: JsonValueKind.Array } entries
            || entries.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String || !IsReachEntry(e.GetString()!)))
        {
            failure = Invalid("recall.reach", Rule);
            return false;
        }

        reach = [.. entries.EnumerateArray().Select(e => e.GetString()!)];
        return true;
    }

    /// <summary>
    /// <c>problems.allowedTools</c> (deliverable 48): read only on Central — elsewhere the default is kept. A list of tool rules, each
    /// 1–128 characters without a control character (the limits of an <c>allowed_tools</c> item, <see cref="Bus.JobRequest.MaxToolLength"/>).
    /// </summary>
    private static bool TryProblems(JsonElement root, MachineName machine, out IReadOnlyList<string> allowedTools, out NodeConfigurationResult failure)
    {
        allowedTools = NodeConfiguration.DefaultProblemsAllowedTools;
        failure = null!;
        if (machine != MachineName.Central
            || !root.TryGetProperty("problems", out JsonElement section) || section.ValueKind == JsonValueKind.Null
            || (section.ValueKind == JsonValueKind.Object && (!section.TryGetProperty("allowedTools", out JsonElement list) || list.ValueKind == JsonValueKind.Null)))
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object
            || section.GetProperty("allowedTools") is not { ValueKind: JsonValueKind.Array } entries
            || entries.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String || !IsToolRule(e.GetString()!)))
        {
            failure = Invalid("problems.allowedTools", "must be a list of tool rules (1-128 characters, no control character)");
            return false;
        }

        allowedTools = [.. entries.EnumerateArray().Select(e => e.GetString()!)];
        return true;
    }

    private static bool IsToolRule(string rule) => rule.Length is > 0 and <= Bus.JobRequest.MaxToolLength && !rule.Any(char.IsControl);

    private static bool IsReachEntry(string entry)
    {
        string[] segments = [.. entry.Split('/', '\\', StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".")];
        return !Path.IsPathRooted(entry)
            && !(entry.Length > 1 && entry[1] == ':')
            && segments.Length > 0
            && !segments.Contains("..", StringComparer.Ordinal)
            && !NeverInReach.Contains(segments[0], StringComparer.Ordinal);
    }

    private static readonly string[] NeverInReach = ["inbox", "auto", ".dream", "archive"];

    /// <summary>
    /// The <c>sweep</c> section (spec 17): read only when <paramref name="machine"/> is Central — elsewhere it is ignored and the default
    /// kept. Absent or <c>null</c> means the default; <c>intervalMinutes</c> an integer 1–1440. Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TrySweep(JsonElement root, MachineName machine, out SweepSettings sweep, out NodeConfigurationResult failure)
    {
        sweep = new SweepSettings();
        failure = null!;
        if (machine != MachineName.Central || !root.TryGetProperty("sweep", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("sweep", "must be an object");
            return false;
        }

        if (!TryRangedInt(section, "sweep", "intervalMinutes", 1, 1440, sweep.IntervalMinutes, out int interval, out failure))
        {
            return false;
        }

        sweep = new SweepSettings(interval);
        return true;
    }

    /// <summary>
    /// The <c>reminders</c> section (spec 46 Configuration): read only when <paramref name="machine"/> is Central — elsewhere it is ignored
    /// and the default kept. Absent or <c>null</c> means the default; <c>enabled</c> true or false, <c>dayNotifyAt</c> a local time
    /// <c>HH:MM</c>. Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TryReminders(JsonElement root, MachineName machine, out ReminderSettings reminders, out NodeConfigurationResult failure)
    {
        reminders = new ReminderSettings();
        failure = null!;
        if (machine != MachineName.Central || !root.TryGetProperty("reminders", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("reminders", "must be an object");
            return false;
        }

        bool enabled = reminders.Enabled;
        if (section.TryGetProperty("enabled", out JsonElement enabledElement) && enabledElement.ValueKind != JsonValueKind.Null)
        {
            if (enabledElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                failure = Invalid("reminders.enabled", "must be true or false");
                return false;
            }

            enabled = enabledElement.GetBoolean();
        }

        TimeOnly dayNotifyAt = reminders.DayNotifyAt;
        if (section.TryGetProperty("dayNotifyAt", out JsonElement timeElement) && timeElement.ValueKind != JsonValueKind.Null
            && (timeElement.ValueKind != JsonValueKind.String
                || !TimeOnly.TryParseExact(timeElement.GetString(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out dayNotifyAt)))
        {
            failure = Invalid("reminders.dayNotifyAt", "must be a local time HH:MM");
            return false;
        }

        reminders = new ReminderSettings { Enabled = enabled, DayNotifyAt = dayNotifyAt };
        return true;
    }

    /// <summary>
    /// The <c>followups</c> section (spec 46 Configuration): read only when <paramref name="machine"/> is Central — elsewhere it is ignored
    /// and the default kept. Absent or <c>null</c> means the default; <c>enabled</c> true or false, <c>locateWindowMinutes</c> 1–60,
    /// <c>bounceWindowHours</c> 1–168, <c>maxReplyDays</c> 1–365. Unknown keys inside the section are ignored.
    /// </summary>
    private static bool TryFollowUps(JsonElement root, MachineName machine, out FollowUpSettings followUps, out NodeConfigurationResult failure)
    {
        followUps = new FollowUpSettings();
        failure = null!;
        if (machine != MachineName.Central || !root.TryGetProperty("followups", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("followups", "must be an object");
            return false;
        }

        bool enabled = followUps.Enabled;
        if (section.TryGetProperty("enabled", out JsonElement enabledElement) && enabledElement.ValueKind != JsonValueKind.Null)
        {
            if (enabledElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                failure = Invalid("followups.enabled", "must be true or false");
                return false;
            }

            enabled = enabledElement.GetBoolean();
        }

        if (!TryRangedInt(section, "followups", "locateWindowMinutes", 1, 60, followUps.LocateWindowMinutes, out int locate, out failure)
            || !TryRangedInt(section, "followups", "bounceWindowHours", 1, 168, followUps.BounceWindowHours, out int bounce, out failure)
            || !TryRangedInt(section, "followups", "maxReplyDays", 1, 365, followUps.MaxReplyDays, out int maxReply, out failure))
        {
            return false;
        }

        followUps = new FollowUpSettings { Enabled = enabled, LocateWindowMinutes = locate, BounceWindowHours = bounce, MaxReplyDays = maxReply };
        return true;
    }

    private static bool TryRangedInt(JsonElement section, string sectionName, string key, int min, int max, int fallback, out int value, out NodeConfigurationResult failure)
    {
        value = fallback;
        failure = null!;
        if (!section.TryGetProperty(key, out JsonElement element) || element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out value) || value < min || value > max)
        {
            failure = Invalid(sectionName + "." + key, string.Create(CultureInfo.InvariantCulture, $"must be an integer from {min} to {max}"));
            return false;
        }

        return true;
    }

    /// <summary>
    /// The <c>archive</c> section (spec 41, W41-15, plan 41 A5): absent or <c>null</c> means the defaults; <c>itemMaxBytes</c> an integer
    /// 1 … <see cref="ArchiveSettings.ItemCeiling"/>; <c>oneDriveFolder</c> an absolute path, <c>null</c> equal to absent.
    /// </summary>
    private static bool TryArchive(JsonElement root, out ArchiveSettings archive, out NodeConfigurationResult failure)
    {
        archive = new ArchiveSettings();
        failure = null!;
        if (!root.TryGetProperty("archive", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("archive", "must be an object");
            return false;
        }

        long itemMaxBytes = archive.ItemMaxBytes;
        if (section.TryGetProperty("itemMaxBytes", out JsonElement cap) && cap.ValueKind != JsonValueKind.Null)
        {
            if (cap.ValueKind != JsonValueKind.Number || !cap.TryGetInt64(out itemMaxBytes) || itemMaxBytes < 1 || itemMaxBytes > ArchiveSettings.ItemCeiling)
            {
                failure = Invalid("archive.itemMaxBytes", string.Create(CultureInfo.InvariantCulture, $"must be an integer from 1 to {ArchiveSettings.ItemCeiling}"));
                return false;
            }
        }

        if (TryOptionalString(section, "oneDriveFolder", out string? folder, out NodeConfigurationResult? folderFailure, "archive.") is false)
        {
            failure = folderFailure!;
            return false;
        }

        if (folder is not null && !Path.IsPathFullyQualified(folder))
        {
            failure = Invalid("archive.oneDriveFolder", "must be an absolute path");
            return false;
        }

        archive = new ArchiveSettings { ItemMaxBytes = itemMaxBytes, OneDriveFolder = folder };
        return true;
    }

    /// <summary>The <c>workHours</c> section (spec 07): absent means always inside; present means every part is required and checked.</summary>
    private static bool TryWorkHours(JsonElement root, out WorkHoursSettings? workHours, out NodeConfigurationResult failure)
    {
        workHours = null;
        failure = null!;
        if (!root.TryGetProperty("workHours", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("workHours", "must be an object");
            return false;
        }

        if (!TryRequiredString(section, "timezone", out string? timezone, out failure, "workHours."))
        {
            return false;
        }

        if (!TZConvert.TryGetTimeZoneInfo(timezone!, out _))
        {
            failure = Invalid("workHours.timezone", "unknown time zone");
            return false;
        }

        if (!section.TryGetProperty("days", out JsonElement daysElement) || daysElement.ValueKind != JsonValueKind.Array || daysElement.GetArrayLength() == 0)
        {
            failure = Invalid("workHours.days", "must be a non-empty array without duplicates");
            return false;
        }

        var days = new List<string>();
        var index = 0;
        foreach (JsonElement day in daysElement.EnumerateArray())
        {
            if (day.ValueKind != JsonValueKind.String || day.GetString() is not { } name || !Policy.WorkHours.DayNames.ContainsKey(name))
            {
                failure = Invalid($"workHours.days[{index}]", "must be Mon..Sun");
                return false;
            }

            days.Add(name);
            index++;
        }

        if (days.Distinct(StringComparer.Ordinal).Count() != days.Count)
        {
            failure = Invalid("workHours.days", "must be a non-empty array without duplicates");
            return false;
        }

        if (!TryClock(section, "from", out string? from, out TimeOnly fromTime, out failure)
            || !TryClock(section, "to", out string? to, out TimeOnly toTime, out failure))
        {
            return false;
        }

        if (toTime <= fromTime)
        {
            failure = Invalid("workHours.to", "to must be after from");
            return false;
        }

        workHours = new WorkHoursSettings(timezone!, days, from!, to!);
        return true;
    }

    /// <summary>A required <c>HH:mm</c> value of the <c>workHours</c> section.</summary>
    private static bool TryClock(JsonElement section, string key, out string? text, out TimeOnly time, out NodeConfigurationResult failure)
    {
        time = default;
        if (!TryRequiredString(section, key, out text, out failure, "workHours."))
        {
            return false;
        }

        if (!TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            failure = Invalid("workHours." + key, "must be HH:mm");
            return false;
        }

        return true;
    }

    /// <summary>The <c>log</c> section (spec 07, A7-3): only <c>level</c>, one of the four names.</summary>
    private static bool TryLog(JsonElement root, out LogSettings log, out NodeConfigurationResult failure)
    {
        log = new LogSettings();
        failure = null!;
        if (!root.TryGetProperty("log", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("log", "must be an object");
            return false;
        }

        if (TryOptionalString(section, "level", out string? level, out NodeConfigurationResult? levelFailure, "log.") is false)
        {
            failure = levelFailure!;
            return false;
        }

        if (level is null)
        {
            return true;
        }

        if (!LogSettings.Levels.Contains(level, StringComparer.Ordinal))
        {
            failure = Invalid("log.level", "must be Debug, Information, Warning or Error");
            return false;
        }

        log = new LogSettings(level);
        return true;
    }

    /// <summary>The <c>claude</c> section (spec 06): absent means the §10 defaults; every refusal names its dotted key.</summary>
    private static bool TryClaude(JsonElement root, out ClaudeSettings claude, out NodeConfigurationResult failure)
    {
        claude = new ClaudeSettings();
        failure = null!;
        if (!root.TryGetProperty("claude", out JsonElement section) || section.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (section.ValueKind != JsonValueKind.Object)
        {
            failure = Invalid("claude", "must be an object");
            return false;
        }

        if (TryOptionalString(section, "path", out string? path, out NodeConfigurationResult? pathFailure, "claude.") is false)
        {
            failure = pathFailure!;
            return false;
        }

        if (path is { Length: 0 })
        {
            failure = Invalid("claude.path", "must be a non-empty string");
            return false;
        }

        if (!TryPositiveInt(section, "maxTurns", claude.MaxTurns, out int maxTurns, out failure, "claude.")
            || !TryPositiveInt(section, "defaultTimeoutMinutes", claude.DefaultTimeoutMinutes, out int timeout, out failure, "claude."))
        {
            return false;
        }

        IReadOnlyList<string>? tools = null;
        if (section.TryGetProperty("defaultAllowedTools", out JsonElement toolsElement) && toolsElement.ValueKind != JsonValueKind.Null)
        {
            if (toolsElement.ValueKind != JsonValueKind.Array
                || toolsElement.EnumerateArray().Any(t => t.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(t.GetString())))
            {
                failure = Invalid("claude.defaultAllowedTools", "must be an array of non-empty strings");
                return false;
            }

            tools = [.. toolsElement.EnumerateArray().Select(t => t.GetString()!)];
        }

        decimal? budget = null;
        if (section.TryGetProperty("maxBudgetUsd", out JsonElement budgetElement) && budgetElement.ValueKind != JsonValueKind.Null)
        {
            if (budgetElement.ValueKind != JsonValueKind.Number || !budgetElement.TryGetDecimal(out decimal parsed) || parsed <= 0)
            {
                failure = Invalid("claude.maxBudgetUsd", "must be null or a positive number");
                return false;
            }

            budget = parsed;
        }

        // Spec 50 (Q3): the node-side allow-list of job models; every entry must be an id a job could carry.
        IReadOnlyList<string>? models = null;
        if (section.TryGetProperty("models", out JsonElement modelsElement) && modelsElement.ValueKind != JsonValueKind.Null)
        {
            if (modelsElement.ValueKind != JsonValueKind.Array || modelsElement.GetArrayLength() == 0
                || modelsElement.EnumerateArray().Any(m => m.ValueKind != JsonValueKind.String || !Envelope.JobModelRules.IsValidModel(m.GetString()!)))
            {
                failure = Invalid("claude.models", "must be a non-empty array of full Claude Code model ids (never an alias)");
                return false;
            }

            models = [.. modelsElement.EnumerateArray().Select(m => m.GetString()!)];
        }

        claude = new ClaudeSettings(path, maxTurns, timeout, tools, budget) { Models = models };
        return true;
    }

    /// <summary>An optional array of absolute paths; an entry that is not one is refused as <c>&lt;key&gt;[&lt;i&gt;]</c>.</summary>
    private static bool TryAbsolutePaths(JsonElement root, string key, out IReadOnlyList<string> paths, out NodeConfigurationResult failure)
    {
        paths = [];
        failure = null!;
        if (!root.TryGetProperty(key, out JsonElement element) || element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            failure = Invalid(key, "must be an array of absolute paths");
            return false;
        }

        var list = new List<string>();
        var index = 0;
        foreach (JsonElement entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { Length: > 0 } path || !Path.IsPathFullyQualified(path))
            {
                failure = Invalid($"{key}[{index}]", "must be an absolute path");
                return false;
            }

            list.Add(path);
            index++;
        }

        paths = list;
        return true;
    }

    /// <summary>Depth-first: the first key, at any depth, that contains a secret word (case-insensitive), as a dotted path.</summary>
    private static string? FindSecretKey(JsonElement element, string prefix)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string path = prefix + property.Name;
            if (NamesASecret(property.Name) && !IsAllowedSecretsSection(path))
            {
                return path;
            }

            if (property.Value.ValueKind == JsonValueKind.Object && FindSecretKey(property.Value, path + ".") is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>Whether a key names a secret: one of its words (camelCase, kebab or snake segments) is a secret word or its plural — <c>localPath</c> is not, <c>GitHubToken</c> and <c>Secrets</c> are.</summary>
    private static bool NamesASecret(string key) =>
        KeyWords().Matches(key).Select(m => m.Value.ToLowerInvariant())
            .Any(token => SecretKeyWords.Any(word => token == word || token == word + "s"));

    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z0-9]+")]
    private static partial Regex KeyWords();

    // The documented `secrets` section names the store's location, not a secret; only that exact top-level key is allowed.
    private static bool IsAllowedSecretsSection(string path) => string.Equals(path, "secrets", StringComparison.Ordinal);

    private static bool TryRequiredString(JsonElement element, string key, out string? value, out NodeConfigurationResult failure, string prefix = "")
    {
        value = null;
        failure = null!;
        if (!element.TryGetProperty(key, out JsonElement property) || property.ValueKind == JsonValueKind.Null)
        {
            failure = NodeConfigurationResult.Fail(NodeConfigurationError.MissingField, prefix + key, prefix + key + " missing");
            return false;
        }

        if (property.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(property.GetString()))
        {
            failure = Invalid(prefix + key, "must be a non-empty string");
            return false;
        }

        value = property.GetString();
        return true;
    }

    /// <summary>True with a value, true with null when absent, false (with the failure) when present but not a string.</summary>
    private static bool? TryOptionalString(JsonElement element, string key, out string? value, out NodeConfigurationResult? failure, string prefix = "")
    {
        value = null;
        failure = null;
        if (!element.TryGetProperty(key, out JsonElement property) || property.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            failure = Invalid(prefix + key, "must be a string");
            return false;
        }

        value = property.GetString();
        return true;
    }

    private static bool TryPositiveInt(JsonElement element, string key, int fallback, out int value, out NodeConfigurationResult failure, string prefix)
    {
        value = fallback;
        failure = null!;
        if (!element.TryGetProperty(key, out JsonElement property) || property.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.Number || !property.TryGetInt32(out int parsed) || parsed <= 0)
        {
            failure = Invalid(prefix + key, "must be a positive integer");
            return false;
        }

        value = parsed;
        return true;
    }

    private static NodeConfigurationResult Invalid(string field, string detail) =>
        NodeConfigurationResult.Fail(NodeConfigurationError.InvalidField, field, detail);
}
