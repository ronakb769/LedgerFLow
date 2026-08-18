namespace LedgerFlow.Api.Contracts.Auth;

public record LoginResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, UserSummary User);

public record UserSummary(Guid Id, string Email, string FirstName, string LastName, string Role);
