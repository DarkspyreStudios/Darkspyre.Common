namespace Darkspyre.LocalServices;

/// <summary>Shared values of the same-user socket and pipe layer the service and telemetry transports build on.</summary>
public static class LocalIpc
{
    /// <summary>The listen backlog every local listener asks the OS for, and the ceiling its per-connection requests keep to.</summary>
    public const int ListenBacklog = 32;
}
