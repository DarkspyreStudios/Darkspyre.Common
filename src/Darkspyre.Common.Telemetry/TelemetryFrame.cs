namespace Darkspyre.Common.Telemetry;

/// <summary>One copied process sequence and notice in the private metadata channel.</summary>
/// <param name="Sequence">The source process's local sequence for this notice.</param>
/// <param name="Notice">The copied bounded fact.</param>
public sealed record TelemetryFrameItem(long Sequence, TelemetryNotice Notice);

/// <summary>A bounded batch for one producer scope, with cumulative source-epoch loss counts.</summary>
/// <param name="ScopeId">The producing module instance's scope identity.</param>
/// <param name="Items">The copied notices in source sequence order.</param>
/// <param name="Dropped">Observations the source dropped before batching, cumulative for the epoch.</param>
/// <param name="Rejected">Observations the source refused before batching, cumulative for the epoch.</param>
/// <gotcha>These counters are source health, not authorization or proof of loss for a filtered owner.</gotcha>
public sealed record TelemetryFrame(Guid ScopeId, IReadOnlyList<TelemetryFrameItem> Items, long Dropped, long Rejected);
