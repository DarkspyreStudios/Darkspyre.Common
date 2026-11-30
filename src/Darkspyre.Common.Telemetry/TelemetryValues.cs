using System.Diagnostics;

namespace Darkspyre.Common.Telemetry;

/// <summary>Severity of a governed operational observation.</summary>
public enum TelemetryLevel
{
    /// <summary>Fine operational detail.</summary>
    Trace,
    /// <summary>Development detail.</summary>
    Debug,
    /// <summary>Ordinary operational evidence, including mandatory timing.</summary>
    Information,
    /// <summary>An operational warning.</summary>
    Warning,
    /// <summary>An operation failure.</summary>
    Error,
    /// <summary>A critical operational failure.</summary>
    Critical,
}

/// <summary>Fixed producer families; a display label is never a component.</summary>
public enum TelemetryComponent
{
    /// <summary>Process bootstrap.</summary>
    Bootstrap,
    /// <summary>The telemetry pipeline itself.</summary>
    Telemetry,
    /// <summary>Module lifecycle.</summary>
    Modules,
    /// <summary>Session ownership and execution.</summary>
    Sessions,
    /// <summary>Conversation publication.</summary>
    Conversation,
    /// <summary>Tools and tool sources.</summary>
    Tools,
    /// <summary>Extension execution.</summary>
    Extensions,
    /// <summary>Memory operations.</summary>
    Memory,
    /// <summary>Search operations.</summary>
    Search,
    /// <summary>Inference handoff and response.</summary>
    Inference,
    /// <summary>Platform capabilities.</summary>
    Platform,
    /// <summary>Git operations.</summary>
    Git,
    /// <summary>Setting-manager operations.</summary>
    Settings,
    /// <summary>Other governed operational work.</summary>
    Other,
}

/// <summary>Fixed operational work categories.</summary>
public enum TelemetryOperation
{
    /// <summary>Process startup.</summary>
    Startup,
    /// <summary>Process shutdown.</summary>
    Shutdown,
    /// <summary>Module activation.</summary>
    Activation,
    /// <summary>Module retirement.</summary>
    Retirement,
    /// <summary>Module replacement.</summary>
    ModuleSwitch,
    /// <summary>Session opening.</summary>
    SessionOpen,
    /// <summary>Session selection, not input admission.</summary>
    SessionSelect,
    /// <summary>Accepted input ownership.</summary>
    Input,
    /// <summary>An actual eligibility decision.</summary>
    Eligibility,
    /// <summary>Turn preparation.</summary>
    Preparation,
    /// <summary>The complete automatic recall interval.</summary>
    Recall,
    /// <summary>Recall availability waiting.</summary>
    RecallAvailability,
    /// <summary>A Search request.</summary>
    SearchRequest,
    /// <summary>Caller-owned outbound Search wait.</summary>
    SearchOutboundWait,
    /// <summary>Service-owned body waiting.</summary>
    SearchBodyWait,
    /// <summary>Service-owned queue waiting.</summary>
    SearchQueue,
    /// <summary>Search handler execution.</summary>
    SearchExecution,
    /// <summary>Actual provider request handoff.</summary>
    ProviderRequest,
    /// <summary>Observed generated provider content.</summary>
    ProviderContent,
    /// <summary>Assistant-authored transcript publication.</summary>
    AssistantPublication,
    /// <summary>Turn lifetime.</summary>
    Turn,
    /// <summary>A tool invocation.</summary>
    ToolInvocation,
    /// <summary>A tool-source operation.</summary>
    ToolSource,
    /// <summary>Owned extension work.</summary>
    ExtensionWork,
    /// <summary>Owned process work.</summary>
    Process,
    /// <summary>A file operation.</summary>
    FileOperation,
    /// <summary>A setting-manager commit.</summary>
    SettingsCommit,
    /// <summary>A supported diagnostic operation.</summary>
    Diagnostic,
}

