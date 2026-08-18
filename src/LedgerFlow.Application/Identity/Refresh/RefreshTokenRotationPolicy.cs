using LedgerFlow.Domain.Identity;

namespace LedgerFlow.Application.Identity.Refresh;

public static class RefreshTokenRotationPolicy
{
    /// <summary>
    /// True when a revoked token's revocation looks like the losing side of a legitimate
    /// concurrent refresh (e.g. two browser tabs refreshing near-simultaneously) rather than
    /// genuine reuse of a stolen token: it was revoked BY a rotation (has a successor, unlike a
    /// family-wide security revocation which leaves ReplacedByTokenId null) and that rotation
    /// happened recently enough to still fall within the grace window. This is the durable,
    /// DB-backed security decision — independent of whether any in-memory cache of the raw
    /// successor value happens to still be warm.
    /// </summary>
    public static bool IsBenignConcurrentRotation(RefreshToken revokedToken, DateTimeOffset now, TimeSpan graceWindow)
    {
        return revokedToken.ReplacedByTokenId is not null
               && revokedToken.RevokedAt is not null
               && now - revokedToken.RevokedAt.Value <= graceWindow;
    }
}
