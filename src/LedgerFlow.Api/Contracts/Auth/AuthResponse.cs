namespace LedgerFlow.Api.Contracts.Auth;

public record AuthResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt);
