using LedgerFlow.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LedgerFlow.Application.Identity.Logout;

public class LogoutCommandHandler
{
    private readonly IApplicationDbContext _db;
    private readonly IJwtTokenService _jwtTokenService;

    public LogoutCommandHandler(IApplicationDbContext db, IJwtTokenService jwtTokenService)
    {
        _db = db;
        _jwtTokenService = jwtTokenService;
    }

    public async Task HandleAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        var presentedHash = _jwtTokenService.HashRefreshToken(command.RawRefreshToken);

        var token = await _db.RefreshTokens
            .SingleOrDefaultAsync(t => t.TokenHash == presentedHash, cancellationToken);

        // Idempotent: logging out with an already-invalid token is not an error.
        if (token is null || token.IsRevoked)
            return;

        token.Revoke();
        await _db.SaveChangesAsync(cancellationToken);
    }
}
