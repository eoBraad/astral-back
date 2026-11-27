using System.Security.Claims;
using Astral.Application.Common;
using Astral.Application.DTOs;
using Astral.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Astral.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(
    IAuthService authService,
    IConfiguration configuration) : ControllerBase
{
    private const string AccessTokenCookieName = "access_token";
    private const string RefreshTokenCookieName = "refresh_token";

    public record AuthCookieResponse(DateTime ExpiresAt, UserResponse User);

    [HttpPost("register")]
    [ProducesResponseType<AuthCookieResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(request, cancellationToken);
        return ToCookieActionResult(result, StatusCodes.Status201Created);
    }

    [HttpPost("login")]
    [ProducesResponseType<AuthCookieResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(request, cancellationToken);
        return ToCookieActionResult(result, StatusCodes.Status200OK);
    }

    [HttpPost("refresh")]
    [ProducesResponseType<AuthCookieResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(RefreshTokenCookieName, out var refreshToken) ||
            string.IsNullOrWhiteSpace(refreshToken))
        {
            return Unauthorized(new { message = "Refresh token not provided." });
        }

        var result = await authService.RefreshTokenAsync(new RefreshTokenRequest(refreshToken), cancellationToken);
        return ToCookieActionResult(result, StatusCodes.Status200OK);
    }

    [HttpPost("revoke")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Revoke(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenRequest? request,
        CancellationToken cancellationToken)
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName] ?? request?.RefreshToken;
        ClearAuthCookies();

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return NotFound(new { message = "Refresh token not found." });
        }

        var revoked = await authService.RevokeRefreshTokenAsync(refreshToken, cancellationToken);
        return revoked
            ? NoContent()
            : NotFound(new { message = "Refresh token not found or already inactive." });
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Me()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email");
        var name = User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("name");

        return Ok(new { id, name, email });
    }

    private IActionResult ToCookieActionResult(AuthResult result, int successStatusCode)
    {
        if (result.IsSuccess && result.Data is not null)
        {
            SetAuthCookies(result.Data);
            var payload = new AuthCookieResponse(result.Data.ExpiresAt, result.Data.User);

            return successStatusCode == StatusCodes.Status201Created
                ? Created(string.Empty, payload)
                : Ok(payload);
        }

        return result.ErrorType switch
        {
            AuthErrorType.Conflict => Conflict(new { message = result.ErrorMessage }),
            AuthErrorType.Unauthorized => Unauthorized(new { message = result.ErrorMessage }),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }

    private void SetAuthCookies(AuthResponse auth)
    {
        var refreshDays = configuration.GetValue<int?>("Jwt:RefreshTokenExpirationDays") ?? 7;

        Response.Cookies.Append(AccessTokenCookieName, auth.AccessToken, BuildCookieOptions(auth.ExpiresAt, "/"));
        Response.Cookies.Append(
            RefreshTokenCookieName,
            auth.RefreshToken,
            BuildCookieOptions(DateTimeOffset.UtcNow.AddDays(refreshDays), "/"));
    }

    private void ClearAuthCookies()
    {
        Response.Cookies.Delete(AccessTokenCookieName, BuildCookieOptions(null, "/"));
        Response.Cookies.Delete(RefreshTokenCookieName, BuildCookieOptions(null, "/"));
    }

    private CookieOptions BuildCookieOptions(DateTimeOffset? expires, string path) => new()
    {
        HttpOnly = true,
        Secure = false,
        SameSite = SameSiteMode.Lax,
        Path = path,
        Expires = expires
    };
}
