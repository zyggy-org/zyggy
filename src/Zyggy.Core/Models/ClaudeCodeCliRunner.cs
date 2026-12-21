using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Zyggy.Core.Processes;
using Zyggy.Core.Runs;

namespace Zyggy.Core.Models;

/// <summary>
/// The v1 <see cref="IModelRunner"/>: runs <c>claude -p</c> through <see cref="IProcessRunner"/> with the spec's Invocation
/// contract, the prompt on standard input, and maps every stream outcome to a result. Only cancellation by the caller throws.
/// When the request names a transcript, every stdout line is appended to it as received (spec 06); a transcript that cannot be
/// written is one warning, never a failed run.
/// </summary>
internal sealed partial class ClaudeCodeCliRunner(
    IProcessRunner processes,
    IOptions<ClaudeCodeOptions> options,
    TimeProvider clock,
    ILogger<ClaudeCodeCliRunner>? log = null,
    ModelProcessRecords? records = null) : IModelRunner
{
    private readonly ILogger<ClaudeCodeCliRunner> _log = log ?? NullLogger<ClaudeCodeCliRunner>.Instance;

    /// <summary>How long <c>claude auth status</c> may take before the probe answers "could not tell" (spec 07).</summary>
    private static readonly TimeSpan AuthProbeTimeout = TimeSpan.FromSeconds(30);

    // Recognised from the result text of a failed run; unconfirmed until the first live run (spec AC-30). A wrong guess only
    // changes the detail token, never the outcome.
    private static readonly string[] AuthMarkers = ["invalid api key", "/login", "not logged in", "authentication", "oauth token", "401"];
    private static readonly string[] RateMarkers = ["usage limit", "rate limit", "rate_limit", "429", "overloaded"];

    // Claude Code's error code for a refused model, as captured on 2026-11-23 (spec 50 Q5).
    private const string ModelNotFound = "model_not_found";

    private static readonly HashSet<string> KnownErrorSubtypes =
    [
        ModelFailureDetail.ErrorMaxTurns,
        ModelFailureDetail.ErrorMaxBudgetUsd,
        ModelFailureDetail.ErrorMaxStructuredOutputRetries,
        ModelFailureDetail.ErrorDuringExecution,
    ];

    public async Task<ModelRunResult> RunAsync(ModelRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.Timeout, TimeSpan.Zero);

        var path = options.Value.Path;
        var reader = new StreamJsonReader(request.MaxCaptureBytes);
        var environment = request.Environment.ToDictionary(kv => kv.Key, kv => (string?)kv.Value);
        // No credential reaches a model run unless the request names it (the m365 runs: the headersHelper reads the unit's key copy, D8).
        environment.TryAdd("CREDENTIALS_DIRECTORY", null);
        var transcript = TranscriptWriter.Open(request.TranscriptPath);
        try
        {
            return await RunProcessAsync(request, path, reader, environment, transcript, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            transcript?.Dispose();
            if (transcript?.Failure is { } failure)
            {
                LogTranscriptNotWritten(failure);
            }
        }
    }

    /// <inheritdoc/>
    public async Task<bool?> CheckAuthAsync(CancellationToken cancellationToken)
    {
        var spec = new ProcessSpec(options.Value.Path, ["auth", "status"], Path.GetTempPath())
        {
            // The probe never sees a unit credential (the same rule as a run without a named directory).
            Environment = new Dictionary<string, string?> { ["CREDENTIALS_DIRECTORY"] = null },
            Timeout = AuthProbeTimeout,
            MaxStdoutBytes = 64 * 1024,
        };
        ProcessResult process;
        try
        {
            process = await processes.RunAsync(spec, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // The seam contract: a probe that cannot run is "could not tell", never an exception.
        catch (Exception)
#pragma warning restore CA1031
        {
            LogAuthStatus("unknown (start failed)");
            return null;
        }

        bool? verdict = process.StartFailed || process.TimedOut
            ? null
            : process.ExitCode switch { 0 => true, 1 => false, _ => null };
        LogAuthStatus(verdict switch { true => "logged in", false => "not logged in", null => "unknown" });
        return verdict;
    }

    private async Task<ModelRunResult> RunProcessAsync(
        ModelRunRequest request,
        string path,
        StreamJsonReader reader,
        Dictionary<string, string?> environment,
        TranscriptWriter? transcript,
        CancellationToken cancellationToken)
    {
        // Spec 50 (AC-4): a run held to its model is stopped at the first system event that names another one — before any turn.
        // Spec 61 slice 3: the job runner's own limit (awake time, 24 h of age) stops the session the same way, as a timeout.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, request.LimitReached);
        var mismatch = false;
        string? record = null;
        try
        {
            return await RunRecordedAsync().ConfigureAwait(false);
        }
        finally
        {
            records?.Remove(record);
        }

        async Task<ModelRunResult> RunRecordedAsync()
        {
            var spec = new ProcessSpec(path, ClaudeArguments.Build(request), request.WorkingDirectory)
            {
                Environment = environment,
                StandardInput = request.Prompt,
                Timeout = request.Timeout,
                OnStdoutLine = line =>
                {
                    transcript?.Write(line);
                    reader.Accept(line, clock.GetUtcNow());

                    // Deliverable 65: the facts of the stream so far, for the node's progress record; never the line itself.
                    if (request.OnStreamFacts is { } observe && reader.Facts is { } facts)
                    {
                        observe(facts);
                    }

                    // Deliverable 65 slice 3: the text blocks of an assistant event, where the job's own lines are read; nothing else.
                    if (request.OnAssistantText is { } say)
                    {
                        foreach (var text in reader.LineTexts)
                        {
                            say(text);
                        }
                    }

                    if (!mismatch && request.RequireModel && request.Model is { } asked && reader.Model is { } ran && !Envelope.JobModelRules.IsSameModel(asked, ran))
                    {
                        mismatch = true;
                        // The flag is set at once; the process runner's kill runs off this output thread.
                        _ = stop.CancelAsync();
                    }
                },
                MaxStdoutBytes = request.MaxCaptureBytes,

                // Spec 61 slice 8: the node records the model process it started, so a node killed during the run ends it at its next start.
                OnStarted = records is null ? null : facts => record = records.Add(facts),
            };

            var started = clock.GetTimestamp();
            ProcessResult process;
            try
            {
                process = await processes.RunAsync(spec, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (mismatch)
            {
                return Failed(RunFailureReason.ModelUnavailable, ModelFailureDetail.ModelMismatch, reader, clock.GetElapsedTime(started), null);
            }
            catch (OperationCanceledException) when (request.LimitReached.IsCancellationRequested)
            {
                return Failed(RunFailureReason.Timeout, ModelFailureDetail.Timeout, reader, clock.GetElapsedTime(started), null);
            }
            catch (OperationCanceledException)
            {
                return Failed(RunFailureReason.ClaudeError, ModelFailureDetail.Canceled, reader, clock.GetElapsedTime(started), null);
            }
#pragma warning disable CA1031 // The seam contract: no failure of the model process reaches the caller as an exception.
            catch (Exception)
#pragma warning restore CA1031
            {
                return Failed(RunFailureReason.ClaudeError, ModelFailureDetail.StartFailed, reader, clock.GetElapsedTime(started), null);
            }

            // The process may have ended on its own before the kill landed: the mismatch still decides.
            return mismatch
                ? Failed(RunFailureReason.ModelUnavailable, ModelFailureDetail.ModelMismatch, reader, process.Duration, process.ExitCode)
                : Classify(request, path, process, reader);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "transcript not written: {Detail}")]
    private partial void LogTranscriptNotWritten(string detail);

    [LoggerMessage(Level = LogLevel.Debug, Message = "claude auth status: {Outcome}")]
    private partial void LogAuthStatus(string outcome);

    private static ModelRunResult Classify(ModelRunRequest request, string path, ProcessResult process, StreamJsonReader reader)
    {
        if (process.StartFailed)
        {
            var detail = Path.IsPathRooted(path) && !File.Exists(path) ? ModelFailureDetail.NotFound : ModelFailureDetail.StartFailed;
            return Failed(RunFailureReason.ClaudeError, detail, reader, process.Duration, process.ExitCode);
        }

        if (process.TimedOut)
        {
            return Failed(RunFailureReason.Timeout, ModelFailureDetail.Timeout, reader, process.Duration, process.ExitCode);
        }

        // Spec 50 (AC-5, Q5): Claude Code refuses a model it does not know or the account cannot use with an assistant API-error event
        // `error: model_not_found` (404) and an `is_error` result, exit 1. For a run held to its model that is model_unavailable.
        if (request.RequireModel && string.Equals(reader.AssistantError, ModelNotFound, StringComparison.Ordinal))
        {
            return Failed(RunFailureReason.ModelUnavailable, ModelFailureDetail.ModelRefused, reader, process.Duration, process.ExitCode);
        }

        // Over the capture cap is not a failure (spec 06 ex-Q4): the reader parsed the whole stream; the cap bounds retention only.
        if (!reader.SawResult)
        {
            return Failed(RunFailureReason.ClaudeError, ModelFailureDetail.NoResult, reader, process.Duration, process.ExitCode);
        }

        if (reader.ResultUnparseable)
        {
            return Failed(RunFailureReason.ClaudeError, ModelFailureDetail.UnparseableResult, reader, process.Duration, process.ExitCode);
        }

        if (reader.IsError || reader.Subtype?.StartsWith("error", StringComparison.Ordinal) == true)
        {
            return Failed(RunFailureReason.ClaudeError, ErrorDetail(reader), reader, process.Duration, process.ExitCode);
        }

        if (process.ExitCode is { } code and not 0)
        {
            return Failed(RunFailureReason.ClaudeError, ModelFailureDetail.Exit(code), reader, process.Duration, process.ExitCode);
        }

        if (request.JsonSchema is not null && reader.StructuredOutput is null)
        {
            return Failed(RunFailureReason.ClaudeError, ModelFailureDetail.NoStructuredOutput, reader, process.Duration, process.ExitCode);
        }

        return Result(ModelRunOutcome.Succeeded, null, null, reader, process.Duration, process.ExitCode);
    }

    private static string ErrorDetail(StreamJsonReader reader)
    {
        if (reader.Subtype is { } subtype && KnownErrorSubtypes.Contains(subtype))
        {
            return subtype;
        }

        var text = reader.ResultText ?? string.Empty;
        if (AuthMarkers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            return ModelFailureDetail.Auth;
        }

        return RateMarkers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase))
            ? ModelFailureDetail.RateLimit
            : ModelFailureDetail.IsError;
    }

    private static ModelRunResult Failed(RunFailureReason reason, string detail, StreamJsonReader reader, TimeSpan duration, int? exitCode) =>
        Result(ModelRunOutcome.Failed, reason, detail, reader, duration, exitCode);

    private static ModelRunResult Result(
        ModelRunOutcome outcome,
        RunFailureReason? reason,
        string? detail,
        StreamJsonReader reader,
        TimeSpan duration,
        int? exitCode)
    {
        var result = new ModelRunResult(
            outcome,
            reason,
            detail,
            reader.ResultText,
            reader.StructuredOutput,
            reader.CostUsd,
            reader.NumTurns,
            duration,
            reader.Model,
            reader.InputTokens,
            reader.OutputTokens,
            exitCode,
            reader.PermissionDenials)
        {
            PermissionDenialTools = reader.PermissionDenialTools,
            LastAssistantText = reader.LastAssistantText,
            CacheWriteTokens = reader.CacheWriteTokens,
            CacheReadTokens = reader.CacheReadTokens,
        };

        // Spec 70 (BR-1): no result line, yet the model spoke: the node's own sums and turn count, never a price.
        return reader.SawResult || !reader.SawAssistant
            ? result
            : result with
            {
                InputTokens = reader.StreamInputTokens,
                OutputTokens = reader.StreamOutputTokens,
                CacheWriteTokens = reader.StreamCacheWriteTokens,
                CacheReadTokens = reader.StreamCacheReadTokens,
                NumTurns = reader.StreamTurns,
                CostUsd = null,
                UsageFromStream = true,
            };
    }
}
