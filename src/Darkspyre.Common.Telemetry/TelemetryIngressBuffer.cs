using System.Threading.Channels;

namespace Darkspyre.Common.Telemetry;

/// <summary>Owns one process's bounded, value-only ingress; one collector or forwarding pump reads it.</summary>
/// <gotcha>The reader is not a general plugin service. A role replacement retains this buffer and replaces its sole reader.</gotcha>
public sealed class TelemetryIngressBuffer
{
    // TD1429 bounds copied notices to about 8 MiB before object overhead, without a producer/storage dependency.
    private readonly Channel<TelemetryEnvelope> queue = Channel.CreateBounded<TelemetryEnvelope>(new BoundedChannelOptions(2048)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false,
    });
    private long sequence;
    private long accepted;
    private long dropped;
    private long rejected;

    /// <summary>Creates an empty process-lifetime buffer without starting work or opening storage.</summary>
    public TelemetryIngressBuffer()
    {
    }

    /// <summary>Binds copied authoritative code provenance to a nonwaiting publisher.</summary>
    public ITelemetryIngress Bind(TelemetryProvenance provenance)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        return new Publisher(this, provenance with { });
    }

    /// <summary>Takes process-wide accepted, dropped and rejected counts since the previous take.</summary>
    /// <gotcha>Only the buffer's single collector takes these deltas; each counter resets as it is taken.</gotcha>
    public TelemetryIngressHealth TakeHealth() => new(
        Interlocked.Exchange(ref this.accepted, 0), Interlocked.Exchange(ref this.dropped, 0), Interlocked.Exchange(ref this.rejected, 0));

    /// <summary>The single owner-consumed stream of copied primitive envelopes.</summary>
    public ChannelReader<TelemetryEnvelope> Reader => this.queue.Reader;

    // Only the transport implementation can borrow these known noncollectible health objects (Control d31f8ac4).
    internal bool OwnsPublisher(Guid producerId, ITelemetryIngress publisher) =>
        publisher is Publisher bound && bound.Matches(this, producerId);

    internal void RecordTransportLoss(Guid producerId, ITelemetryIngress publisher, int count)
    {
        if (publisher is not Publisher bound || !bound.Matches(this, producerId))
            throw new ArgumentException("The telemetry publisher is not bound to this process ingress.", nameof(publisher));
        bound.RecordTransportLoss(count);
    }

    private sealed class Publisher(TelemetryIngressBuffer owner, TelemetryProvenance provenance) : ITelemetryIngress
    {
        private long accepted;
        private long dropped;
        private long rejected;

        internal bool Matches(TelemetryIngressBuffer buffer, Guid producerId) =>
            ReferenceEquals(owner, buffer) && provenance.ProducerId == producerId;

        internal void RecordTransportLoss(int count)
        {
            Interlocked.Add(ref this.dropped, count);
            Interlocked.Add(ref owner.dropped, count);
        }

        public bool TryWrite(TelemetryNotice notice)
        {
            if (!TelemetryValueCodec.TryCopy(notice, out TelemetryNotice copy))
            {
                Interlocked.Increment(ref this.rejected);
                Interlocked.Increment(ref owner.rejected);
                return false;
            }

            var envelope = new TelemetryEnvelope(Interlocked.Increment(ref owner.sequence), provenance, copy);
            // TryWrite never waits, including when the channel's asynchronous full mode is Wait.
            if (!owner.queue.Writer.TryWrite(envelope))
            {
                Interlocked.Increment(ref this.dropped);
                Interlocked.Increment(ref owner.dropped);
                return false;
            }

            Interlocked.Increment(ref this.accepted);
            Interlocked.Increment(ref owner.accepted);
            return true;
        }

        public TelemetryIngressHealth ReadHealth() => new(
            Interlocked.Read(ref this.accepted), Interlocked.Read(ref this.dropped), Interlocked.Read(ref this.rejected));
    }
}
