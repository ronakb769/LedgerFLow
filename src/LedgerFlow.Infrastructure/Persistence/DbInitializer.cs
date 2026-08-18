using LedgerFlow.Application.Common.Interfaces;
using LedgerFlow.Domain.Identity;
using LedgerFlow.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LedgerFlow.Infrastructure.Persistence;

/// <summary>
/// Dev-only convenience seed (one tenant + one admin user) so Login can be exercised locally
/// without a manual provisioning flow, which doesn't exist yet (ADR-0005: no self-registration).
/// </summary>
public static class DbInitializer
{
    public const string DevTenantSlug = "acme-demo";
    public const string DevAdminEmail = "admin@acme-demo.test";
    public const string DevAdminPassword = "ChangeMe123!";

    public static async Task SeedDevelopmentDataAsync(
        LedgerFlowDbContext db,
        IPasswordHasher passwordHasher,
        CancellationToken cancellationToken = default)
    {
        if (await db.Tenants.AnyAsync(cancellationToken))
            return;

        var tenant = Tenant.Create("Acme Demo Corp", DevTenantSlug);
        db.Tenants.Add(tenant);

        var admin = User.Create(
            tenant.Id,
            DevAdminEmail,
            passwordHasher.Hash(DevAdminPassword),
            "Dev",
            "Admin",
            UserRole.Admin);
        db.Users.Add(admin);

        await db.SaveChangesAsync(cancellationToken);
    }
}
