using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Darkspyre.LocalServices.Platform.Windows;

/// <summary>Names and creates the same-user named pipes the service and telemetry listeners accept.</summary>
internal static class WindowsPipeFactory
{
    // One name per runtime folder and user, so two copies of the app, each with its own folder, never share a pipe.
    internal static string PipeName(WindowsPrivateDirectory directory)
        => "Darkspyre." + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            directory.Path.ToUpperInvariant() + "\n" + WindowsFileSecurity.User.Value)));

    internal static NamedPipeServerStream CreatePipe(WindowsPrivateDirectory directory, bool first)
    {
        var security = new PipeSecurity();
        security.SetOwner(WindowsFileSecurity.User);
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(WindowsFileSecurity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(PipeName(directory), PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : 0), 0, 0, security);
    }
}
