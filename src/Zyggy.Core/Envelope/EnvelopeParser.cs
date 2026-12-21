using System.Globalization;

using Zyggy.Core.Memory;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Envelope;

/// <summary>
/// Parses envelope files into <see cref="Envelope"/> or a rejection (founding spec §4). Pure and synchronous: it never
/// touches a secret store, so a foreign tenant's key is never looked up.
/// </summary>
/// <remarks>
/// Check order, first failure wins: malformed → <c>tenant</c> → <c>schema</c> → <c>type</c> → <c>key_id</c> → common then
/// per-type fields (§4 "Mandatory fields per type") → <c>sig</c> shape. The signature itself is verified by the signer.
/// </remarks>
public static class EnvelopeParser
{
    /// <summary>The only <c>schema</c> major version this node supports (§9 "Versioning").</summary>
    internal const int SupportedSchema = 1;

    internal const string SignaturePrefix = "hmac-sha256:";

    internal const int SignatureHexLength = 64;

    /// <summary>Parses an envelope file.</summary>
    /// <param name="file">The file bytes, read as-is from the bus.</param>
    /// <param name="expectedTenant">The receiver's tenant; an envelope of any other tenant is refused.</param>
    /// <returns>The accepted envelope, or the reason and field at fault.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="expectedTenant"/> is null.</exception>
    public static EnvelopeResult Parse(ReadOnlyMemory<byte> file, TenantId expectedTenant)
    {
        ArgumentNullException.ThrowIfNull(expectedTenant);

        EnvelopeRejection? rejection = FrontMatterReader.Read(file, out FrontMatterMapping map, out ReadOnlyMemory<byte> body);
        return rejection is not null
            ? EnvelopeResult.Rejected(rejection)
            : Interpret(map, body, expectedTenant);
    }

    /// <summary>
    /// Reads the sender of a file leniently, so a rejection report can be addressed even when the envelope itself is
    /// refused (§4 "Signature", deliverable 04): the top-level <c>from</c> scalar when the front matter can be read and the
    /// value is a machine label; otherwise <see langword="null"/>. Never throws for any byte input.
    /// </summary>
    /// <param name="file">The file bytes, read as-is from the bus.</param>
    /// <returns>The sender, or <see langword="null"/> when it cannot be read.</returns>
    internal static MachineName? PeekFrom(ReadOnlyMemory<byte> file)
    {
        if (FrontMatterReader.Read(file, out FrontMatterMapping map, out _) is not null)
        {
            return null;
        }

        return map.Entries.TryGetValue("from", out FrontMatterNode? node)
            && node is FrontMatterScalar scalar
            && MachineName.TryParse(scalar.Value, out MachineName? from)
            ? from
            : null;
    }

