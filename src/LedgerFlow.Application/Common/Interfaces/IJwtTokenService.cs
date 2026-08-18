using LedgerFlow.Domain.Identity;

namespace LedgerFlow.Application.Common.Interfaces;

public interface IJwtTokenService
{
    AccessToken GenerateAccessToken(User user);

    string GenerateRefreshToken();

    string HashRefreshToken(string rawToken);
}

public record AccessToken(string Value, DateTimeOffset ExpiresAt);
