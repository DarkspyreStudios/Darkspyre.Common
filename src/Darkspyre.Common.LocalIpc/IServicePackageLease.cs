namespace Darkspyre.LocalServices;

/// <summary>An OS-held lease keeping an immutable package alive.</summary>
public interface IServicePackageLease : IDisposable
{
    /// <summary>Whether this lease still holds its native resource.</summary>
    bool IsHeld { get; }
}
