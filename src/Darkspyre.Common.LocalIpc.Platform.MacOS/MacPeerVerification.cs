using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Authentication;

namespace Darkspyre.LocalServices.Platform.MacOS;

/// <summary>Checks a socket's peer against the effective user through getpeereid.</summary>
[SupportedOSPlatform("macos")]
internal static class MacPeerVerification
{
    internal static void VerifyPeer(Socket socket)
    {
        if (MacNative.GetPeerIdentity(socket.SafeHandle, out uint userId, out _) != 0)
            throw MacNative.Error("getpeereid", Marshal.GetLastPInvokeError());
        if (userId != MacNative.EffectiveUserId()) throw new AuthenticationException("The local service peer belongs to another OS user.");
    }
}
