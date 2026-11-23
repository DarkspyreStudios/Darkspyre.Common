using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using Darkspyre.LocalServices.Contracts;

namespace Darkspyre.LocalServices.Platform.MacOS;

/// <summary>Owns ephemeral same-user telemetry sockets using the existing private-directory and peer seams.</summary>
[SupportedOSPlatform("macos")]
public sealed class MacTelemetryTransport : ITelemetryTransport
{
    private const string SocketName = "ingress.sock";
    private static readonly UTF8Encoding EndpointEncoding = new(false, true);

    /// <inheritdoc />
    public Task<ITelemetryListener> ListenAsync(string privateScratchDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = MacPrivateDirectory.OpenOrCreate(Path.Combine(privateScratchDirectory, "telemetry-" + Guid.NewGuid().ToString("N")));
        Socket? socket = null;
        try
        {
            socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            MacThreadDirectory.Run(directory, () => { socket.Bind(new UnixDomainSocketEndPoint(SocketName)); return true; });
            File.SetUnixFileMode(Path.Combine(directory.Path, SocketName), UnixFileMode.UserRead | UnixFileMode.UserWrite);
            socket.Listen(ServiceProtocol.MaximumConnectionRequests);
            return Task.FromResult<ITelemetryListener>(new Listener(directory, socket));
        }
        catch
        {
            socket?.Dispose();
            directory.RemoveChild(SocketName);
            string path = directory.Path;
            directory.Dispose();
            Directory.Delete(path);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<Stream> ConnectAsync(ReadOnlyMemory<byte> endpoint, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = EndpointEncoding.GetString(endpoint.Span);
        if (Path.GetFileName(path) != SocketName) throw new InvalidDataException("The telemetry endpoint is invalid.");
        using MacPrivateDirectory directory = MacPrivateDirectory.OpenExisting(Path.GetDirectoryName(path)!)
            ?? throw new IOException("The telemetry endpoint is unavailable.");
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            // The thread-relative connect stays synchronous; cancellation closes that owned socket if its backlog stalls.
            using CancellationTokenRegistration cancellation = cancellationToken.UnsafeRegister(static state => ((Socket)state!).Dispose(), socket);
            MacThreadDirectory.Run(directory, () => { socket.Connect(new UnixDomainSocketEndPoint(SocketName)); return true; });
            cancellationToken.ThrowIfCancellationRequested();
            MacServiceHandshake.VerifyPeer(socket);
            return Task.FromResult<Stream>(new NetworkStream(socket, ownsSocket: true));
        }
        catch
        {
            socket.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    private sealed class Listener(MacPrivateDirectory directory, Socket socket) : ITelemetryListener
    {
        private readonly byte[] endpoint = EndpointEncoding.GetBytes(Path.Combine(directory.Path, SocketName));
        private int disposed;

        public ReadOnlyMemory<byte> Endpoint => this.endpoint.ToArray();

        public async Task<Stream> AcceptAsync(CancellationToken cancellationToken = default)
        {
            Socket peer = await socket.AcceptAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                MacServiceHandshake.VerifyPeer(peer);
                return new NetworkStream(peer, ownsSocket: true);
            }
            catch { peer.Dispose(); throw; }
        }

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) != 0) return ValueTask.CompletedTask;
            socket.Dispose();
            try { directory.RemoveChild(SocketName); }
            finally { directory.Dispose(); }
            Directory.Delete(directory.Path);
            return ValueTask.CompletedTask;
        }
    }
}
