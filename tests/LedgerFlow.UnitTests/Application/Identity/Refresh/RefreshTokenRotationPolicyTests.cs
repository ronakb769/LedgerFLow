using FluentAssertions;
using LedgerFlow.Application.Identity.Refresh;
using LedgerFlow.Domain.Identity;

namespace LedgerFlow.UnitTests.Application.Identity.Refresh;

public class RefreshTokenRotationPolicyTests
{
    private static readonly TimeSpan GraceWindow = TimeSpan.FromSeconds(10);

    [Fact]
    public void Revoked_with_a_successor_within_the_grace_window_is_benign()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddDays(14));
        token.Revoke(Guid.CreateVersion7());

        var result = RefreshTokenRotationPolicy.IsBenignConcurrentRotation(
            token, token.RevokedAt!.Value.AddSeconds(2), GraceWindow);

        result.Should().BeTrue();
    }

    [Fact]
    public void Revoked_with_a_successor_outside_the_grace_window_is_not_benign()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddDays(14));
        token.Revoke(Guid.CreateVersion7());

        var result = RefreshTokenRotationPolicy.IsBenignConcurrentRotation(
            token, token.RevokedAt!.Value.AddSeconds(30), GraceWindow);

        result.Should().BeFalse();
    }

    [Fact]
    public void Revoked_with_no_successor_is_never_benign_even_immediately_after()
    {
        // No replacement id means this was a family-wide security revocation, not a rotation.
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddDays(14));
        token.Revoke();

        var result = RefreshTokenRotationPolicy.IsBenignConcurrentRotation(
            token, token.RevokedAt!.Value, GraceWindow);

        result.Should().BeFalse();
    }

    [Fact]
    public void A_token_that_was_never_revoked_is_not_benign()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddDays(14));

        var result = RefreshTokenRotationPolicy.IsBenignConcurrentRotation(token, DateTimeOffset.UtcNow, GraceWindow);

        result.Should().BeFalse();
    }
}
