using LedgerFlow.Application.Common.Exceptions;
using LedgerFlow.Application.Common.Interfaces;
using LedgerFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace LedgerFlow.Application.Identity.Refresh;

public class RefreshTokenCommandHandler
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);

    // Bounded on purpose: wide enough to absorb a genuine multi-tab race (milliseconds to a
    // couple of seconds apart), narrow enough that it can't be abused as a de-facto multi-use
    // window for a token that's actually been stolen.
    private static readonly TimeSpan RotationGraceWindow = TimeSpan.FromSeconds(10);

    // Real races resolve in milliseconds, so a short poll lets a losing request almost always
    // find the winner's cached successor and share it, instead of needing the sibling-mint
    // fallback. This is a liveness nicety only — IsBenignConcurrentRotation already made the
    // security decision before any of this runs.
    private static readonly TimeSpan CacheRetryDelay = TimeSpan.FromMilliseconds(50);
    private const int CacheRetryAttempts = 2;

    private readonly IApplicationDbContext _db;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IRotationGraceCache _rotationGraceCache;

    public RefreshTokenCommandHandler(
        IApplicationDbContext db,
        IJwtTokenService jwtTokenService,
        IRotationGraceCache rotationGraceCache)
    {
        _db = db;
        _jwtTokenService = jwtTokenService;
        _rotationGraceCache = rotationGraceCache;
    }

    public async Task<RefreshTokenResult> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        var presentedHash = _jwtTokenService.HashRefreshToken(command.RawRefreshToken);

        // AsNoTracking matters here, not just as an optimization: ExecuteUpdateAsync below
        // writes straight to the database and bypasses the change tracker entirely. If this
        // entity were tracked, a later re-query by the same Id would return this stale in-memory
        // instance via identity resolution instead of the fresh, post-ExecuteUpdate row —
        // exactly the bug that made a losing concurrent request misread its rival's committed
        // rotation as still-unrotated and wrongly conclude the token had been reused.
        var existingToken = await _db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.TokenHash == presentedHash, cancellationToken);

        if (existingToken is null)
            throw new InvalidRefreshTokenException();

        if (existingToken.IsRevoked)
            return await HandleRevokedTokenAsync(existingToken, presentedHash, cancellationToken);

        if (existingToken.IsExpired)
            throw new InvalidRefreshTokenException();

        var user = await _db.Users.AsNoTracking().SingleOrDefaultAsync(
            u => u.Id == existingToken.UserId && u.IsActive, cancellationToken);
        if (user is null)
            throw new InvalidRefreshTokenException();

        var rawNewRefreshToken = _jwtTokenService.GenerateRefreshToken();
        var newRefreshTokenHash = _jwtTokenService.HashRefreshToken(rawNewRefreshToken);
        var newRefreshTokenExpiresAt = DateTimeOffset.UtcNow.Add(RefreshTokenLifetime);
        var newToken = RefreshToken.Create(user.Id, newRefreshTokenHash, newRefreshTokenExpiresAt);

        // Claim the predecessor atomically and only commit once the successor is safely
        // persisted too — without the transaction, a failure in the insert after a successful
        // claim would leave A permanently revoked with ReplacedByTokenId pointing at a token
        // that was never actually written, breaking that session with no way to recover.
        await using var transaction = await _db.BeginTransactionAsync(cancellationToken);

        var rowsAffected = await _db.RefreshTokens
            .Where(t => t.Id == existingToken.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.RevokedAt, DateTimeOffset.UtcNow)
                .SetProperty(t => t.ReplacedByTokenId, newToken.Id), cancellationToken);

        if (rowsAffected == 0)
        {
            // Lost the race: another request claimed this token first. Defer to its result
            // rather than treating our own loss as reuse.
            await transaction.RollbackAsync(cancellationToken);

            var winningToken = await _db.RefreshTokens
                .AsNoTracking()
                .SingleAsync(t => t.Id == existingToken.Id, cancellationToken);
            return await HandleRevokedTokenAsync(winningToken, presentedHash, cancellationToken);
        }

        _db.RefreshTokens.Add(newToken);
        await _db.SaveChangesAsync(cancellationToken);

        // Populated before commit, not after: the row lock held by this transaction is what
        // blocks a concurrent loser, so the cache should already be warm by the time COMMIT
        // releases that lock and unblocks them — maximizing the odds they hit the cache path
        // instead of needing the retry loop or sibling fallback below.
        _rotationGraceCache.RememberSuccessor(presentedHash, rawNewRefreshToken, RotationGraceWindow);

        await transaction.CommitAsync(cancellationToken);

        var accessToken = _jwtTokenService.GenerateAccessToken(user);

        return new RefreshTokenResult(accessToken.Value, accessToken.ExpiresAt, rawNewRefreshToken, newRefreshTokenExpiresAt);
    }

    private async Task<RefreshTokenResult> HandleRevokedTokenAsync(
        RefreshToken revokedToken, string presentedHash, CancellationToken cancellationToken)
    {
        if (!RefreshTokenRotationPolicy.IsBenignConcurrentRotation(revokedToken, DateTimeOffset.UtcNow, RotationGraceWindow))
        {
            // Either revoked outside the grace window (a genuinely stale token being replayed)
            // or revoked with no successor (a prior security revocation) — both are real reuse.
            await RevokeAllActiveTokensForUserAsync(revokedToken.UserId, cancellationToken);
            throw new TokenReuseDetectedException();
        }

        var user = await _db.Users.AsNoTracking().SingleOrDefaultAsync(
            u => u.Id == revokedToken.UserId && u.IsActive, cancellationToken);
        if (user is null)
            throw new InvalidRefreshTokenException();

        string? cachedRawSuccessor = null;
        for (var attempt = 0; attempt <= CacheRetryAttempts; attempt++)
        {
            if (_rotationGraceCache.TryGetSuccessor(presentedHash, out cachedRawSuccessor) && cachedRawSuccessor is not null)
                break;

            if (attempt < CacheRetryAttempts)
                await Task.Delay(CacheRetryDelay, cancellationToken);
        }

        if (cachedRawSuccessor is not null)
        {
            var successor = await _db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(
                t => t.Id == revokedToken.ReplacedByTokenId, cancellationToken);

            if (successor is not null && successor.IsActive)
            {
                var accessToken = _jwtTokenService.GenerateAccessToken(user);
                return new RefreshTokenResult(accessToken.Value, accessToken.ExpiresAt, cachedRawSuccessor, successor.ExpiresAt);
            }
        }

        // Within the grace window and confirmed benign by DB truth, but the raw successor still
        // isn't in cache after retrying (instance restart, eviction, or — before Phase 10 adds
        // Redis — a second app instance). We can't hand back a value we never persisted, so mint
        // a sibling rather than failing a legitimate concurrent user or treating them as an
        // attacker.
        var rawSiblingToken = _jwtTokenService.GenerateRefreshToken();
        var siblingHash = _jwtTokenService.HashRefreshToken(rawSiblingToken);
        var siblingExpiresAt = DateTimeOffset.UtcNow.Add(RefreshTokenLifetime);
        var sibling = RefreshToken.Create(user.Id, siblingHash, siblingExpiresAt);

        _db.RefreshTokens.Add(sibling);
        await _db.SaveChangesAsync(cancellationToken);

        var siblingAccessToken = _jwtTokenService.GenerateAccessToken(user);
        return new RefreshTokenResult(siblingAccessToken.Value, siblingAccessToken.ExpiresAt, rawSiblingToken, siblingExpiresAt);
    }

    private async Task RevokeAllActiveTokensForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
            token.Revoke();

        await _db.SaveChangesAsync(cancellationToken);
    }
}
