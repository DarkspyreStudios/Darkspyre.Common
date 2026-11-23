using System.Security.Cryptography;
using Darkspyre.Common.Telemetry;

namespace Darkspyre.LocalServices;

/// <summary>Owns one buffer reader and routes copied batches over independent private metadata streams.</summary>
/// <gotcha>Bindings borrow only that buffer's actual primitive publishers for health, never a plugin/module publisher or callback.</gotcha>
public sealed class TelemetryTransportPump : IAsyncDisposable
{
    private readonly ITelemetryTransport transport;
    private readonly TelemetryIngressBuffer buffer;
    private readonly object gate = new();
    private readonly Dictionary<Guid, Route> routes = [];
    private readonly CancellationTokenSource stopping = new();
    private readonly Task reading;
    private int disposed;

    /// <summary>Starts the sole background reader without inheriting an invocation's ambient context.</summary>
    public TelemetryTransportPump(ITelemetryTransport transport, TelemetryIngressBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(buffer);
        this.transport = transport;
        this.buffer = buffer;
        using AsyncFlowControl? flow = ExecutionContext.IsFlowSuppressed() ? null : ExecutionContext.SuppressFlow();
        this.reading = Task.Run(this.ReadAsync);
    }

    /// <summary>Replaces one producer's issued binding and borrows its actual process-buffer publisher health.</summary>
    public void SetBinding(RemoteTelemetryBinding binding, ITelemetryIngress boundIngress)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(boundIngress);
        if (!this.buffer.OwnsPublisher(binding.ProducerId, boundIngress))
            throw new ArgumentException("A binding requires its actual process-buffer publisher.", nameof(boundIngress));
        var copy = new RemoteTelemetryBinding(binding.ProducerId, binding.Endpoint, binding.Capability);
        Route? previous;
        lock (this.gate)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref this.disposed) != 0, this);
            this.routes.TryGetValue(binding.ProducerId, out previous);
            if (previous is not null && previous.HasPublisher(boundIngress) && Matches(previous.Binding, copy)) return;
            this.routes[binding.ProducerId] = new(this.transport, this.buffer, copy, boundIngress, this.stopping.Token);
        }
        previous?.Stop();
    }

    /// <summary>Withdraws only the expected issued binding; stale cleanup cannot remove a replacement.</summary>
    public void WithdrawBinding(RemoteTelemetryBinding expectedBinding)
    {
        ArgumentNullException.ThrowIfNull(expectedBinding);
        Route? previous;
        lock (this.gate)
        {
            if (!this.routes.TryGetValue(expectedBinding.ProducerId, out previous) || !Matches(previous.Binding, expectedBinding)) return;
            this.routes.Remove(expectedBinding.ProducerId);
        }
        previous.Stop();
    }

    /// <summary>Withdraws current lifetimes and waits only for this owned reader's actual I/O cancellation.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref this.disposed, 1) == 0)
        {
            Route[] retiring;
            lock (this.gate) { retiring = this.routes.Values.ToArray(); this.routes.Clear(); }
            foreach (Route route in retiring) route.Stop();
            await this.stopping.CancelAsync().ConfigureAwait(false);
        }
        await this.reading.ConfigureAwait(false);
    }

    private async Task ReadAsync()
    {
        try
        {
            while (await this.buffer.Reader.WaitToReadAsync(this.stopping.Token).ConfigureAwait(false))
            {
                if (!this.buffer.Reader.TryRead(out TelemetryEnvelope? envelope)) continue;
                Route? route;
                lock (this.gate) this.routes.TryGetValue(envelope.Provenance.ProducerId, out route);
                // A withdrawn lifetime releases health/routing references; late facts cannot rebind themselves.
                if (route is null) continue;
                Guid scope = envelope.Notice.Context.ProducerScopeId ?? Guid.Empty;
                var items = new List<TelemetryFrameItem>(TelemetryFrameCodec.MaximumItems) { new(envelope.Sequence, envelope.Notice) };
                while (items.Count < TelemetryFrameCodec.MaximumItems && this.buffer.Reader.TryPeek(out TelemetryEnvelope? next) &&
                    next.Provenance.ProducerId == envelope.Provenance.ProducerId && (next.Notice.Context.ProducerScopeId ?? Guid.Empty) == scope)
                {
                    if (!this.buffer.Reader.TryRead(out next)) break;
                    items.Add(new(next.Sequence, next.Notice));
                }
                await route.SendAsync(scope, items).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (this.stopping.IsCancellationRequested)
        {
            // Process/generation shutdown does not wait to finish a trace or drain an unpersisted suffix.
        }
    }

    private static bool Matches(RemoteTelemetryBinding left, RemoteTelemetryBinding right)
    {
        if (left.ProducerId != right.ProducerId || !left.Endpoint.AsSpan().SequenceEqual(right.Endpoint)) return false;
        byte[] expected = left.Capability;
        byte[] actual = right.Capability;
        try { return CryptographicOperations.FixedTimeEquals(expected, actual); }
        finally { CryptographicOperations.ZeroMemory(expected); CryptographicOperations.ZeroMemory(actual); }
    }

    private sealed class Route(ITelemetryTransport transport, TelemetryIngressBuffer buffer,
        RemoteTelemetryBinding binding, ITelemetryIngress boundIngress, CancellationToken stopping)
    {
        private readonly CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        private ITelemetryIngress? health = boundIngress;
        private Stream? stream;
        private bool failed;

        internal RemoteTelemetryBinding Binding { get; } = binding;
        internal bool HasPublisher(ITelemetryIngress publisher) => ReferenceEquals(Volatile.Read(ref this.health), publisher);

        internal void Stop()
        {
            Interlocked.Exchange(ref this.health, null);
            this.lifetime.Cancel();
            Interlocked.Exchange(ref this.stream, null)?.Dispose();
            this.lifetime.Dispose();
        }

        internal async Task SendAsync(Guid scope, List<TelemetryFrameItem> items)
        {
            if (this.failed || this.lifetime.IsCancellationRequested) { this.Lost(items.Count); return; }
            try
            {
                Stream? destination = Volatile.Read(ref this.stream);
                if (destination is null)
                {
                    destination = await transport.ConnectAsync(this.Binding.Endpoint, this.lifetime.Token).ConfigureAwait(false);
                    if (this.lifetime.IsCancellationRequested) { destination.Dispose(); return; }
                    Interlocked.Exchange(ref this.stream, destination);
                    byte[] capability = this.Binding.Capability;
                    try { await TelemetryFrameCodec.WriteAuthenticationAsync(destination, this.Binding.ProducerId, capability, this.lifetime.Token).ConfigureAwait(false); }
                    finally { CryptographicOperations.ZeroMemory(capability); }
                }
                TelemetryIngressHealth? counts = this.ReadHealth();
                if (counts is null) return;
                await TelemetryFrameCodec.WriteAsync(destination, new(scope, items, counts.Dropped, counts.Rejected), this.lifetime.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A new issued binding can reopen; the same failed stream never reconnects or replays a business call.
                this.failed = true;
                this.Lost(items.Count);
                Interlocked.Exchange(ref this.stream, null)?.Dispose();
            }
        }

        private TelemetryIngressHealth? ReadHealth() => Volatile.Read(ref this.health)?.ReadHealth();

        private void Lost(int count)
        {
            ITelemetryIngress? publisher = Volatile.Read(ref this.health);
            if (publisher is not null) buffer.RecordTransportLoss(this.Binding.ProducerId, publisher, count);
        }
    }
}