    /// <summary>
    /// Reads the header scalars of a file that may not verify or even parse (deliverable 08's inventory: an unverifiable report is still
    /// listed with what its header says). Each field is typed when parsable and <see langword="null"/> otherwise; never the body.
    /// </summary>
    /// <param name="file">The file bytes.</param>
    /// <returns>The peeked header, or <see langword="null"/> when the file is not a front-matter document at all.</returns>
    internal static PeekedHeader? PeekHeader(ReadOnlyMemory<byte> file)
    {
        if (FrontMatterReader.Read(file, out FrontMatterMapping map, out _) is not null)
        {
            return null;
        }

        string? Scalar(string key) => map.Entries.TryGetValue(key, out FrontMatterNode? node) && node is FrontMatterScalar scalar ? scalar.Value : null;
        return new PeekedHeader(
            EnvelopeWire.TryFromWire(Scalar("type"), out EnvelopeType type) ? type : null,
            MachineName.TryParse(Scalar("from"), out MachineName? from) ? from : null,
            MachineName.TryParse(Scalar("to"), out MachineName? to) ? to : null,
            DateTimeOffset.TryParse(Scalar("created"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset created) ? created : null,
            EnvelopeId.TryParse(Scalar("in_reply_to"), out EnvelopeId? inReplyTo) ? inReplyTo : null,
            EnvelopeWire.TryFromWire(Scalar("status"), out ReportStatus status) ? status : null,
            Scalar("reason"),
            decimal.TryParse(Scalar("cost_usd"), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal cost) ? cost : null);
    }

    /// <summary>Interprets a front-matter tree; <paramref name="signed"/> false skips <c>key_id</c> and <c>sig</c> (factories).</summary>
    internal static EnvelopeResult Interpret(FrontMatterMapping map, ReadOnlyMemory<byte> body, TenantId expectedTenant, bool signed = true)
    {
        var reader = new Reader(map, signed);
        Envelope? envelope = reader.Read(body, expectedTenant);
        return envelope is not null ? EnvelopeResult.Accepted(envelope) : EnvelopeResult.Rejected(reader.Rejection!);
    }

    internal static bool IsSignatureShape(string text)
    {
        if (!text.StartsWith(SignaturePrefix, StringComparison.Ordinal) || text.Length != SignaturePrefix.Length + SignatureHexLength)
        {
            return false;
        }

        foreach (char c in text.AsSpan(SignaturePrefix.Length))
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private sealed class Reader(FrontMatterMapping map, bool signed)
    {
        public EnvelopeRejection? Rejection { get; private set; }

        public Envelope? Read(ReadOnlyMemory<byte> body, TenantId expectedTenant)
        {
            // 2. tenant
            if (!Text("tenant", true, out string? tenantText))
            {
                return null;
            }

            if (!TenantId.TryParse(tenantText, out TenantId? tenant))
            {
                return Fail<Envelope>(FieldReader.Invalid("tenant", "must be a lowercase label"));
            }

            if (tenant != expectedTenant)
            {
                return Fail<Envelope>(new EnvelopeRejection(EnvelopeRejectionReason.TenantMismatch, "tenant", "tenant differs from the receiver's tenant"));
            }

            // 3. schema
            if (!Text("schema", true, out string? schemaText))
            {
                return null;
            }

            if (!FieldReader.TryInt(schemaText!, out int schema) || schema < 1)
            {
                return Fail<Envelope>(FieldReader.Invalid("schema", "must be a positive integer"));
            }

            if (schema > SupportedSchema)
            {
                return Fail<Envelope>(new EnvelopeRejection(EnvelopeRejectionReason.SchemaUnsupported, "schema", "schema major version is not supported"));
            }

            // 4. type
            if (!Text("type", true, out string? typeText))
            {
                return null;
            }

            if (!EnvelopeWire.TryFromWire(typeText, out EnvelopeType type))
            {
                return Fail<Envelope>(FieldReader.Invalid("type", "must be job, report, context, item, status, question, decision, mandate, withdrawal or progress"));
            }

            // 5. key_id
            KeyId? keyId = null;
            if (signed)
            {
                if (!Text("key_id", true, out string? keyIdText))
                {
                    return null;
                }

                if (!KeyId.TryParse(keyIdText, out keyId))
                {
                    return Fail<Envelope>(FieldReader.Invalid("key_id", "must be <tenant>/<n>"));
                }

                if (keyId.Tenant != tenant)
                {
                    return Fail<Envelope>(new EnvelopeRejection(EnvelopeRejectionReason.KeyIdTenantMismatch, "key_id", "key_id belongs to another tenant"));
                }
            }

            // 6. common fields, then per-type fields
            EnvelopeHeader? header = ReadHeader(tenant, type);
            if (header is null)
            {
                return null;
            }

            JobFields? job = null;
            ReportFields? report = null;
            ContextFields? context = null;
            ItemFields? item = null;
            StatusFields? status = null;
            QuestionFields? question = null;
            DecisionFields? decision = null;
            MandateFields? mandate = null;
            ProgressFields? progress = null;
            bool ok = type switch
            {
                EnvelopeType.Progress => ReadProgress(out progress, header, body),
                EnvelopeType.Job => ReadJob(out job),
                EnvelopeType.Report => ReadReport(out report),
                EnvelopeType.Item => ReadItem(out item, body),
                EnvelopeType.Status => ReadStatus(out status, header, body),
                EnvelopeType.Question => ReadQuestion(out question, header, body),
                EnvelopeType.Decision => ReadDecision(out decision, header, body),
                EnvelopeType.Mandate => ReadMandate(out mandate, header, body),
                EnvelopeType.Withdrawal => ReadWithdrawal(body),
                _ => ReadContext(out context),
            };
            if (!ok)
            {
                return null;
            }

            // 7. sig shape
            string? signature = signed ? ReadSignature() : null;
            return signed && signature is null
                ? null
                : new Envelope(schema, type, header, job, report, context, item, status, question, decision, mandate, keyId, signature, map, body) { Progress = progress };
        }

        private EnvelopeHeader? ReadHeader(TenantId tenant, EnvelopeType type)
        {
            if (!Text("id", true, out string? idText))
            {
                return null;
            }

            if (!EnvelopeId.TryParse(idText, out EnvelopeId? id))
            {
                return Fail<EnvelopeHeader>(FieldReader.Invalid("id", "must be a ULID"));
            }

            MachineName? from = Machine("from");
            MachineName? to = from is null ? null : Machine("to");
            if (to is null || !Timestamp("created", true, out DateTimeOffset? created))
            {
                return null;
            }

            if (!Text("in_reply_to", type is EnvelopeType.Report or EnvelopeType.Decision or EnvelopeType.Withdrawal or EnvelopeType.Progress, out string? inReplyToText))
            {
                return null;
            }

            EnvelopeId? inReplyTo = null;
            if (inReplyToText is not null && !EnvelopeId.TryParse(inReplyToText, out inReplyTo))
            {
                return Fail<EnvelopeHeader>(FieldReader.Invalid("in_reply_to", "must be a ULID"));
            }

            if (!Text("priority", false, out string? priorityText))
            {
                return null;
            }

            EnvelopePriority priority = EnvelopePriority.Normal;
            if (priorityText is not null && !EnvelopeWire.TryFromWire(priorityText, out priority))
            {
                return Fail<EnvelopeHeader>(FieldReader.Invalid("priority", "must be low, normal or high"));
            }

            return new EnvelopeHeader(tenant, id, from!, to, created!.Value, priority, inReplyTo);
        }

        private bool ReadJob(out JobFields? job)
        {
            job = null;
            if (!Text("project", true, out string? project)
                || !Text("agent", false, out string? agent)
                || !Bool("worktree", out bool? worktree)
                || !List("allowed_tools", out IReadOnlyList<string>? allowedTools)
                || !List("report_back", out IReadOnlyList<string>? reportBack)
                || !Int("timeout_minutes", 1, out int? timeout)
                || !Timestamp("deadline", false, out DateTimeOffset? deadline)
                || !Int("attempt", 1, out int? attempt)
                || !Text("branch", false, out string? branch)
                || !Text("description", false, out string? description)
                || !MandateRef(out EnvelopeId? mandate, out string? step)
                || !Text("base", false, out string? baseBranch))
            {
                return false;
            }

            // Spec 62 §8: a clone carries no worktree, agent, tools, branch, base, continuation or file; checked before those fields' own
            // rules, so the refusal names the field that makes no sense for the kind.
            if (!Text("kind", false, out string? kindWire)
                || (kindWire == EnvelopeWire.ToWire(JobKind.ProjectAdd) && !ProjectAddShape(project!, worktree, agent, allowedTools, branch, baseBranch)))
            {
                return false;
            }

            // Spec 53: `branch` only with `worktree: true` and of the §4 shape; `description` one line. An empty value is absent (§4 null rule).
            if (branch is not null && (worktree != true || !JobBranchRules.IsValidBranch(branch)))
            {
                return Reject(FieldReader.Invalid("branch", worktree == true ? JobBranchRules.BranchRule : "requires worktree: true"));
            }

            if (description is not null && !JobBranchRules.IsValidDescription(description))
            {
                return Reject(FieldReader.Invalid("description", JobBranchRules.DescriptionRule));
            }

            if (baseBranch is not null && !IsBranch(baseBranch))
            {
                return Reject(FieldReader.Invalid("base", "must be a branch name"));
            }

            if (!Text("deliver", false, out string? deliverText))
            {
                return false;
            }

            JobDelivery deliver = JobDelivery.Run;
            if (deliverText is not null && !EnvelopeWire.TryFromWire(deliverText, out deliver))
            {
                return Reject(FieldReader.Invalid("deliver", "must be run or session"));
            }

            if (!ReadKind(out JobKind kind, out string? fetchPath, out string? fetchRef) || !ReadCommand(kind, out string? command))
            {
                return false;
            }

            // Deliverable 48: a problem job runs in a worktree only, so the node commits on zyggy/<id> and never on another branch.
            if (kind == JobKind.Problem && worktree != true)
            {
                return Reject(FieldReader.Invalid("kind", "kind problem requires worktree: true"));
            }

            if (!ReadContinue(kind, worktree == true, out int? maxTurns, out EnvelopeId? continueFrom)
                || !ReadModel(kind, out string? model)
                || !JobType(out string? jobType)
                || !AttachedFile(out string? fileName, out string? fileSha256)
                || !ReadProjectAdd(kind, out string? cloneUrl, out string? devRoot))
            {
                return false;
            }

            // Spec 62 §7: a file travels with a model job only.
            if (fileName is not null && kind != JobKind.Model)
            {
                return Reject(FieldReader.Invalid("file_name", "requires kind: model"));
            }

            job = new JobFields(project!, agent, worktree ?? false, allowedTools, reportBack, timeout, deadline, attempt ?? 1, branch, description, mandate, step, baseBranch, deliver, kind, fetchPath, fetchRef, command, maxTurns, continueFrom, model, jobType, fileName, fileSha256, cloneUrl, devRoot);
            return true;
        }

        // Spec 62 §8: the fields a project_add job may not carry are schema_unsupported, naming the first; its project is the registry
        // name the new project will have, never a path.
        private bool ProjectAddShape(string project, bool? worktree, string? agent, IReadOnlyList<string>? allowedTools, string? branch, string? baseBranch)
        {
            string? forbidden = worktree == true ? "worktree"
                : agent is not null ? "agent"
                : allowedTools is not null ? "allowed_tools"
                : branch is not null ? "branch"
                : baseBranch is not null ? "base"
                : null;
            foreach (string key in (string[])["continue", "file_name", "file_sha256"])
            {
                if (!Text(key, false, out string? value))
                {
                    return false;
                }

                forbidden ??= value is null ? null : key;
            }

            if (forbidden is not null)
            {
                return Reject(new EnvelopeRejection(EnvelopeRejectionReason.SchemaUnsupported, forbidden, forbidden + " is not allowed with kind: project_add"));
            }

            return Registry.ProjectName.IsLabel(project) || Reject(FieldReader.Invalid("project", "must be a registry name ([a-z0-9-]) with kind: project_add"));
        }

        // Spec 62 §8: `clone_url` is mandatory on a project_add job and refused on any other kind, as is `dev_root`; whether this node may
        // clone from the URL, and whether the root is one of its devRoots, are the node's checks, so those refusals are reported.
        private bool ReadProjectAdd(JobKind kind, out string? cloneUrl, out string? devRoot)
        {
            devRoot = null;
            if (!Text("clone_url", false, out cloneUrl) || !Text("dev_root", false, out devRoot))
            {
                return false;
            }

            if (kind != JobKind.ProjectAdd)
            {
                return cloneUrl is not null ? Reject(FieldReader.Invalid("clone_url", "requires kind: project_add"))
                    : devRoot is null || Reject(FieldReader.Invalid("dev_root", "requires kind: project_add"));
            }

            if (cloneUrl is null)
            {
                return Reject(new EnvelopeRejection(EnvelopeRejectionReason.MissingField, "clone_url", "clone_url is missing"));
            }

            return CloneUrls.IsValid(cloneUrl) || Reject(FieldReader.Invalid("clone_url", CloneUrls.Rule));
        }

        // Spec 50: `model` is a full Claude Code id (never an alias) on a model job only; whether this node allows it is the node's check.
        private bool ReadModel(JobKind kind, out string? model)
        {
            if (!Text("model", false, out model))
            {
                return false;
            }

            if (model is null)
            {
                return true;
            }

            if (!RunsModel(kind))
            {
                return Reject(FieldReader.Invalid("model", "requires kind: model"));
            }

            return JobModelRules.IsValidModel(model) || Reject(FieldReader.Invalid("model", JobModelRules.ModelRule));
        }

        // Spec 59 slice 6, spec 50: model, max_turns and continue belong to a job that runs the model — kind model, or (deliverable 48) problem.
        private static bool RunsModel(JobKind kind) => kind is JobKind.Model or JobKind.Problem;

        // Spec 50: the informational `job_type` label a job carries and its report copies.
        private bool JobType(out string? jobType) =>
            Text("job_type", false, out jobType)
            && (jobType is null || JobModelRules.IsValidJobType(jobType) || Reject(FieldReader.Invalid("job_type", JobModelRules.JobTypeRule)));

        // Spec 59 slice 6: `max_turns` (at least 1) and `continue` (a job id, only with `worktree: true`) belong to a model job alone;
        // the node's ceiling on `max_turns` is the node's own check, reported, not a parse rule.
        private bool ReadContinue(JobKind kind, bool worktree, out int? maxTurns, out EnvelopeId? continueFrom)
        {
            continueFrom = null;
            if (!Int("max_turns", 1, out maxTurns) || !Text("continue", false, out string? continueText))
            {
                return false;
            }

            if (maxTurns is not null && !RunsModel(kind))
            {
                return Reject(FieldReader.Invalid("max_turns", "requires kind: model"));
            }

            if (continueText is null)
            {
                return true;
            }

            if (!RunsModel(kind))
            {
                return Reject(FieldReader.Invalid("continue", "requires kind: model"));
            }

            if (!worktree)
            {
                return Reject(FieldReader.Invalid("continue", "requires worktree: true"));
            }

            return EnvelopeId.TryParse(continueText, out continueFrom) || Reject(FieldReader.Invalid("continue", "must be a job id (ULID)"));
        }

        // Spec 59 slice 2: `command` is a name ([a-z0-9-]), mandatory on a command job and refused on any other kind. Whether the node
        // lists it is the node's check (schema_unsupported: unknown command), so that refusal is reported, not dropped.
        private bool ReadCommand(JobKind kind, out string? command)
        {
            if (!Text("command", false, out command))
            {
                return false;
            }

            if (kind == JobKind.Command && command is null)
            {
                return Reject(new EnvelopeRejection(EnvelopeRejectionReason.MissingField, "command", "command is missing"));
            }

            if (kind != JobKind.Command && command is not null)
            {
                return Reject(FieldReader.Invalid("command", "requires kind: command"));
            }

            return command is null || JobCommands.IsName(command) || Reject(FieldReader.Invalid("command", "must be a name of a-z, 0-9 and -"));
        }

        // Spec 59: `kind` (model when absent); `fetch_path` is mandatory on a fetch and refused on any other kind, `fetch_ref` a branch
        // name on a fetch only. The path's safety is the node's check (schema_unsupported), so a refusal there is reported, not dropped.
        private bool ReadKind(out JobKind kind, out string? fetchPath, out string? fetchRef)
        {
            kind = JobKind.Model;
            fetchPath = null;
            fetchRef = null;
            if (!Text("kind", false, out string? kindText))
            {
                return false;
            }

            if (kindText is not null && !EnvelopeWire.TryFromWire(kindText, out kind))
            {
                return Reject(FieldReader.Invalid("kind", "must be model, fetch, command, project_add or problem"));
            }

            if (!Text("fetch_path", false, out fetchPath) || !Text("fetch_ref", false, out fetchRef))
            {
                return false;
            }

            if (kind == JobKind.Fetch && fetchPath is null)
            {
                return Reject(new EnvelopeRejection(EnvelopeRejectionReason.MissingField, "fetch_path", "fetch_path is missing"));
            }

            if (kind != JobKind.Fetch && fetchPath is not null)
            {
                return Reject(FieldReader.Invalid("fetch_path", "requires kind: fetch"));
            }

            if (fetchRef is not null && kind != JobKind.Fetch)
            {
                return Reject(FieldReader.Invalid("fetch_ref", "requires kind: fetch"));
            }

            return fetchRef is null || IsBranch(fetchRef) || Reject(FieldReader.Invalid("fetch_ref", "must be a branch name"));
        }

        // Deliverable 18: the optional `mandate` and `step` a job carries and its report copies.
        private bool MandateRef(out EnvelopeId? mandate, out string? step)
        {
            mandate = null;
            step = null;
            if (!Text("mandate", false, out string? mandateText))
            {
                return false;
            }

            if (mandateText is not null && !EnvelopeId.TryParse(mandateText, out mandate))
            {
                return Reject(FieldReader.Invalid("mandate", "must be a ULID"));
            }

            if (!Text("step", false, out step))
            {
                return false;
            }

            return step is null || IsStep(step) || Reject(FieldReader.Invalid("step", "must be 1 to 60 lowercase letters, digits, spaces or hyphens"));
        }

        // Deliverable 18: a mandate comes from Central, has an empty body, and states every limit of the work it allows.
        private bool ReadMandate(out MandateFields? mandate, EnvelopeHeader header, ReadOnlyMemory<byte> body)
        {
            mandate = null;
            if (header.From != MachineName.Central)
            {
                return Reject(FieldReader.Invalid("from", "must be central"));
            }

            if (!Text("project", true, out string? project))
            {
                return false;
            }

            if (!IsRegistryName(project!))
            {
                return Reject(FieldReader.Invalid("project", "must be a registry name of at most 100 characters"));
            }

            if (!LineField("goal", SupervisionLimits.LineMax, out string? goal)
                || !Text("spec", false, out string? spec)
                || !Text("spec_commit", false, out string? specCommit))
            {
                return false;
            }

            if (spec is not null && !IsRelativePath(spec))
            {
                return Reject(FieldReader.Invalid("spec", "must be a repository-relative path with / separators"));
            }

            if (specCommit is not null && (specCommit.Length != 40 || !IsCommit(specCommit)))
            {
                return Reject(FieldReader.Invalid("spec_commit", "must be 40 lowercase hexadecimal characters"));
            }

            if (spec is null != specCommit is null)
            {
                return Reject(FieldReader.Invalid(spec is null ? "spec_commit" : "spec", "spec and spec_commit come together"));
            }

            if (!List("branches", out IReadOnlyList<string>? branches))
            {
                return false;
            }

            if (branches is not null && (branches.Count > SupervisionLimits.BranchesMax || branches.Any(b => !IsBranch(b))))
            {
                return Reject(FieldReader.Invalid("branches", "must be at most 5 branch names"));
            }

            if (!List("allowed_tools", out IReadOnlyList<string>? allowedTools))
            {
                return false;
            }

            if (allowedTools is null)
            {
                return Reject(new EnvelopeRejection(EnvelopeRejectionReason.MissingField, "allowed_tools", "allowed_tools is missing"));
            }

            if (!Ranged("max_jobs", 1, SupervisionLimits.MaxJobsMax, null, out int maxJobs)
                || !Ranged("max_jobs_per_hour", 1, SupervisionLimits.MaxJobsPerHourMax, MandateFields.DefaultMaxJobsPerHour, out int perHour)
                || !Ranged("max_jobs_per_step", 1, SupervisionLimits.MaxJobsPerStepMax, MandateFields.DefaultMaxJobsPerStep, out int perStep)
                || !Timestamp("expires", true, out DateTimeOffset? expires))
            {
                return false;
            }

            if (expires <= header.Created || expires > header.Created + SupervisionLimits.MandateLifetimeMax)
            {
                return Reject(FieldReader.Invalid("expires", "must be after created and at most 7 days after it"));
            }

            if (!List("grants", out IReadOnlyList<string>? grantTexts))
            {
                return false;
            }

            var grants = new List<MandateGrant>();
            foreach (string text in grantTexts ?? [])
            {
                if (!EnvelopeWire.TryFromWire(text, out MandateGrant grant) || grants.Contains(grant))
                {
                    return Reject(FieldReader.Invalid("grants", "must be distinct members of accept, merge, release, deploy"));
                }

                grants.Add(grant);
            }

            if (!Bool("sessions", out bool? sessions))
            {
                return false;
            }

            // Spec 67, BR-14: the optional `renews`, the mandate this one renews.
            if (!Text("renews", false, out string? renewsText))
            {
                return false;
            }

            EnvelopeId? renews = null;
            if (renewsText is not null && (!EnvelopeId.TryParse(renewsText, out renews) || renews == header.Id))
            {
                return Reject(FieldReader.Invalid("renews", "must be the ULID of another mandate"));
            }

            // Spec 70, BR-11: the optional list of the work's calls the ceiling did not cover at the grant.
            if (!List("missing_needs", out IReadOnlyList<string>? missingNeeds))
            {
                return false;
            }

            if (missingNeeds is not null
                && (missingNeeds.Count is 0 or > MandateFields.MissingNeedsMax
                    || missingNeeds.Any(n => n.Length is 0 or > MandateFields.MissingNeedLengthMax || n.Any(char.IsControl))))
            {
                return Reject(FieldReader.Invalid("missing_needs", "must be 1-40 entries of 1-220 printable characters"));
            }

            if (!body.IsEmpty)
            {
                return Reject(FieldReader.Invalid("body", "must be empty"));
            }

            mandate = new MandateFields(project!, goal!, allowedTools, maxJobs, expires!.Value, spec, specCommit, branches, perHour, perStep, grantTexts is null ? null : grants, sessions ?? false)
            {
                Renews = renews,
                MissingNeeds = missingNeeds ?? [],
            };
            return true;
        }

        private bool Ranged(string key, int minimum, int maximum, int? fallback, out int value)
        {
            value = fallback ?? 0;
            if (!Text(key, fallback is null, out string? text))
            {
                return false;
            }

            if (text is null)
            {
                return true;
            }

            return (FieldReader.TryInt(text, out value) && value >= minimum && value <= maximum)
                || Reject(FieldReader.Invalid(key, "must be an integer from " + minimum.ToString(CultureInfo.InvariantCulture) + " to " + maximum.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>A branch name a mandate or a job may carry: a cautious subset of git's ref-name rules.</summary>
        private static bool IsBranch(string text) => FetchPaths.IsBranch(text);

        private bool ReadReport(out ReportFields? report)
        {
            report = null;
            if (!Text("status", true, out string? statusText))
            {
                return false;
            }

            if (!EnvelopeWire.TryFromWire(statusText, out ReportStatus status))
            {
                return Reject(FieldReader.Invalid("status", "must be done, failed, timeout or rejected"));
            }

            if (!Text("reason", status != ReportStatus.Done, out string? reason))
            {
                return false;
            }

            if (status == ReportStatus.Done && reason is not null)
            {
                return Reject(FieldReader.Invalid("reason", "must be absent when status is done"));
            }

            if (reason is not null && !IsReasonToken(reason))
            {
                return Reject(FieldReader.Invalid("reason", "must be a snake_case token"));
            }

            if (!Timestamp("started", false, out DateTimeOffset? started)
                || !Timestamp("finished", false, out DateTimeOffset? finished)
                || !Int("duration_seconds", 0, out int? duration)
                || !Decimal("cost_usd", out decimal? cost)
                || !Int("input_tokens", 0, out int? inputTokens)
                || !Int("output_tokens", 0, out int? outputTokens)
                || !Int("num_turns", 0, out int? numTurns)
                || !Int("max_turns", 1, out int? maxTurns)
                || !Int("cache_write_tokens", 0, out int? cacheWriteTokens)
                || !Int("cache_read_tokens", 0, out int? cacheReadTokens)
                || !Text("model", false, out string? model)
                || !List("files_changed", out IReadOnlyList<string>? filesChanged)
                || !Text("diff_ref", false, out string? diffRef)
                || !MandateRef(out EnvelopeId? mandate, out string? step))
            {
                return false;
            }

            // Spec 59 (Q2): the attached file's name and hash come together.
            if (!AttachedFile(out string? fileName, out string? fileSha256) || !JobType(out string? jobType))
            {
                return false;
            }

            // Spec 67 BR-6: work_status is done or absent, and only beside a status that is not done.
            if (!Text("work_status", false, out string? workText))
            {
                return false;
            }

            ReportStatus? workStatus = null;
            if (workText is not null)
            {
                if (!string.Equals(workText, EnvelopeWire.ToWire(ReportStatus.Done), StringComparison.Ordinal) || status == ReportStatus.Done)
                {
                    return Reject(FieldReader.Invalid("work_status", "must be done, and only when status is not done"));
                }

                workStatus = ReportStatus.Done;
            }

            report = new ReportFields(status, reason, started, finished, duration, cost, inputTokens, outputTokens, numTurns, model, filesChanged, diffRef, mandate, step, fileName, fileSha256, maxTurns, cacheWriteTokens, cacheReadTokens, jobType, workStatus);
            return true;
        }

        // Spec 59 (Q2) on a report, spec 62 §7 on a job: an attached file's name (one path segment) and hash come together.
        private bool AttachedFile(out string? fileName, out string? fileSha256)
        {
            fileSha256 = null;
            if (!Text("file_name", false, out fileName) || !Text("file_sha256", false, out fileSha256))
            {
                return false;
            }

            if (fileName is not null && !FetchPaths.IsFileName(fileName))
            {
                return Reject(FieldReader.Invalid("file_name", "must be one path segment of at most 200 characters"));
            }

            if (fileSha256 is not null && (fileSha256.Length != 64 || !fileSha256.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'))))
            {
                return Reject(FieldReader.Invalid("file_sha256", "must be 64 lowercase hexadecimal characters"));
            }

            return fileName is null == fileSha256 is null
                || Reject(FieldReader.Invalid(fileName is null ? "file_name" : "file_sha256", "file_name and file_sha256 come together"));
        }

        private bool ReadContext(out ContextFields? context)
        {
            context = null;
            if (!Text("scope", true, out string? scopeText))
            {
                return false;
            }

            if (!ContextScope.TryParse(scopeText, out ContextScope? scope))
            {
                return Reject(FieldReader.Invalid("scope", "must be project:<name>, machine or general"));
            }

            context = new ContextFields(scope);
            return true;
        }

        // Deliverable 18: a status goes to Central, has an empty body, four mandatory fields and five optional ones (detail: full).
        private bool ReadStatus(out StatusFields? status, EnvelopeHeader header, ReadOnlyMemory<byte> body)
        {
            status = null;
            if (header.To != MachineName.Central)
            {
                return Reject(FieldReader.Invalid("to", "must be central"));
            }

            if (!Text("project", true, out string? project))
            {
                return false;
            }

            if (project!.Length > 100 || !project.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return Reject(FieldReader.Invalid("project", "must be a registry name of at most 100 characters"));
            }

            if (!Text("session", true, out string? session))
            {
                return false;
            }

            if (session!.Length != 8 || !session.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9')))
            {
                return Reject(FieldReader.Invalid("session", "must be 8 lowercase letters or digits"));
            }

            if (!Timestamp("since", true, out DateTimeOffset? since)
                || !Timestamp("activity", true, out DateTimeOffset? activity)
                || !Text("branch", false, out string? branch))
            {
                return false;
            }

            if (branch is not null && (branch.Length is 0 or > 200 || branch.Any(char.IsControl)))
            {
                return Reject(FieldReader.Invalid("branch", "must be 1 to 200 characters without control characters"));
            }

            if (!Text("head", false, out string? head))
            {
                return false;
            }

            if (head is not null && (head.Length is < 7 or > 40 || !head.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'))))
            {
                return Reject(FieldReader.Invalid("head", "must be 7 to 40 lowercase hexadecimal characters"));
            }

            if (!Int("dirty", 0, out int? dirty) || !Text("spec", false, out string? spec))
            {
                return false;
            }

            if (spec is not null && !IsRelativePath(spec))
            {
                return Reject(FieldReader.Invalid("spec", "must be a repository-relative path with / separators"));
            }

            if (!Text("step", false, out string? step))
            {
                return false;
            }

            if (step is not null && (step.Length is 0 or > 60 || !step.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or ' ' or '-')))
            {
                return Reject(FieldReader.Invalid("step", "must be 1 to 60 lowercase letters, digits, spaces or hyphens"));
            }

            if (!body.IsEmpty)
            {
                return Reject(FieldReader.Invalid("body", "must be empty"));
            }

            status = new StatusFields(project, session, since!.Value, activity!.Value, branch, head, dirty, spec, step);
            return true;
        }

        // Deliverable 18: a question goes to Central; exactly one of session and job names the asker; the body is the question.
        private bool ReadQuestion(out QuestionFields? question, EnvelopeHeader header, ReadOnlyMemory<byte> body)
        {
            question = null;
            if (header.To != MachineName.Central)
            {
                return Reject(FieldReader.Invalid("to", "must be central"));
            }

            if (!Text("project", true, out string? project))
            {
                return false;
            }

            if (!IsRegistryName(project!))
            {
                return Reject(FieldReader.Invalid("project", "must be a registry name of at most 100 characters"));
            }

            if (!LineField("default", SupervisionLimits.LineMax, out string? fallback) || !List("options", out IReadOnlyList<string>? options))
            {
                return false;
            }

            if (options is not null && (options.Count > SupervisionLimits.OptionsMax || options.Any(o => !IsLine(o, SupervisionLimits.LineMax))))
            {
                return Reject(FieldReader.Invalid("options", "must be at most 5 lines of at most 200 characters"));
            }

            if (!Text("session", false, out string? session) || !Text("job", false, out string? jobText))
            {
                return false;
            }

            if (session is null && jobText is null)
            {
                return Reject(new EnvelopeRejection(EnvelopeRejectionReason.MissingField, "session", "session or job is missing"));
            }

            if (session is not null && jobText is not null)
            {
                return Reject(FieldReader.Invalid("job", "must be absent when session is present"));
            }

            if (session is not null && !IsSession(session))
            {
                return Reject(FieldReader.Invalid("session", "must be 8 lowercase letters or digits"));
            }

            EnvelopeId? job = null;
            if (jobText is not null && !EnvelopeId.TryParse(jobText, out job))
            {
                return Reject(FieldReader.Invalid("job", "must be a ULID"));
            }

            if (!IsBody(body, SupervisionLimits.QuestionMax))
            {
                return Reject(FieldReader.Invalid("body", "must be 1 to 600 characters"));
            }

            // Deliverable 48: one topic, memory; a memory question has no options and the fixed default.
            if (!Text("topic", false, out string? topic))
            {
                return false;
            }

            if (topic is not null && !string.Equals(topic, QuestionFields.MemoryTopic, StringComparison.Ordinal))
            {
                return Reject(FieldReader.Invalid("topic", "must be memory"));
            }

            if (topic is not null && options is { Count: > 0 })
            {
                return Reject(FieldReader.Invalid("options", "must be absent for topic memory"));
            }

            if (topic is not null && !string.Equals(fallback, QuestionFields.MemoryDefault, StringComparison.Ordinal))
            {
                return Reject(FieldReader.Invalid("default", "must be '" + QuestionFields.MemoryDefault + "' for topic memory"));
            }

            question = new QuestionFields(project!, fallback!, options ?? [], session, job, topic);
            return true;
        }

        // Deliverable 18: a decision comes from Central and always answers something; the body says what and why.
        private bool ReadDecision(out DecisionFields? decision, EnvelopeHeader header, ReadOnlyMemory<byte> body)
        {
            decision = null;
            if (header.From != MachineName.Central)
            {
                return Reject(FieldReader.Invalid("from", "must be central"));
            }

            if (!Text("kind", true, out string? kindText))
            {
                return false;
            }

            if (!EnvelopeWire.TryFromWire(kindText, out DecisionKind kind))
            {
                return Reject(FieldReader.Invalid("kind", "must be answer, accept, correct, next, stop, escalate, refuse or resume"));
            }

            if (!Text("basis", true, out string? basisText))
            {
                return false;
            }

            if (!EnvelopeWire.TryFromWire(basisText, out DecisionBasis basis))
            {
                return Reject(FieldReader.Invalid("basis", "must be verified or reported"));
            }

            if (!LineField("undo", SupervisionLimits.LineMax, out string? undo) || !Text("mandate", false, out string? mandateText))
            {
                return false;
            }

            EnvelopeId? mandate = null;
            if (mandateText is not null && !EnvelopeId.TryParse(mandateText, out mandate))
            {
                return Reject(FieldReader.Invalid("mandate", "must be a ULID"));
            }

            if (!Text("project", false, out string? project))
            {
                return false;
            }

            if (project is not null && !IsRegistryName(project))
            {
                return Reject(FieldReader.Invalid("project", "must be a registry name of at most 100 characters"));
            }

            if (!Text("step", false, out string? step))
            {
                return false;
            }

            if (step is not null && !IsStep(step))
            {
                return Reject(FieldReader.Invalid("step", "must be 1 to 60 lowercase letters, digits, spaces or hyphens"));
            }

            if (!List("evidence", out IReadOnlyList<string>? evidence))
            {
                return false;
            }

            if (evidence is not null && (evidence.Count > SupervisionLimits.EvidenceMax || evidence.Any(e => !EnvelopeId.TryParse(e, out _) && !IsCommit(e))))
            {
                return Reject(FieldReader.Invalid("evidence", "must be at most 10 envelope ids or commit shas"));
            }

            if (!IsBody(body, SupervisionLimits.DecisionMax))
            {
                return Reject(FieldReader.Invalid("body", "must be 1 to 1200 characters"));
            }

            // Spec 67, BR-12: a provisional decision is an answer, correct or next under a mandate.
            if (!Bool("provisional", out bool? provisional))
            {
                return false;
            }

            if (provisional == true && (mandate is null || kind is not (DecisionKind.Answer or DecisionKind.Correct or DecisionKind.Next)))
            {
                return Reject(FieldReader.Invalid("provisional", "is an answer, correct or next under a mandate"));
            }

            // Spec 70, BR-6: who wrote it, optional.
            if (!Text("by", false, out string? byText))
            {
                return false;
            }

            DecisionAuthor? by = null;
            if (byText is not null)
            {
                if (!EnvelopeWire.TryFromWire(byText, out DecisionAuthor writer))
                {
                    return Reject(FieldReader.Invalid("by", "must be node, run or session"));
                }

                by = writer;
            }

            // Spec 70, BR-10: the owner's extra jobs for a step, 1 to 4, on a next under a mandate that names the step.
            if (!Int("step_jobs", 1, out int? stepJobs))
            {
                return false;
            }

            if (stepJobs is not null && (stepJobs > 4 || kind != DecisionKind.Next || mandate is null || step is null))
            {
                return Reject(FieldReader.Invalid("step_jobs", "is 1 to 4, on a next under a mandate that names a step"));
            }

            decision = new DecisionFields(kind, basis, undo!, mandate, project, step, evidence) { Provisional = provisional == true, By = by, StepJobs = stepJobs };
            return true;
        }

        // Deliverable 61: a withdrawal carries no field beyond the common ones (in_reply_to, mandatory, is the job); its body is empty
        // or the one --why line of 1–200 characters, ended by one line break.
        private bool ReadWithdrawal(ReadOnlyMemory<byte> body)
        {
            if (body.IsEmpty)
            {
                return true;
            }

            string text = System.Text.Encoding.UTF8.GetString(body.Span);
            string line = text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text.EndsWith('\n') ? text[..^1] : text;
            return IsLine(line, SupervisionLimits.LineMax) || Reject(FieldReader.Invalid("body", "must be empty or one line of 1 to 200 characters"));
        }

        // Deliverable 65 (BR-1, BR-4): a progress record goes to Central and replies to the job (in_reply_to, checked with the header); its
        // facts are counts and times, a tool name of [A-Za-z0-9_]{1,64} with its tool_since or neither; the body is at most 25 lines of at
        // most 260 characters, data only.
        private bool ReadProgress(out ProgressFields? progress, EnvelopeHeader header, ReadOnlyMemory<byte> body)
        {
            progress = null;
            if (header.To != MachineName.Central)
            {
                return Reject(FieldReader.Invalid("to", "must be central"));
            }

            if (!MandatoryInt("seq", 1, out int seq)
                || !Timestamp("started", true, out DateTimeOffset? started)
                || !MandatoryInt("elapsed_minutes", 0, out int elapsed)
                || !MandatoryInt("limit_minutes", 1, out int limit)
                || !MandatoryInt("turns", 0, out int turns)
                || !MandatoryInt("max_turns", 1, out int maxTurns)
                || !Timestamp("last_activity", true, out DateTimeOffset? lastActivity)
                || !MandatoryInt("blocked", 0, out int blocked)
                || !MandatoryInt("decided_total", 0, out int decidedTotal)
                || !Text("tool", false, out string? tool)
                || !Timestamp("tool_since", false, out DateTimeOffset? toolSince)
                || !Int("lines_withheld", 0, out int? withheld)
                || !Int("commits", 0, out int? commits)
                || !Int("files_touched", 0, out int? filesTouched)
                || !Int("tests_passed", 0, out int? testsPassed)
                || !Int("tests_failed", 0, out int? testsFailed))
            {
                return false;
            }

            // Spec 67 BR-4: the two test numbers come from one line, so together or not at all.
            if (testsPassed is null != testsFailed is null)
            {
                return Reject(FieldReader.Invalid(testsPassed is null ? "tests_failed" : "tests_passed", "tests_passed and tests_failed come together"));
            }

            if (tool is not null && !ProgressRules.IsToolName(tool))
            {
                return Reject(FieldReader.Invalid("tool", "must be 1 to 64 letters, digits or underscores"));
            }

            if (tool is null != toolSince is null)
            {
                return Reject(FieldReader.Invalid(tool is null ? "tool_since" : "tool", "tool and tool_since come together"));
            }

            if (!ProgressRules.IsBody(System.Text.Encoding.UTF8.GetString(body.Span)))
            {
                return Reject(FieldReader.Invalid("body", "must be at most 25 lines of at most 260 characters"));
            }

            progress = new ProgressFields(seq, started!.Value, elapsed, limit, turns, maxTurns, lastActivity!.Value, blocked, decidedTotal, tool, toolSince, withheld)
            {
                Commits = commits,
                FilesTouched = filesTouched,
                TestsPassed = testsPassed,
                TestsFailed = testsFailed,
            };
            return true;
        }

        private bool MandatoryInt(string key, int minimum, out int value)
        {
            value = 0;
            if (!Text(key, true, out _) || !Int(key, minimum, out int? parsed))
            {
                return false;
            }

            value = parsed!.Value;
            return true;
        }

        private static bool IsRegistryName(string text) =>
            text.Length is > 0 and <= 100 && text.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

        private static bool IsSession(string text) => text.Length == 8 && text.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9'));

        private static bool IsStep(string text) =>
            text.Length is > 0 and <= 60 && text.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or ' ' or '-');

        private static bool IsCommit(string text) => text.Length is >= 7 and <= 40 && text.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

        private static bool IsLine(string text, int max) =>
            text.Length > 0 && TextCollapse.CharCount(text) <= max && text.AsSpan().IndexOfAny('\r', '\n') < 0;

        /// <summary>A body of 1 to <paramref name="max"/> characters, line breaks at its end not counted.</summary>
        private static bool IsBody(ReadOnlyMemory<byte> body, int max)
        {
            string text = System.Text.Encoding.UTF8.GetString(body.Span).TrimEnd('\r', '\n');
            return text.Length > 0 && TextCollapse.CharCount(text) <= max;
        }

        private static bool IsRelativePath(string path) =>
            path.Length is > 0 and <= 200
            && path[0] != '/'
            && !path.Contains('\\')
            && !path.Contains(':')
            && !path.Any(char.IsControl)
            && path.Split('/').All(segment => segment.Length > 0 && segment != ".." && segment != ".");

        // Field order (plan 41 Step 1): via, project, slug, drive_name, name, description, source_name, size, sha256, then the body.
        private bool ReadItem(out ItemFields? item, ReadOnlyMemory<byte> body)
        {
            item = null;
            if (!Text("via", true, out string? viaText))
            {
                return false;
            }

            if (!EnvelopeWire.TryFromWire(viaText, out ItemRoute via))
            {
                return Reject(FieldReader.Invalid("via", "must be bus or onedrive"));
            }

            if (!SlugField("project", out Slug? project) || !SlugField("slug", out Slug? slug) || !Text("drive_name", false, out string? driveName))
            {
                return false;
            }

            if (via == ItemRoute.Bus && driveName is not null)
            {
                return Reject(FieldReader.Invalid("drive_name", "must be absent when via is bus"));
            }

            if (via == ItemRoute.OneDrive && driveName is null)
            {
                return Reject(FieldReader.Invalid("drive_name", "must be present when via is onedrive"));
            }

            if (driveName is not null && !IsDriveName(driveName, slug!))
            {
                return Reject(FieldReader.Invalid("drive_name", "must be <slug>.<extension> with an archive item extension"));
            }

            if (!LineField("name", ArchiveLimits.NameMax, out string? name)
                || !LineField("description", ArchiveLimits.DescriptionMax, out string? description)
                || !Text("source_name", true, out string? sourceName))
            {
                return false;
            }

            if (sourceName!.Length > ArchiveLimits.SourceNameMax || sourceName.Any(char.IsControl))
            {
                return Reject(FieldReader.Invalid("source_name", "must be at most 100 characters without control characters"));
            }

            if (!Text("size", true, out string? sizeText))
            {
                return false;
            }

            if (!FieldReader.TryLong(sizeText!, out long size) || size < 1)
            {
                return Reject(FieldReader.Invalid("size", "must be a positive integer"));
            }

            if (!Text("sha256", true, out string? sha256))
            {
                return false;
            }

            if (sha256!.Length != 64 || !sha256.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return Reject(FieldReader.Invalid("sha256", "must be 64 lowercase hexadecimal characters"));
            }

            string? bodyRule = via == ItemRoute.OneDrive
                ? body.IsEmpty ? null : "must be empty when via is onedrive"
                : ItemBody.Check(body.Span, size, sha256, out _);
            if (bodyRule is not null)
            {
                return Reject(FieldReader.Invalid("body", bodyRule));
            }

            item = new ItemFields(project!, slug!, name!, description!, sourceName, size, sha256, via, driveName);
            return true;
        }

        private static bool IsDriveName(string driveName, Slug slug)
        {
            int dot = driveName.LastIndexOf('.');
            return dot > 0
                && driveName.AsSpan(0, dot).SequenceEqual(slug.Value)
                && ArchiveMediaTypeWire.IsItemExtension(driveName[(dot + 1)..]);
        }

        private bool SlugField(string key, out Slug? slug)
        {
            slug = null;
            if (!Text(key, true, out string? text))
            {
                return false;
            }

            return Slug.TryParse(text, out slug) || Reject(FieldReader.Invalid(key, "must be a slug"));
        }

        private bool LineField(string key, int max, out string? text)
        {
            if (!Text(key, true, out text))
            {
                return false;
            }

            return (TextCollapse.CharCount(text!) <= max && text!.AsSpan().IndexOfAny('\r', '\n') < 0)
                || Reject(FieldReader.Invalid(key, "must be one line of at most " + max.ToString(CultureInfo.InvariantCulture) + " characters"));
        }

        private string? ReadSignature()
        {
            if (!map.Entries.TryGetValue("sig", out FrontMatterNode? node) || (node is FrontMatterScalar s && FieldReader.IsNull(s.Value)))
            {
                return Fail<string>(new EnvelopeRejection(EnvelopeRejectionReason.MissingSignature, "sig", "sig is missing"));
            }

            return node is FrontMatterScalar scalar && IsSignatureShape(scalar.Value)
                ? scalar.Value
                : Fail<string>(new EnvelopeRejection(
                    EnvelopeRejectionReason.InvalidSignature, "sig", "sig must be hmac-sha256: followed by 64 hexadecimal characters"));
        }

        private static bool IsReasonToken(string text) =>
            text[0] is >= 'a' and <= 'z' && text.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

        private bool Text(string key, bool mandatory, out string? text) => Ok(FieldReader.Text(map, key, mandatory, out text));

        private bool List(string key, out IReadOnlyList<string>? list) => Ok(FieldReader.StringList(map, key, out list));

        private MachineName? Machine(string key)
        {
            if (!Text(key, true, out string? text))
            {
                return null;
            }

            return MachineName.TryParse(text, out MachineName? machine)
                ? machine
                : Fail<MachineName>(FieldReader.Invalid(key, "must be a lowercase label"));
        }

        private bool Timestamp(string key, bool mandatory, out DateTimeOffset? value)
        {
            value = null;
            if (!Text(key, mandatory, out string? text))
            {
                return false;
            }

            if (text is null)
            {
                return true;
            }

            if (!FieldReader.TryTimestamp(text, out DateTimeOffset parsed))
            {
                return Reject(FieldReader.Invalid(key, "must be an RFC 3339 date-time"));
            }

            value = parsed;
            return true;
        }

        private bool Int(string key, int minimum, out int? value)
        {
            value = null;
            if (!Text(key, false, out string? text))
            {
                return false;
            }

            if (text is null)
            {
                return true;
            }

            if (!FieldReader.TryInt(text, out int parsed) || parsed < minimum)
            {
                return Reject(FieldReader.Invalid(key, minimum > 0 ? "must be a positive integer" : "must be a non-negative integer"));
            }

            value = parsed;
            return true;
        }

        private bool Decimal(string key, out decimal? value)
        {
            value = null;
            if (!Text(key, false, out string? text))
            {
                return false;
            }

            if (text is null)
            {
                return true;
            }

            if (!FieldReader.TryDecimal(text, out decimal parsed) || parsed < 0)
            {
                return Reject(FieldReader.Invalid(key, "must be a non-negative decimal"));
            }

            value = parsed;
            return true;
        }

        private bool Bool(string key, out bool? value)
        {
            value = null;
            if (!Text(key, false, out string? text))
            {
                return false;
            }

            if (text is null)
            {
                return true;
            }

            if (!FieldReader.TryBool(text, out bool parsed))
            {
                return Reject(FieldReader.Invalid(key, "must be true or false"));
            }

            value = parsed;
            return true;
        }

        private bool Ok(EnvelopeRejection? rejection)
        {
            if (rejection is null)
            {
                return true;
            }

            Rejection = rejection;
            return false;
        }

        private T? Fail<T>(EnvelopeRejection rejection)
            where T : class
        {
            Rejection = rejection;
            return null;
        }

        private bool Reject(EnvelopeRejection rejection)
        {
            Rejection = rejection;
            return false;
        }
    }
}
