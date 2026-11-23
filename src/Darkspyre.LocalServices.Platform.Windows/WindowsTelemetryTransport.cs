using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace Darkspyre.LocalServices.Platform.Windows;

/// <summary>Owns ephemeral same-user telemetry pipes using the existing private directory, ACL and peer seams.</summary>
public sealed class WindowsTelemetryTransport : ITelemetryTransport
{
    private static readonly UTF8Encoding EndpointEncoding = new(false, true);

    /// <inheritdoc />
    public Task<ITelemetryListener> ListenAsync(string privateScratchDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = WindowsPrivateDirectory.OpenOrCreate(Path.Combine(privateScratchDirectory, "telemetry-" + Guid.NewGuid().ToString("N")));
        try { return Task.FromResult<ITelemetryListener>(new Listener(directory)); }
        catch
        {
            string path = directory.Path;
            directory.Dispose();
            Directory.Delete(path);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<Stream> ConnectAsync(ReadOnlyMemory<byte> endpoint, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = EndpointEncoding.GetString(endpoint.Span);
        using WindowsPrivateDirectory directory = WindowsPrivateDirectory.OpenExisting(path)
            ?? throw new IOException("The telemetry endpoint is unavailable.");
        var pipe = new NamedPipeClientStream(".", WindowsServiceListener.PipeName(directory), PipeDirection.InOut,
            PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None);
        try
        {
            // One attempt against a published endpoint; an absent owner is not a reconnect policy.
            await pipe.ConnectAsync(0, cancellationToken).ConfigureAwait(false);
            WindowsPipeIdentity.VerifyServer(pipe);
            return pipe;
        }
        catch { pipe.Dispose(); throw; }
    }

    private sealed class Listener : ITelemetryListener
    {
        private readonly WindowsPrivateDirectory directory;
        private readonly byte[] endpoint;
        private readonly object gate = new();
        private readonly SemaphoreSlim accepting = new(1, 1);
        private readonly CancellationTokenSource stopping = new();
        private NamedPipeServerStream pending;
        private bool disposed;

        internal Listener(WindowsPrivateDirectory directory)
        {
            this.directory = directory;
            this.endpoint = EndpointEncoding.GetBytes(directory.Path);
            this.pending = WindowsServiceListener.CreatePipe(directory, first: true);
        }

        public ReadOnlyMemory<byte> Endpoint => this.endpoint.ToArray();

        public async Task<Stream> AcceptAsync(CancellationToken cancellationToken = default)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.stopping.Token);
            await this.accepting.WaitAsync(stop.Token).ConfigureAwait(false);
            NamedPipeServerStream? pipe = null;
            try
            {
                lock (this.gate)
                {
                    ObjectDisposedException.ThrowIf(this.disposed, this);
                    pipe = this.pending;
                }
                await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                lock (this.gate)
                {
                    ObjectDisposedException.ThrowIf(this.disposed, this);
                    this.pending = WindowsServiceListener.CreatePipe(this.directory, first: false);
                }
                WindowsPipeIdentity.VerifyClient(pipe);
                NamedPipeServerStream result = pipe;
                pipe = null;
                return result;
            }
            finally { pipe?.Dispose(); this.accepting.Release(); }
        }

        public ValueTask DisposeAsync()
        {
            lock (this.gate)
            {
                if (this.disposed) return ValueTask.CompletedTask;
                this.disposed = true;
                this.stopping.Cancel();
                this.pending.Dispose();
            }
            this.directory.Dispose();
            Directory.Delete(this.directory.Path);
            // Accept continuations still own the managed semaphore/token source until they settle.
            return ValueTask.CompletedTask;
        }
    }
}