/// <summary>Meaning of a single operational boundary or count.</summary>
public enum TelemetryCode
{
    /// <summary>Input acceptance.</summary>
    Accepted,
    /// <summary>A truthful correlation link.</summary>
    Linked,
    /// <summary>Work begins.</summary>
    Started,
    /// <summary>Work completes.</summary>
    Completed,
    /// <summary>Existing policy holds work.</summary>
    Held,
    /// <summary>An existing hold ends.</summary>
    Released,
    /// <summary>An operational decision changes.</summary>
    Changed,
    /// <summary>Work is cancelled.</summary>
    Cancelled,
    /// <summary>Work fails.</summary>
    Failed,
    /// <summary>A capability is unavailable.</summary>
    Unavailable,
    /// <summary>Work never starts.</summary>
    NotStarted,
    /// <summary>A bounded count.</summary>
    Count,
    /// <summary>Evidence is incomplete.</summary>
    Gap,
    /// <summary>An observation is rejected.</summary>
    Rejected,
}

/// <summary>Terminal operational outcomes, without a semantic-relevance claim.</summary>
public enum TelemetryOutcome
{
    /// <summary>The outcome is unobserved.</summary>
    Unknown,
    /// <summary>Work completes normally.</summary>
    Completed,
    /// <summary>Normal recall supplies usable context.</summary>
    ContextSupplied,
    /// <summary>Normal work supplies no result.</summary>
    Empty,
    /// <summary>The capability is disabled.</summary>
    Disabled,
    /// <summary>The capability is not configured.</summary>
    NotConfigured,
    /// <summary>The capability is unavailable.</summary>
    Unavailable,
    /// <summary>The existing operation times out.</summary>
    TimedOut,
    /// <summary>The operation is cancelled.</summary>
    Cancelled,
    /// <summary>The operation fails.</summary>
    Failed,
    /// <summary>Evidence or work is partial.</summary>
    Incomplete,
    /// <summary>The operation never starts.</summary>
    NotStarted,
}

/// <summary>Safe eligibility categories copied from the existing decision.</summary>
public enum TelemetryHoldReason
{
    /// <summary>No hold applies.</summary>
    None,
    /// <summary>The person stops execution.</summary>
    PersonStop,
    /// <summary>The queue is held.</summary>
    QueueHeld,
    /// <summary>A human answer is pending.</summary>
    HumanAnswer,
    /// <summary>A peer answer is pending.</summary>
    PeerAnswer,
    /// <summary>The goal is paused.</summary>
    GoalPaused,
    /// <summary>The owner is busy.</summary>
    Busy,
    /// <summary>Admission is unavailable.</summary>
    AdmissionUnavailable,
    /// <summary>Existing reconciliation holds work.</summary>
    Reconciliation,
    /// <summary>The owner is archived.</summary>
    Archived,
    /// <summary>Another known existing hold applies.</summary>
    OtherKnownHold,
}

/// <summary>Timing milestones available to the narrow Project projection.</summary>
public enum TurnTimingStage
{
    /// <summary>The input is accepted.</summary>
    Accepted,
    /// <summary>Eligibility is decided.</summary>
    Eligibility,
    /// <summary>The input is admitted.</summary>
    Admitted,
    /// <summary>Preparation.</summary>
    Preparation,
    /// <summary>Complete automatic recall.</summary>
    Recall,
    /// <summary>Recall availability waiting.</summary>
    RecallAvailability,
    /// <summary>Caller-owned outbound wait.</summary>
    SearchOutboundWait,
    /// <summary>Service-owned body waiting.</summary>
    SearchBodyWait,
    /// <summary>Service-owned queue waiting.</summary>
    SearchQueue,
    /// <summary>Service-owned execution.</summary>
    SearchService,
    /// <summary>The initial provider request is sent.</summary>
    InitialRequestSent,
    /// <summary>The provider's first generated content is observed.</summary>
    FirstProviderContent,
    /// <summary>Generated provider content reaches the turn runner.</summary>
    ProviderContentDelivered,
    /// <summary>The first assistant-authored item is published.</summary>
    FirstAssistantPublication,
    /// <summary>The turn ends.</summary>
    TurnEnd,
}

