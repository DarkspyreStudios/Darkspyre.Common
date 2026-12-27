using System.Collections.Frozen;
using System.Text.Json;
using Darkspyre.Common.Telemetry;
using Darkspyre.LocalServices.Contracts;

namespace Darkspyre.LocalServices;

/// <summary>A domain-proven result. Cancellation alone proves neither commit nor rollback.</summary>
/// <param name="Status">The request outcome.</param>
/// <param name="Body">The operation-specific result body, when present.</param>
/// <param name="Revision">The resulting revision when the operation supplies one.</param>
/// <param name="Error">The reported failure, when present.</param>
public sealed record ServiceOperationResult(ServiceResultStatus Status, Stream? Body = null, long? Revision = null, ServiceError? Error = null);
/// <summary>Processes a completely validated request body while its admission slot remains occupied.</summary>
public delegate ValueTask<ServiceOperationResult> ServiceRequestHandler(ServiceRequestContext context, CancellationToken cancellationToken);
/// <summary>Server-owned request identity and validated input. The dispatcher owns the stream.</summary>
public sealed class ServiceRequestContext
{
    private readonly ServiceOperationLease lease;
    internal ServiceRequestContext(ServiceOperationLease lease, Stream body, ServiceRequestTiming timing)
    {
        this.lease = lease;
        this.Body = body;
        this.Timing = timing;
    }
    /// <summary>Actual request lifecycle observations from the service's own clock; missing stages stay absent.</summary>
    public ServiceRequestTiming Timing { get; private set; }
    internal void EndHandler() => this.Timing = this.Timing with { HandlerEnded = TelemetryStamp.Capture() };
    /// <summary>The authenticated connection identity.</summary>
    public Guid ConnectionId => this.lease.ConnectionId;
    /// <summary>The admitted request envelope.</summary>
    public RequestMessage Request => this.lease.Request;
    /// <summary>The nonnegative time remaining since admission, read from the admission clock.</summary>
    public TimeSpan RemainingTime => this.lease.RemainingTime;
    /// <summary>The complete validated request stream, positioned at zero on entry.</summary>
    public Stream Body { get; }
    /// <summary>Whether this connection still has authority to publish a result.</summary>
    public bool IsCurrent => this.lease.CanPublish;
}

public sealed partial class ServiceControlHost
{
    private readonly FrozenSet<string> operations;
    private readonly ServiceRequestHandler requestHandler;
    private readonly string stagingPath;

    /// <summary>
    /// Raised when a request is stopped before its handler starts, such as one cancelled while its body was still
    /// arriving, with its operation and the timing reached, for the service's own logging. It is raised before the
    /// request's result is sent. <see cref="ServiceRequestTiming.BodyReady"/> is null while the body is incomplete.
    /// </summary>
    /// <gotcha>A subscriber runs on the request's path, so it must not block or throw. A request whose connection closes
    /// while it waits is not reported.</gotcha>
    public event Action<string, ServiceRequestTiming>? RequestStoppedBeforeHandler;

