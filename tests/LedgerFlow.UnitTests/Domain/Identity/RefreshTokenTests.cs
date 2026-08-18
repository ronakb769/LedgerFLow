using FluentAssertions;
using LedgerFlow.Domain.Identity;

namespace LedgerFlow.UnitTests.Domain.Identity;

public class RefreshTokenTests
{
    [Fact]
    public void A_newly_created_token_is_active()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddDays(14));

        token.IsActive.Should().BeTrue();
        token.IsRevoked.Should().BeFalse();
        token.IsExpired.Should().BeFalse();
    }

    [Fact]
    public void A_token_past_its_expiry_is_no_longer_active()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddSeconds(-1));

        token.IsExpired.Should().BeTrue();
        token.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Revoke_marks_the_token_inactive_and_records_when_it_was_revoked()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddDays(14));

        token.Revoke();

        token.IsRevoked.Should().BeTrue();
        token.IsActive.Should().BeFalse();
        token.RevokedAt.Should().NotBeNull();
    }

    [Fact]
    public void Revoke_with_a_replacement_id_links_the_rotation_chain()
    {
        var token = RefreshToken.Create(Guid.CreateVersion7(), "hash", DateTimeOffset.UtcNow.AddDays(14));
        var replacementId = Guid.CreateVersion7();

        token.Revoke(replacementId);

        // This link is what distinguishes a normal rotation from a reuse-detected revocation:
        // the handler can tell "used once and rotated away" apart from "forcibly killed".
        token.ReplacedByTokenId.Should().Be(replacementId);
    }
}