/// <summary>Fixed failure shapes; exception names and messages are excluded.</summary>
public enum TelemetryFailureKind
{
    /// <summary>No failure.</summary>
    None,
    /// <summary>Cancellation.</summary>
    Cancelled,
    /// <summary>An existing timeout.</summary>
    Timeout,
    /// <summary>A transport failure.</summary>
    Transport,
    /// <summary>An input/output failure.</summary>
    InputOutput,
    /// <summary>Access is denied.</summary>
    AccessDenied,
    /// <summary>Data is invalid.</summary>
    InvalidData,
    /// <summary>An operation is invalid.</summary>
    InvalidOperation,
    /// <summary>A provider failure.</summary>
    Provider,
    /// <summary>Another fixed failure category.</summary>
    Other,
}

/// <summary>Fixed metric names; identifiers are never metric dimensions.</summary>
public enum TelemetryMetricKind
{
    /// <summary>Operational count.</summary>
    OperationCount,
    /// <summary>Operational duration.</summary>
    OperationDuration,
    /// <summary>Bounded-ingress loss.</summary>
    IngressDropped,
    /// <summary>Rejected primitive observation count.</summary>
    IngressRejected,
}

/// <summary>A truthful link to another accepted input in the same claimed group.</summary>
/// <param name="InputId">The accepted input the link names.</param>
/// <param name="TraceId">The trace identifier of the linked input's group.</param>
/// <param name="SpanId">The span identifier within that trace.</param>
public sealed record TelemetryInputLink(Guid InputId, string TraceId, string SpanId);

/// <summary>Opaque request correlation, never an ownership or read-access grant.</summary>
/// <param name="ScopeId">The publishing module instance's scope identity.</param>
/// <param name="TraceId">The trace identifier of the caller's request chain.</param>
/// <param name="ParentSpanId">The caller's span identifier at send time.</param>
/// <param name="RequestId">The one protocol request identity the carrier was copied for.</param>
/// <param name="RequestOrdinal">The caller's per-scope ordering of the request.</param>
public sealed record TelemetryCarrier(Guid ScopeId, string TraceId, string ParentSpanId, Guid RequestId, int RequestOrdinal);

/// <summary>A UTC observation and local monotonic reading from one process epoch.</summary>
/// <param name="ClockId">This process's fixed clock identity, shared by its stamps.</param>
/// <param name="Utc">The UTC time of the observation.</param>
/// <param name="MonotonicTicks">The <see cref="System.Diagnostics.Stopwatch"/> timestamp at capture.</param>
/// <param name="Frequency">The ticks-per-second frequency of <paramref name="MonotonicTicks"/>.</param>
/// <gotcha>Monotonic readings subtract only within one ClockId; another process epoch has no ordered relation.</gotcha>
public readonly record struct TelemetryStamp(Guid ClockId, DateTimeOffset Utc, long MonotonicTicks, long Frequency)
{
    private static readonly Guid ProcessClock = Guid.NewGuid();

    /// <summary>Captures UTC and monotonic readings under this process's fixed clock identity.</summary>
    public static TelemetryStamp Capture() => new(ProcessClock, DateTimeOffset.UtcNow, Stopwatch.GetTimestamp(), Stopwatch.Frequency);
}

/// <summary>Opaque attribution and correlation; none of these values grants read access.</summary>
/// <param name="ApplicationRunId">The running application instance the observation belongs to.</param>
/// <param name="OwnerId">The owning session or worker when one is already captured; null means unattributed.</param>
/// <param name="ProjectId">The owning project when one is already captured.</param>
/// <param name="InputId">The accepted input the work carries, when one exists.</param>
/// <param name="TurnId">The turn the work belongs to, when one exists.</param>
/// <param name="RequestId">The request identity when the work is a request.</param>
/// <param name="RequestOrdinal">The caller's ordering for <paramref name="RequestId"/>.</param>
/// <param name="TraceId">The trace identifier, when correlation was captured.</param>
/// <param name="SpanId">The span identifier of this work.</param>
/// <param name="ParentSpanId">The parent span identifier, when one was captured.</param>
/// <param name="ProducerScopeId">The publishing module instance's scope identity, when it publishes directly.</param>
public sealed record TelemetryContext(
    Guid ApplicationRunId, Guid? OwnerId, Guid? ProjectId, Guid? InputId,
    Guid? TurnId, Guid? RequestId, int RequestOrdinal,
    string? TraceId, string? SpanId, string? ParentSpanId, Guid? ProducerScopeId = null);

