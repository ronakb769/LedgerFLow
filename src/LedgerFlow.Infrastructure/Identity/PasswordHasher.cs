using LedgerFlow.Application.Common.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace LedgerFlow.Infrastructure.Identity;

public class PasswordHasher : IPasswordHasher
{
    // PasswordHasher<TUser> never touches the TUser instance, only uses it for generic
    // constraints — a throwaway object keeps the Domain User type out of this dependency.
    private readonly PasswordHasher<object> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(new object(), password);

    public bool Verify(string passwordHash, string providedPassword)
    {
        var result = _hasher.VerifyHashedPassword(new object(), passwordHash, providedPassword);
        return result != PasswordVerificationResult.Failed;
    }
}
