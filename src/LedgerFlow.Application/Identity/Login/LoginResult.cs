namespace LedgerFlow.Application.Identity.Login;

public record LoginResult(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    Guid UserId,
    string Email,
    string FirstName,
    string LastName,
    string Role);
