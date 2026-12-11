namespace Zyggy.Core.Supervision;

/// <summary>
/// The owner pass's timing on Central's node (deliverable 18, "Record"): how often the decisions are handed to the morning brief between
/// pickup passes. The owner mail it once also timed is gone (spec 67, D4). The default is the spec's; tests shorten it.
/// </summary>
internal sealed class OwnerMailOptions
{
    /// <summary>Gets or sets the period of the owner pass that runs without a pull.</summary>
    public TimeSpan Tick { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>Where Central's node hands its decisions to the morning brief (deliverable 18, "Record"); registered only with an M365 instance.</summary>
/// <param name="DecidedFile">The brief directory's <c>decided.json</c>.</param>
internal sealed record OwnerViewPaths(string DecidedFile);
