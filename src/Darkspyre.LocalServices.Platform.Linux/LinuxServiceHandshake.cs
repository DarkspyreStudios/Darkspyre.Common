using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using Darkspyre.LocalServices.Contracts;

namespace Darkspyre.LocalServices.Platform.Linux;

internal static class LinuxServiceHandshake
{
    internal static Task<ServicePeer> AcceptAsync(Socket socket, ServiceDiscovery identity, byte[] capability, CancellationToken token)
        => AuthenticateAsync(socket, stream => ServiceHandshake.AcceptAsync(stream, identity, capability, ServicePlatform.Build, () => LinuxPeerVerification.VerifyPeer(socket), token));
    internal static Task<ServicePeer> ConnectAsync(Socket socket, ServiceDiscovery identity, byte[] capability, HelloMessage hello, CancellationToken token)
        => AuthenticateAsync(socket, stream => ServiceHandshake.ConnectAsync(stream, identity, capability, hello, token));
    private static async Task<ServicePeer> AuthenticateAsync(Socket socket, Func<Stream, Task<ServicePeer>> handshake)
    {
        try { LinuxPeerVerification.VerifyPeer(socket); }
        catch { socket.Dispose(); throw; }
        return await handshake(new NetworkStream(socket, ownsSocket: true)).ConfigureAwait(false);
    }
}
