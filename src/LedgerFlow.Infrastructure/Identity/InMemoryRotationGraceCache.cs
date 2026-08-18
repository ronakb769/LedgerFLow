using LedgerFlow.Application.Common.Interfaces;
using Microsoft.Extensions.Caching.Memory;

namespace LedgerFlow.Infrastructure.Identity;

/// <summary>
/// Per-instance cache — correct for a single Kestrel instance (current deployment shape).
/// Once the app runs on more than one instance, this needs to move to Redis (Phase 10) so a
/// losing request landing on a different instance than the winner can still find the successor.
/// Until then, RefreshTokenCommandHandler's sibling-token fallback covers the gap.
/// </summary>
public class InMemoryRotationGraceCache(IMemoryCache cache) : IRotationGraceCache
{
    public void RememberSuccessor(string predecessorTokenHash, string successorRawToken, TimeSpan ttl)
    {
        cache.Set(CacheKey(predecessorTokenHash), successorRawToken, ttl);
    }

    public bool TryGetSuccessor(string predecessorTokenHash, out string? successorRawToken)
    {
        return cache.TryGetValue(CacheKey(predecessorTokenHash), out successorRawToken);
    }

    private static string CacheKey(string predecessorTokenHash) => $"refresh-rotation:{predecessorTokenHash}";
}
