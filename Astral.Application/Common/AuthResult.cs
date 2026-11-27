using Astral.Application.DTOs;

namespace Astral.Application.Common;

public enum AuthErrorType
{
    None,
    Conflict,
    Unauthorized
}

public record AuthResult(
    bool IsSuccess,
    AuthResponse? Data,
    AuthErrorType ErrorType,
    string? ErrorMessage)
{
    public static AuthResult Success(AuthResponse data) =>
        new(true, data, AuthErrorType.None, null);

    public static AuthResult Conflict(string message) =>
        new(false, null, AuthErrorType.Conflict, message);

    public static AuthResult Unauthorized(string message) =>
        new(false, null, AuthErrorType.Unauthorized, message);
}
