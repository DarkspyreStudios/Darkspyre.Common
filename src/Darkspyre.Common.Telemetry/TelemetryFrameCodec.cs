using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace Darkspyre.Common.Telemetry;

/// <summary>Encodes the fixed private authentication header and bounded primitive JSON frames.</summary>
/// <gotcha>Only background channel owners use stream I/O; publishers never call this codec to await transmission.</gotcha>
public static class TelemetryFrameCodec
{
    /// <summary>The maximum notice count in one immediately available batch.</summary>
    public const int MaximumItems = 16;

    /// <summary>The maximum encoded JSON payload; the receiver checks it before allocating.</summary>
    public const int MaximumFrameBytes = 128 * 1024;

    /// <summary>Writes RFC/network-order producer UUID bytes followed by the private 32-byte capability.</summary>
    public static async Task WriteAuthenticationAsync(Stream stream, Guid producerId, ReadOnlyMemory<byte> capability,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (capability.Length != 32) throw new InvalidDataException("A telemetry capability requires 32 bytes.");
        byte[] header = new byte[48];
        producerId.ToByteArray(bigEndian: true).CopyTo(header, 0);
        capability.CopyTo(header.AsMemory(16));
        try { await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false); }
        finally { CryptographicOperations.ZeroMemory(header); }
    }

    /// <summary>Reads a private authentication header without logging it or deciding binding authority.</summary>
    /// <gotcha>The returned capability is private bootstrap data, never an observation or diagnostic attribute.</gotcha>
    public static async Task<(Guid ProducerId, byte[] Capability)> ReadAuthenticationAsync(Stream stream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        byte[] header = new byte[48];
        try
        {
            await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            return (new Guid(header.AsSpan(0, 16), bigEndian: true), header[16..]);
        }
        finally { CryptographicOperations.ZeroMemory(header); }
    }

    /// <summary>Copies and writes one length-prefixed bounded value batch.</summary>
    public static async Task WriteAsync(Stream stream, TelemetryFrame frame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        TelemetryFrame copy = Copy(frame);
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(copy, TelemetryValueCodec.Json);
        if (payload.Length > MaximumFrameBytes) throw new InvalidDataException("The telemetry frame exceeds its bound.");
        byte[] prefix = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(prefix, (uint)payload.Length);
        await stream.WriteAsync(prefix, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads one bounded copied frame, or null when the stream ends before another prefix begins.</summary>
    public static async Task<TelemetryFrame?> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        byte[] prefix = new byte[4];
        int first = await stream.ReadAsync(prefix.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
        if (first == 0) return null;
        await stream.ReadExactlyAsync(prefix.AsMemory(1), cancellationToken).ConfigureAwait(false);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(prefix);
        if (length is 0 or > MaximumFrameBytes) throw new InvalidDataException("The telemetry frame length is invalid.");
        byte[] payload = new byte[(int)length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        TelemetryFrame frame = JsonSerializer.Deserialize<TelemetryFrame>(payload, TelemetryValueCodec.Json)
            ?? throw new InvalidDataException("The telemetry frame is missing.");
        return Copy(frame);
    }

    private static TelemetryFrame Copy(TelemetryFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Items is null || frame.Items.Count > MaximumItems || frame.Dropped < 0 || frame.Rejected < 0)
            throw new InvalidDataException("The telemetry batch shape is invalid.");
        var items = new TelemetryFrameItem[frame.Items.Count];
        for (int index = 0; index < items.Length; index++)
        {
            TelemetryFrameItem item = frame.Items[index];
            if (item is null || item.Sequence <= 0 || !TelemetryValueCodec.TryCopy(item.Notice, out TelemetryNotice notice))
                throw new InvalidDataException("The telemetry notice shape is invalid.");
            if (notice.Context.ProducerScopeId is { } scope && scope != frame.ScopeId)
                throw new InvalidDataException("The telemetry scope and notice differ.");
            items[index] = new(item.Sequence, notice);
        }

        return frame with { Items = Array.AsReadOnly(items) };
    }
}
