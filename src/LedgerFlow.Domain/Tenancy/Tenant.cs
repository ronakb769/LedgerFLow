using LedgerFlow.Domain.Common;

namespace LedgerFlow.Domain.Tenancy;

public class Tenant : Entity
{
    public string Name { get; private set; } = null!;
    public string Slug { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }

    private Tenant()
    {
    }

    /// <summary>
    /// Slug is the client-facing, URL-safe identifier used to resolve which tenant a login
    /// request belongs to, before the user is authenticated (no session/claims exist yet to
    /// carry TenantId at that point).
    /// </summary>
    public static Tenant Create(string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Tenant name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(slug))
            throw new ArgumentException("Tenant slug is required.", nameof(slug));

        return new Tenant
        {
            Name = name.Trim(),
            Slug = slug.Trim().ToLowerInvariant(),
            CreatedAt = DateTimeOffset.UtcNow
        };
    }
}
