using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Darkspyre.LocalServices.Platform.MacOS;

/// <summary>A process's incarnation, "&lt;pid&gt;.&lt;pid version&gt;", from its kernel audit token.</summary>
/// <remarks>
/// The kernel gives a new process a new pid version even when it reuses a process id, so a later process never
/// matches an earlier incarnation. An incarnation is not secret.
/// </remarks>
[SupportedOSPlatform("macos")]
public static partial class MacProcessIncarnation
{
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";
    private const string LibBsm = "/usr/lib/libbsm.dylib";
    private const int TaskAuditToken = 15;        // TASK_AUDIT_TOKEN, mach/task_info.h
    private const uint TaskAuditTokenCount = 8;   // TASK_AUDIT_TOKEN_COUNT: sizeof(audit_token_t) / sizeof(natural_t)
    private const int LocalSocketLevel = 0;       // SOL_LOCAL, sys/un.h
    private const int LocalPeerToken = 0x006;     // LOCAL_PEERTOKEN, sys/un.h
    private const uint AuditTokenSize = 32;       // sizeof(audit_token_t): eight 32-bit values

    private static string? current;

    /// <summary>This process's incarnation, from task_info(mach_task_self(), TASK_AUDIT_TOKEN).</summary>
    /// <exception cref="IOException">The operating system did not report this process's audit token.</exception>
    public static string Current => current ??= ReadCurrent();

    /// <summary>
    /// The incarnation of the process on the other end of a connected Unix domain socket, from
    /// getsockopt(SOL_LOCAL, LOCAL_PEERTOKEN), recorded by the kernel when the socket connected.
    /// </summary>
    /// <param name="socket">A connected Unix domain socket.</param>
    /// <exception cref="IOException">The operating system did not report the peer.</exception>
    public static string Peer(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);
        uint length = AuditTokenSize;
        if (GetSocketOption(socket.SafeHandle, LocalSocketLevel, LocalPeerToken, out AuditToken token, ref length) != 0)
            throw MacNative.Error("getsockopt(LOCAL_PEERTOKEN)", Marshal.GetLastPInvokeError());
        if (length != AuditTokenSize) throw new IOException("The operating system returned a peer audit token of an unexpected size.");
        return Format(token);
    }

    /// <summary>The process id part of an incarnation.</summary>
    /// <param name="incarnation">An incarnation from <see cref="Current"/> or <see cref="Peer"/>.</param>
    /// <exception cref="FormatException"><paramref name="incarnation"/> is not "&lt;pid&gt;.&lt;pid version&gt;".</exception>
    public static int ProcessId(string incarnation)
    {
        ArgumentNullException.ThrowIfNull(incarnation);
        string[] parts = incarnation.Split('.');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int processId) || processId <= 0
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out _))
            throw new FormatException("The process incarnation is not \"<pid>.<pid version>\".");
        return processId;
    }

    private static string ReadCurrent()
    {
        // mach_task_self() is the exported variable mach_task_self_ (mach/mach_init.h).
        nint library = NativeLibrary.Load(LibSystem);
        nint address = NativeLibrary.GetExport(library, "mach_task_self_");
        uint task = (uint)Marshal.ReadInt32(address);
        uint count = TaskAuditTokenCount;
        int result = TaskInfo(task, TaskAuditToken, out AuditToken token, ref count);
        if (result != 0 || count != TaskAuditTokenCount)
            throw new IOException($"Local service task_info(TASK_AUDIT_TOKEN) failed (kern_return {result}).");
        return Format(token);
    }

    private static string Format(AuditToken token) =>
        string.Create(CultureInfo.InvariantCulture, $"{AuditTokenToProcessId(token)}.{AuditTokenToProcessIdVersion(token)}");

    // audit_token_t from mach/message.h: eight 32-bit values.
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct AuditToken
    {
        private fixed uint values[8];
    }

    [LibraryImport(LibSystem, EntryPoint = "task_info")]
    private static partial int TaskInfo(uint task, int flavor, out AuditToken info, ref uint count);

    [LibraryImport(LibSystem, EntryPoint = "getsockopt", SetLastError = true)]
    private static partial int GetSocketOption(System.Net.Sockets.SafeSocketHandle socket, int level, int name, out AuditToken value, ref uint length);

    // The audit_token_to_* accessors are in libbsm, which libSystem does not export.
    [LibraryImport(LibBsm, EntryPoint = "audit_token_to_pid")]
    private static partial int AuditTokenToProcessId(AuditToken token);

    [LibraryImport(LibBsm, EntryPoint = "audit_token_to_pidversion")]
    private static partial int AuditTokenToProcessIdVersion(AuditToken token);
}
