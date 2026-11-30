using System.Diagnostics;
using Darkspyre.Common.Telemetry;
using Darkspyre.LocalServices.Contracts;

namespace Darkspyre.LocalServices;

public sealed partial class ServiceControlHost
{
    // One process ingress/reader, shared by every control host. Each connection owns only its issued route.
    private static readonly object ProcessTelemetryGate = new();
    private static readonly TelemetryIngressBuffer ProcessIngress = new();
    private static TelemetryTransportPump? processPump;
    private static Task? processTelemetryCompletion;
    private readonly TelemetryTransportPump? telemetryPump;
    private readonly TelemetryComponent telemetryComponent;

    private static TelemetryTransportPump? ProcessPump(ITelemetryTransport? transport)
    {
        if (transport is null) return null;
        lock (ProcessTelemetryGate)
            return processTelemetryCompletion is null ? processPump ??= new(transport, ProcessIngress) : null;
    }

    /// <summary>Closes the shared process metadata reader after the process owner has joined all control hosts.</summary>
    /// <gotcha>This is process finalization, not one connection or host's disposal. It never drains a trace or restarts the pump.</gotcha>
    public static Task CompleteProcessTelemetryAsync()
    {
        lock (ProcessTelemetryGate)
            return processTelemetryCompletion ??= processPump?.DisposeAsync().AsTask() ?? Task.CompletedTask;
    }

    private void SetTelemetryBinding(Connection connection, RemoteTelemetryBinding? binding)
    {
        if (connection.TelemetryBinding is { } previous) this.telemetryPump?.WithdrawBinding(previous);
        connection.TelemetryBinding = null;
        connection.TelemetryIngress = null;
        if (binding is null || this.telemetryPump is null) return;
        var copy = new RemoteTelemetryBinding(binding.ProducerId, binding.Endpoint, binding.Capability);
        ITelemetryIngress ingress = ProcessIngress.Bind(new(copy.ProducerId, this.telemetryComponent, null, null));
        this.telemetryPump.SetBinding(copy, ingress);
        connection.TelemetryBinding = copy;
        connection.TelemetryIngress = ingress;
    }

    private void PublishRequestTiming(IncomingRequest incoming, RequestMessage request,
        ServiceRequestContext? context, TelemetryOutcome outcome)
    {
        if (incoming.TelemetryIngress is not { } ingress || request.Telemetry is not { ScopeId: var scope } carrier || scope == Guid.Empty) return;
        ServiceRequestTiming timing = context?.Timing ?? new(incoming.Received, incoming.BodyReady, null, null);
        TelemetryStamp ended = timing.HandlerEnded ?? TelemetryStamp.Capture();
        Publish(TelemetryOperation.SearchBodyWait, TurnTimingStage.SearchBodyWait,
            timing.Received, timing.BodyReady ?? ended, timing.BodyReady.HasValue ? TelemetryOutcome.Completed : outcome);
        if (timing.BodyReady is { } bodyReady)
            Publish(TelemetryOperation.SearchQueue, TurnTimingStage.SearchQueue,
                bodyReady, timing.HandlerStarted ?? ended, timing.HandlerStarted.HasValue ? TelemetryOutcome.Completed : outcome);
        if (timing.HandlerStarted is { } started && timing.HandlerEnded is { } finished)
            Publish(TelemetryOperation.SearchExecution, TurnTimingStage.SearchService, started, finished, outcome);

        void Publish(TelemetryOperation operation, TurnTimingStage stage, TelemetryStamp start, TelemetryStamp end, TelemetryOutcome result)
        {
            var captured = new TelemetryContext(Guid.Empty, null, null, null, null, request.RequestId,
                carrier.RequestOrdinal, carrier.TraceId, ActivitySpanId.CreateRandom().ToHexString(), carrier.ParentSpanId, scope);
            TelemetryCode code = result switch
            {
                TelemetryOutcome.Cancelled => TelemetryCode.Cancelled,
                TelemetryOutcome.Failed => TelemetryCode.Failed,
                _ => TelemetryCode.Completed,
            };
            long? duration = start.ClockId == end.ClockId && start.Frequency > 0
                ? (long)((end.MonotonicTicks - start.MonotonicTicks) * (1_000_000_000d / start.Frequency)) : null;
            ingress.TryWrite(new(captured, this.telemetryComponent, operation, code, end,
                TimingStage: stage, Outcome: result, StartedAt: start, DurationNanoseconds: duration));
        }
    }
}