/// <summary>A bounded operational fact without arbitrary messages, tags or object fields.</summary>
/// <param name="Context">The captured attribution and correlation; never built from log text.</param>
/// <param name="Component">The fixed producer family.</param>
/// <param name="Operation">The fixed operational work category.</param>
/// <param name="Code">The meaning of this boundary or count.</param>
/// <param name="At">When the boundary happened.</param>
/// <param name="Level">The severity of the observation.</param>
/// <param name="TimingStage">The timing milestone when this notice marks one.</param>
/// <param name="Outcome">The terminal outcome at an ending boundary.</param>
/// <param name="HoldReason">The eligibility category copied from the existing decision.</param>
/// <param name="StartedAt">The interval start when the notice carries a duration.</param>
/// <param name="DurationNanoseconds">Measured nanoseconds between the notice's own boundaries.</param>
/// <param name="Count">A bounded count for a Count code.</param>
/// <param name="StatusCode">A fixed status code, never raw response text.</param>
/// <param name="EventId">The logging framework's numeric event identity, when a logger proxy produced the notice.</param>
/// <param name="EntityId">An associated first-party entity, such as a local operation.</param>
/// <param name="Failure">The fixed failure shape; exception names and messages never travel.</param>
/// <param name="InputLink">A truthful link to another accepted input, when one exists.</param>
public sealed record TelemetryNotice(
    TelemetryContext Context, TelemetryComponent Component,
    TelemetryOperation Operation, TelemetryCode Code, TelemetryStamp At,
    TelemetryLevel Level = TelemetryLevel.Information,
    TurnTimingStage? TimingStage = null,
    TelemetryOutcome Outcome = TelemetryOutcome.Unknown,
    TelemetryHoldReason HoldReason = TelemetryHoldReason.None,
    TelemetryStamp? StartedAt = null, long? DurationNanoseconds = null,
    long? Count = null, int? StatusCode = null, int? EventId = null,
    Guid? EntityId = null, TelemetryFailureKind Failure = TelemetryFailureKind.None,
    TelemetryInputLink? InputLink = null);

/// <summary>Code identity copied by the bound publisher, never a display label.</summary>
/// <param name="ProducerId">The producing module instance's fixed identity.</param>
/// <param name="Component">The producer family of the publishing code.</param>
/// <param name="PluginId">The plugin's stable id when the producer is a plugin.</param>
/// <param name="GenerationId">The plugin generation that published, when applicable.</param>
public sealed record TelemetryProvenance(Guid ProducerId, TelemetryComponent Component, string? PluginId, Guid? GenerationId);

/// <summary>Process-local sequence, copied provenance and a copied notice.</summary>
/// <param name="Sequence">The receiving process's local ordering, not a cross-process clock.</param>
/// <param name="Provenance">The copied code identity of the publisher.</param>
/// <param name="Notice">The copied bounded fact.</param>
public sealed record TelemetryEnvelope(long Sequence, TelemetryProvenance Provenance, TelemetryNotice Notice);

/// <summary>Primitive admission health; rejected payloads are never retained.</summary>
/// <param name="Accepted">Observations copied into the bounded queue.</param>
/// <param name="Dropped">Observations discarded because the queue was full.</param>
/// <param name="Rejected">Observations refused by the primitive admission policy.</param>
public sealed record TelemetryIngressHealth(long Accepted, long Dropped, long Rejected);

/// <summary>Nonwaiting admission of copied primitive observations.</summary>
public interface ITelemetryIngress
{
    /// <summary>Copies and queues one bounded notice; false means it is not queued.</summary>
    bool TryWrite(TelemetryNotice notice);

    /// <summary>Reads this bound publisher's monotonically accumulated admission and loss counts.</summary>
    TelemetryIngressHealth ReadHealth();
}
