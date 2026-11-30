namespace Darkspyre.Common.Telemetry;

/// <summary>Private write-only IPC binding; never a signal, log attribute or provider setting.</summary>
/// <param name="ProducerId">The producing module instance the binding was issued for.</param>
/// <param name="Endpoint">The platform's opaque private endpoint bytes.</param>
/// <param name="Capability">The opaque single-use channel capability bytes.</param>
/// <gotcha>Byte arrays are copied on input and output. Diagnostic rendering never reveals their values.</gotcha>
public sealed record RemoteTelemetryBinding(Guid ProducerId, byte[] Endpoint, byte[] Capability)
{
    private readonly byte[] endpoint = Endpoint?.ToArray() ?? throw new ArgumentNullException(nameof(Endpoint));
    private readonly byte[] capability = Capability?.ToArray() ?? throw new ArgumentNullException(nameof(Capability));

    /// <summary>A defensive copy of the platform's private endpoint representation.</summary>
    public byte[] Endpoint { get => this.endpoint.ToArray(); init => this.endpoint = value.ToArray(); }

    /// <summary>A defensive copy of the private channel capability.</summary>
    public byte[] Capability { get => this.capability.ToArray(); init => this.capability = value.ToArray(); }

    /// <summary>Renders no endpoint or capability bytes.</summary>
    public override string ToString() => "RemoteTelemetryBinding { redacted }";
}
