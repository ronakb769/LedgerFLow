namespace LedgerFlow.Application.Common.Interfaces;

/// <summary>
/// Short-lived cache letting a losing concurrent refresh request recover the exact raw
/// successor token the winning request already issued — needed only because raw refresh
/// tokens are never persisted, only their hash. Not the security boundary: see
/// RefreshTokenRotationPolicy for that. A cache miss must degrade gracefully, not fail closed.
/// </summary>
public interface IRotationGraceCache
{
    void RememberSuccessor(string predecessorTokenHash, string successorRawToken, TimeSpan ttl);

    bool TryGetSuccessor(string predecessorTokenHash, out string? successorRawToken);
}
