using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace LedgerFlow.IntegrationTests;

/// <summary>
/// Points the app at a dedicated local database, separate from the dev DB used for manual
/// testing (ADR-0006: local SQLEXPRESS, Docker unavailable pending WSL2). Environment is forced
/// to Development so Program.cs's existing migrate+seed block runs unchanged — the same code
/// path real local development already relies on, not a parallel test-only setup.
/// </summary>
public class ApiWebApplicationFactory : WebApplicationFactory<Program>
{
    public const string DevTenantSlug = "acme-demo";
    public const string DevAdminEmail = "admin@acme-demo.test";
    public const string DevAdminPassword = "ChangeMe123!";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:LedgerFlowDb"] =
                    "Server=.\\SQLEXPRESS;Database=LedgerFlow_IntegrationTests;Trusted_Connection=True;TrustServerCertificate=True;",
                ["Jwt:Issuer"] = "LedgerFlow.IntegrationTests",
                ["Jwt:Audience"] = "LedgerFlow.IntegrationTests.Client",
                ["Jwt:AccessTokenExpiryMinutes"] = "15",
                ["Jwt:SigningKey"] = "integration-test-signing-key-at-least-32-bytes-long-for-hs256"
            });
        });
    }
}
