namespace Darkspyre.Common.Telemetry;

/// <summary>One copied process sequence and notice in the private metadata channel.</summary>
public sealed record TelemetryFrameItem(long Sequence, TelemetryNotice Notice);

/// <summary>A bounded batch for one producer scope, with cumulative source-epoch loss counts.</summary>
/// <gotcha>These counters are source health, not authorization or proof of loss for a filtered owner.</gotcha>
public sealed record TelemetryFrame(Guid ScopeId, IReadOnlyList<TelemetryFrameItem> Items, long Dropped, long Rejected);
