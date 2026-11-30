using Darkspyre.Common.Telemetry;

namespace Darkspyre.LocalServices;

/// <summary>Establishes an ephemeral same-user private channel without launching a service process.</summary>
public interface ITelemetryTransport
{
    /// <summary>Creates an app-owned listener beneath the caller's resolved private scratch location.</summary>
    Task<ITelemetryListener> ListenAsync(string privateScratchDirectory, CancellationToken cancellationToken = default);

    /// <summary>Opens a same-user stream from an opaque private bootstrap endpoint.</summary>
    Task<Stream> ConnectAsync(ReadOnlyMemory<byte> endpoint, CancellationToken cancellationToken = default);
}

/// <summary>Owns one ephemeral local listener and its endpoint resources.</summary>
public interface ITelemetryListener : IAsyncDisposable
{
    /// <summary>Opaque copied endpoint bytes, never a diagnostic attribute or caller-selected provider address.</summary>
    ReadOnlyMemory<byte> Endpoint { get; }

    /// <summary>Accepts one same-user stream; the telemetry owner authenticates its producer capability.</summary>
    Task<Stream> AcceptAsync(CancellationToken cancellationToken = default);
}

/// <summary>Server-owned request lifecycle readings from the server's own clock.</summary>
/// <param name="Received">When the server's read loop accepted the request frame.</param>
/// <param name="BodyReady">When the complete request body was assembled, when the server observed it.</param>
/// <param name="HandlerStarted">When the request's handler began.</param>
/// <param name="HandlerEnded">When the request's handler ended.</param>
/// <gotcha>Missing stages are unobserved, not zero; another process's monotonic clock cannot be subtracted.</gotcha>
public sealed record ServiceRequestTiming(
    TelemetryStamp Received, TelemetryStamp? BodyReady,
    TelemetryStamp? HandlerStarted, TelemetryStamp? HandlerEnded);
