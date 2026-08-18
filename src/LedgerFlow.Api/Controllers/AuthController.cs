using LedgerFlow.Api.Contracts.Auth;
using LedgerFlow.Application.Common.Exceptions;
using LedgerFlow.Application.Identity.Login;
using LedgerFlow.Application.Identity.Logout;
using LedgerFlow.Application.Identity.Refresh;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LedgerFlow.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    LoginCommandHandler loginHandler,
    RefreshTokenCommandHandler refreshHandler,
    LogoutCommandHandler logoutHandler) : ControllerBase
{
    private const string RefreshTokenCookieName = "refreshToken";

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginCommand command, CancellationToken cancellationToken)
    {
        try
        {
            var result = await loginHandler.HandleAsync(command, cancellationToken);

            SetRefreshTokenCookie(result.RefreshToken, result.RefreshTokenExpiresAt);

            return Ok(new LoginResponse(
                result.AccessToken,
                result.AccessTokenExpiresAt,
                new UserSummary(result.UserId, result.Email, result.FirstName, result.LastName, result.Role)));
        }
        catch (InvalidCredentialsException)
        {
            return Unauthorized();
        }
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(RefreshTokenCookieName, out var rawRefreshToken)
            || string.IsNullOrEmpty(rawRefreshToken))
        {
            return Unauthorized();
        }

        try
        {
            var result = await refreshHandler.HandleAsync(new RefreshTokenCommand(rawRefreshToken), cancellationToken);

            SetRefreshTokenCookie(result.RefreshToken, result.RefreshTokenExpiresAt);

            return Ok(new AuthResponse(result.AccessToken, result.AccessTokenExpiresAt));
        }
        catch (TokenReuseDetectedException)
        {
            DeleteRefreshTokenCookie();
            return Unauthorized();
        }
        catch (InvalidRefreshTokenException)
        {
            DeleteRefreshTokenCookie();
            return Unauthorized();
        }
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (Request.Cookies.TryGetValue(RefreshTokenCookieName, out var rawRefreshToken)
            && !string.IsNullOrEmpty(rawRefreshToken))
        {
            await logoutHandler.HandleAsync(new LogoutCommand(rawRefreshToken), cancellationToken);
        }

        DeleteRefreshTokenCookie();
        return NoContent();
    }

    private void SetRefreshTokenCookie(string rawRefreshToken, DateTimeOffset expiresAt)
    {
        Response.Cookies.Append(RefreshTokenCookieName, rawRefreshToken, BuildRefreshTokenCookieOptions(expiresAt));
    }

    private void DeleteRefreshTokenCookie()
    {
        // Cookies.Delete(name) alone emits Path=/ by default, which does NOT match a cookie
        // set with Path=/api/auth in a real browser — the deletion silently no-ops and the
        // stale cookie keeps being sent. Options here must mirror SetRefreshTokenCookie's Path.
        Response.Cookies.Delete(RefreshTokenCookieName, BuildRefreshTokenCookieOptions());
    }

    private static CookieOptions BuildRefreshTokenCookieOptions(DateTimeOffset? expiresAt = null) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expiresAt
    };
}
