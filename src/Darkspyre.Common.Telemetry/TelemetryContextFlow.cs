namespace Darkspyre.Common.Telemetry;

/// <summary>Flows copied primitive correlation through owned asynchronous work.</summary>
/// <gotcha>Detached writers and pumps suppress inherited execution context; this flow grants no ownership or read authority.</gotcha>
public static class TelemetryContextFlow
{
    private static readonly AsyncLocal<TelemetryContext?> Ambient = new();

    /// <summary>The current copied correlation value, or null outside an owned scope.</summary>
    public static TelemetryContext? Current => Ambient.Value;

    /// <summary>Enters a copied context and returns a value-only lease that restores the previous value.</summary>
    public static IDisposable Enter(TelemetryContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        TelemetryContext? previous = Ambient.Value;
        Ambient.Value = context with { };
        return new Restore(previous);
    }

    private sealed class Restore(TelemetryContext? previous) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) == 0) Ambient.Value = previous;
        }
    }
}
