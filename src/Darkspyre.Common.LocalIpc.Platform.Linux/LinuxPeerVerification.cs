using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;

namespace Darkspyre.LocalServices.Platform.Linux;

/// <summary>Checks a socket's peer against the effective user through SO_PEERCRED.</summary>
internal static class LinuxPeerVerification
{
    internal static void VerifyPeer(Socket socket)
    {
        uint length = 12;
        if (LinuxNative.GetPeerIdentity(socket.SafeHandle, 1, 17, out LinuxNative.PeerCredentials peer, ref length) != 0 || length != 12)
            throw LinuxNative.Error("SO_PEERCRED", Marshal.GetLastPInvokeError());
        if (peer.UserId != LinuxNative.EffectiveUserId()) throw new AuthenticationException("The local service peer belongs to another OS user.");
    }
}
