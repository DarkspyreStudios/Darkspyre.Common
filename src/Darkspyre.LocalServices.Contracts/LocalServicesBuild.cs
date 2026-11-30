namespace Darkspyre.LocalServices;

/// <summary>
/// The local-services library build a process or a connected service runs. The platform exposes its own through
/// <c>ServicePlatform.Build</c>, with the operating system fixed in source and no runtime detection.
/// </summary>
/// <param name="OperatingSystem">The operating system the library build targets: macos, linux or windows.</param>
/// <param name="LibraryVersion">The Darkspyre.LocalServices assembly version that served or connected.</param>
/// <param name="ProtocolVersion">The <c>ServiceProtocol.Version</c> wire that build speaks.</param>
public sealed record LocalServicesBuild(string OperatingSystem, string LibraryVersion, int ProtocolVersion);
