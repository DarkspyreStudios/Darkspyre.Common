using Darkspyre.Common.Telemetry;

namespace Darkspyre.LocalServices;

/// <summary>Server-owned request lifecycle readings from the server's own clock.</summary>
/// <param name="Received">When the server's read loop accepted the request frame.</param>
/// <param name="BodyReady">When the complete request body was assembled, when the server observed it.</param>
/// <param name="HandlerStarted">When the request's handler began.</param>
/// <param name="HandlerEnded">When the request's handler ended.</param>
/// <gotcha>Missing stages are unobserved, not zero; another process's monotonic clock cannot be subtracted.</gotcha>
public sealed record ServiceRequestTiming(
    TelemetryStamp Received, TelemetryStamp? BodyReady,
    TelemetryStamp? HandlerStarted, TelemetryStamp? HandlerEnded);
