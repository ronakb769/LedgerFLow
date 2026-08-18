using FluentAssertions;
using LedgerFlow.Infrastructure.Identity;

namespace LedgerFlow.UnitTests.Infrastructure.Identity;

public class PasswordHasherTests
{
    private readonly PasswordHasher _sut = new();

    [Fact]
    public void Verify_returns_true_for_the_password_that_was_hashed()
    {
        var hash = _sut.Hash("Correct-Horse-Battery-Staple1!");

        _sut.Verify(hash, "Correct-Horse-Battery-Staple1!").Should().BeTrue();
    }

    [Fact]
    public void Verify_returns_false_for_a_different_password()
    {
        var hash = _sut.Hash("Correct-Horse-Battery-Staple1!");

        _sut.Verify(hash, "some-other-password").Should().BeFalse();
    }

    [Fact]
    public void Hash_produces_a_different_value_each_time_for_the_same_password()
    {
        var first = _sut.Hash("same-password");
        var second = _sut.Hash("same-password");

        // Adaptive hashing salts each call, so identical inputs must not produce identical
        // hashes — otherwise two users with the same password would be visibly linkable in the DB.
        first.Should().NotBe(second);
    }
}
