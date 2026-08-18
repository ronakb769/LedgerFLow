using LedgerFlow.Application.Common.Exceptions;
using LedgerFlow.Application.Common.Interfaces;
using LedgerFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace LedgerFlow.Application.Identity.Login;

public class LoginCommandHandler
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);

    private readonly IApplicationDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;

    private static string? _cachedDummyPasswordHash;

    public LoginCommandHandler(
        IApplicationDbContext db,
        IPasswordHasher passwordHasher,
        IJwtTokenService jwtTokenService)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
    }

    public async Task<LoginResult> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var normalizedSlug = command.TenantSlug.Trim().ToLowerInvariant();
        var normalizedEmail = command.Email.Trim().ToUpperInvariant();

        var tenant = await _db.Tenants.SingleOrDefaultAsync(t => t.Slug == normalizedSlug, cancellationToken);

        var user = tenant is null
            ? null
            : await _db.Users.SingleOrDefaultAsync(
                u => u.TenantId == tenant.Id && u.NormalizedEmail == normalizedEmail && u.IsActive,
                cancellationToken);

        // Password verification always runs, even for a tenant/email that doesn't exist, so
        // response time can't be used to enumerate valid accounts.
        var passwordHashToVerify = user?.PasswordHash ?? GetDummyPasswordHash();
        var passwordValid = _passwordHasher.Verify(passwordHashToVerify, command.Password);

        if (tenant is null || user is null || !passwordValid)
            throw new InvalidCredentialsException();

        var accessToken = _jwtTokenService.GenerateAccessToken(user);

        var rawRefreshToken = _jwtTokenService.GenerateRefreshToken();
        var refreshTokenHash = _jwtTokenService.HashRefreshToken(rawRefreshToken);
        var refreshTokenExpiresAt = DateTimeOffset.UtcNow.Add(RefreshTokenLifetime);

        var refreshToken = RefreshToken.Create(user.Id, refreshTokenHash, refreshTokenExpiresAt);
        _db.RefreshTokens.Add(refreshToken);
        await _db.SaveChangesAsync(cancellationToken);

        return new LoginResult(
            accessToken.Value,
            accessToken.ExpiresAt,
            rawRefreshToken,
            refreshTokenExpiresAt,
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.Role.ToString());
    }

    private string GetDummyPasswordHash()
    {
        return _cachedDummyPasswordHash ??= _passwordHasher.Hash($"dummy-{Guid.NewGuid()}");
    }
}
