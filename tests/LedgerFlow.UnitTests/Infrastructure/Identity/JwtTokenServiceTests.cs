using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using LedgerFlow.Domain.Identity;
using LedgerFlow.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace LedgerFlow.UnitTests.Infrastructure.Identity;

public class JwtTokenServiceTests
{
    private readonly JwtTokenService _sut = new(Options.Create(new JwtOptions
    {
        Issuer = "LedgerFlow.Tests",
        Audience = "LedgerFlow.Tests.Client",
        SigningKey = "unit-test-signing-key-at-least-32-bytes-long!!",
        AccessTokenExpiryMinutes = 15
    }));

    private static User CreateUser() => User.Create(
        tenantId: Guid.CreateVersion7(),
        email: "user@example.com",
        passwordHash: "irrelevant-for-this-test",
        firstName: "Ada",
        lastName: "Lovelace",
        role: UserRole.Manager);

    [Fact]
    public void GenerateAccessToken_embeds_tenant_and_role_claims_needed_by_downstream_authorization()
    {
        var user = CreateUser();

        var token = _sut.GenerateAccessToken(user);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Value);
        jwt.Claims.Should().Contain(c => c.Type == "tenant_id" && c.Value == user.TenantId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == JwtRegisteredClaimNames.Sub && c.Value == user.Id.ToString());
        jwt.Claims.Should().Contain(c => c.Value == UserRole.Manager.ToString());
    }

    [Fact]
    public void GenerateAccessToken_expiry_matches_configured_lifetime()
    {
        var user = CreateUser();
        var before = DateTimeOffset.UtcNow;

        var token = _sut.GenerateAccessToken(user);

        token.ExpiresAt.Should().BeCloseTo(before.AddMinutes(15), precision: TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void GenerateRefreshToken_produces_unique_values()
    {
        var first = _sut.GenerateRefreshToken();
        var second = _sut.GenerateRefreshToken();

        first.Should().NotBe(second);
    }

    [Fact]
    public void HashRefreshToken_is_deterministic_so_a_presented_token_can_be_looked_up_by_hash()
    {
        const string rawToken = "some-raw-refresh-token-value";

        _sut.HashRefreshToken(rawToken).Should().Be(_sut.HashRefreshToken(rawToken));
    }

    [Fact]
    public void HashRefreshToken_produces_different_hashes_for_different_tokens()
    {
        _sut.HashRefreshToken("token-a").Should().NotBe(_sut.HashRefreshToken("token-b"));
    }
}
