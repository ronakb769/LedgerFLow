namespace LedgerFlow.Application.Identity.Login;

public record LoginCommand(string TenantSlug, string Email, string Password);
