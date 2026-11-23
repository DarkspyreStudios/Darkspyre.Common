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

    /// <summary>The single owner-consumed stream of copied primitive envelopes.</summary>
    public ChannelReader<TelemetryEnvelope> Reader => this.queue.Reader;

    private sealed class Publisher(TelemetryIngressBuffer owner, TelemetryProvenance provenance) : ITelemetryIngress
    {
        private long accepted;
        private long dropped;
        private long rejected;

        public bool TryWrite(TelemetryNotice notice)
        {
            if (!TelemetryValueCodec.TryCopy(notice, out TelemetryNotice copy))
            {
                Interlocked.Increment(ref this.rejected);
                return false;
            }

            var envelope = new TelemetryEnvelope(Interlocked.Increment(ref owner.sequence), provenance, copy);
            // TryWrite never waits, including when the channel's asynchronous full mode is Wait.
            if (!owner.queue.Writer.TryWrite(envelope))
            {
                Interlocked.Increment(ref this.dropped);
                return false;
            }

            Interlocked.Increment(ref this.accepted);
            return true;
        }

        public TelemetryIngressHealth ReadHealth() => new(
            Interlocked.Read(ref this.accepted), Interlocked.Read(ref this.dropped), Interlocked.Read(ref this.rejected));
    }
}