    /// <summary>
    /// Publishes an invalidation on existing subscriber transports. A connection that ends while it is being sent the
    /// event misses it; the others still receive it.
    /// </summary>
    public async Task PublishEventAsync(string name, JsonElement payload, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var message = new EventMessage(this.epoch, name, payload.Clone());
        Connection[] targets;
        lock (this.gate) targets = [.. this.connections.Values.Where(c => c.Subscribed && !c.Finalizing)];
        foreach (Connection connection in targets)
        {
            try { await SendBusinessAsync(connection, message, cancellationToken).ConfigureAwait(false); }
            catch (IOException) { connection.BreakTransport(); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { connection.BreakTransport(); }
            // The connection finished closing during the send; it has nothing left to tell.
            catch (ObjectDisposedException) { }
        }
    }

    private async Task DispatchAsync(Connection connection, Guid connectionId, RequestMessage request)
    {
        TelemetryStamp received = TelemetryStamp.Capture();
        Guid transferId = ServiceBodyTransfer.ReadId(request.Payload);
        ServiceRequestAdmission admission;
        lock (this.gate)
        {
            admission = this.Operations.TryAdmit(connectionId, request);
            if (admission.Lease is { } lease)
            {
                try
                {
                    string path = Path.Combine(this.stagingPath, $"{Guid.NewGuid():N}.body");
                    var body = new ServiceBodyTransfer(transferId, new FileStream(path, FileMode.CreateNew,
                        FileAccess.ReadWrite, FileShare.None, bufferSize: 0,
                        FileOptions.Asynchronous | FileOptions.DeleteOnClose));
                    var incoming = new IncomingRequest(body, received, connection.TelemetryIngress);
                    connection.Requests.Add(request.RequestId, incoming);
                    Task work = Task.Run(() => RunRequestAsync(connection, lease, incoming));
                    connection.Work.Add(work);
                    _ = RemoveWorkAsync(connection, work);
                    return;
                }
                catch { lease.Dispose(); throw; }
            }
        }
        if (admission.Error is ServiceErrorCode.WrongEpoch or ServiceErrorCode.InvalidFrame or ServiceErrorCode.DuplicateRequest)
            throw new ServiceProtocolException(admission.Error.Value);
        await SendBusinessAsync(connection, new ResultMessage(this.epoch, request.RequestId,
            ServiceResultStatus.Failed, null, null, new(admission.Error!.Value, Guid.NewGuid())), connection.Stop.Token).ConfigureAwait(false);
    }

    private async Task ReceiveBodyAsync(Connection connection, BlobChunkMessage chunk)
    {
        CheckEpoch(chunk.Epoch);
        IncomingRequest? incoming;
        lock (this.gate) incoming = connection.Requests.GetValueOrDefault(chunk.RequestId);
        // A request that has already answered, such as one its deadline stopped before its body arrived, is no longer
        // pending, and its remaining chunks are dropped. Refusing the frame would end the connection and every other
        // call on it, which is the whole host's session work (DSA-1291 line 20).
        if (incoming is null) return;
        await incoming.Transfer.AppendAsync(chunk, connection.Stop.Token).ConfigureAwait(false);
        if (incoming.Transfer.Complete)
        {
            incoming.BodyReady = TelemetryStamp.Capture();
            incoming.Ready.TrySetResult();
        }
    }

    private async Task RunRequestAsync(Connection connection, ServiceOperationLease lease, IncomingRequest incoming)
    {
        using (lease)
        using (incoming.Transfer)
        using (var stop = new CancellationTokenSource())
        {
            var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task cancellation = RelayStopAsync(lease, settled.Task, stop);
            Stream? resultBody = null;
            ServiceRequestContext? context = null;
            TelemetryOutcome outcome = TelemetryOutcome.Unknown;
            try
            {
                await SendBusinessAsync(connection, new AcceptedMessage(this.epoch, lease.Request.RequestId), connection.Stop.Token).ConfigureAwait(false);
                // The body is awaited under this request's own stop as well as the connection's. Every outbound frame of
                // a subscription serializes on one semaphore, so a body chunk, and the Cancel meant to stop it, can be
                // queued behind other frames for longer than the request's deadline. Until the request ends it holds one
                // of the connection's admission slots, and a connection whose slots are all held by requests waiting for
                // bodies serves nothing (DSA-1291 line 20).
                await Task.WhenAny(incoming.Ready.Task, lease.StopRequested).WaitAsync(connection.Stop.Token).ConfigureAwait(false);
                ServiceOperationResult result;
                if (!incoming.Ready.Task.IsCompleted || lease.StopRequested.IsCompleted || !lease.CanPublish)
                {
                    result = new(ServiceResultStatus.Cancelled);
                    PublishRequestTiming(incoming, lease.Request, null, TelemetryOutcome.Cancelled);
                    this.RequestStoppedBeforeHandler?.Invoke(lease.Request.Operation,
                        new(incoming.Received, incoming.BodyReady, null, null));
                }
                else
                {
                    try
                    {
                        context = new(lease, incoming.Transfer.Body,
                            new(incoming.Received, incoming.BodyReady, TelemetryStamp.Capture(), null));
                        try { result = await this.requestHandler(context, stop.Token).ConfigureAwait(false); }
                        finally { context.EndHandler(); }
                        resultBody = result.Body;
                        if (!Enum.IsDefined(result.Status) || (result.Error is { } error && (!Enum.IsDefined(error.Code) || error.CorrelationId == Guid.Empty)))
                            throw new InvalidDataException("The service handler returned an invalid result.");
                        outcome = result.Status switch
                        {
                            ServiceResultStatus.Succeeded => TelemetryOutcome.Completed,
                            ServiceResultStatus.Cancelled => TelemetryOutcome.Cancelled,
                            ServiceResultStatus.Failed => TelemetryOutcome.Failed,
                            _ => TelemetryOutcome.Unknown,
                        };
                    }
                    catch (OperationCanceledException) { outcome = TelemetryOutcome.Cancelled; result = new(ServiceResultStatus.OutcomeUnknown); }
                    catch (Exception error)
                    {
                        outcome = TelemetryOutcome.Failed;
                        result = new(ServiceResultStatus.OutcomeUnknown, Error: new(ServiceErrorCode.Unavailable, Guid.NewGuid(),
                            $"({error.GetType().FullName}): {error.Message}"));
                    }
                    finally { PublishRequestTiming(incoming, lease.Request, context, outcome); }
                }
                JsonElement? reference = null;
                if (result.Body is { } body)
                {
                    Guid transferId = Guid.NewGuid();
                    await ServiceBodyTransfer.SendAsync(this.epoch, lease.Request.RequestId, transferId, body,
                        (message, token) => SendBusinessAsync(connection, message, token), connection.Stop.Token).ConfigureAwait(false);
                    reference = ServiceBodyTransfer.Reference(transferId);
                }
                // Connection revocation closes the transport; cancellation alone cannot erase a proven domain result.
                if (!lease.CanPublish) return;
                // The slot frees before the result is sent: a subscriber that waits for a free slot sends its next request
                // once it reads this result, and that request must not find the slot still taken.
                lease.Dispose();
                await SendBusinessAsync(connection, new ResultMessage(this.epoch, lease.Request.RequestId,
                    result.Status, result.Revision, reference, result.Error), connection.Stop.Token).ConfigureAwait(false);
            }
            catch (IOException) { connection.BreakTransport(); }
            catch (OperationCanceledException) { connection.BreakTransport(); }
            catch (ObjectDisposedException) { connection.BreakTransport(); }
            finally
            {
                try { if (resultBody is not null) await resultBody.DisposeAsync().ConfigureAwait(false); }
                finally
                {
                    settled.TrySetResult();
                    try { await cancellation.ConfigureAwait(false); }
                    finally { lock (this.gate) connection.Requests.Remove(lease.Request.RequestId); }
                }
            }
        }
    }
    private async Task RemoveWorkAsync(Connection connection, Task work)
    {
        try { await work.ConfigureAwait(false); }
        catch { connection.BreakTransport(); }
        finally
        {
            // Failed cleanup stays in the join set so peer/backend disposal observes the failure.
            if (work.IsCompletedSuccessfully) lock (this.gate) connection.Work.Remove(work);
        }
    }
    private static async Task RelayStopAsync(ServiceOperationLease lease, Task settled, CancellationTokenSource cancellation)
    {
        if (await Task.WhenAny(lease.StopRequested, settled).ConfigureAwait(false) == lease.StopRequested)
            await cancellation.CancelAsync().ConfigureAwait(false);
    }
    private static Task SendBusinessAsync(Connection connection, ServiceMessage message, CancellationToken token) =>
        connection.SendAsync(message, token);
    private sealed class IncomingRequest(ServiceBodyTransfer transfer, TelemetryStamp received, ITelemetryIngress? telemetryIngress)
    {
        internal ITelemetryIngress? TelemetryIngress { get; } = telemetryIngress;
        internal TelemetryStamp Received { get; } = received;
        internal TelemetryStamp? BodyReady { get; set; }
        internal ServiceBodyTransfer Transfer { get; } = transfer;
        internal TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
