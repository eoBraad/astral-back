using Astral.Application.Common;
using Astral.Application.DTOs;
using Astral.Application.Interfaces;
using Astral.Core.Entities;
using Astral.Core.Interfaces;

namespace Astral.Application.Services;

public class AuthService(
    IUserRepository userRepository,
    IRefreshTokenRepository refreshTokenRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService) : IAuthService
{
    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        if (await userRepository.ExistsByEmailAsync(normalizedEmail, cancellationToken))
        {
            return AuthResult.Conflict("Email already registered.");
        }

        var user = new User
        {
            Name = request.Name.Trim(),
            Email = normalizedEmail
        };
        user.PasswordHash = passwordHasher.Hash(user, request.Password);

        await userRepository.AddAsync(user, cancellationToken);
        var response = await IssueTokensAsync(user, cancellationToken);

        return AuthResult.Success(response);
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var user = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user is null)
        {
            return AuthResult.Unauthorized("Invalid credentials.");
        }

        if (!passwordHasher.Verify(user, user.PasswordHash, request.Password, out var needsRehash))
        {
            return AuthResult.Unauthorized("Invalid credentials.");
        }

        if (needsRehash)
        {
            user.PasswordHash = passwordHasher.Hash(user, request.Password);
        }

        var response = await IssueTokensAsync(user, cancellationToken);
        return AuthResult.Success(response);
    }

    public async Task<AuthResult> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var existingToken = await refreshTokenRepository.GetByTokenAsync(request.RefreshToken, cancellationToken);
        if (existingToken is null || !existingToken.IsActive)
        {
            return AuthResult.Unauthorized("Invalid or expired refresh token.");
        }

        var user = existingToken.User ?? await userRepository.GetByIdAsync(existingToken.UserId, cancellationToken);
        if (user is null)
        {
            return AuthResult.Unauthorized("Invalid or expired refresh token.");
        }

        var (accessToken, expiresAt, newRefreshToken) = CreateTokenPair(user);

        existingToken.RevokedAt = DateTime.UtcNow;
        existingToken.ReplacedByToken = newRefreshToken.Token;

        await refreshTokenRepository.AddAsync(newRefreshToken, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var response = new AuthResponse(
            accessToken,
            newRefreshToken.Token,
            expiresAt,
            new UserResponse(user.Id, user.Name, user.Email));

        return AuthResult.Success(response);
    }

    public async Task<bool> RevokeRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var existingToken = await refreshTokenRepository.GetByTokenAsync(refreshToken, cancellationToken);
        if (existingToken is null || !existingToken.IsActive)
        {
            return false;
        }

        existingToken.RevokedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<AuthResponse> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var (accessToken, expiresAt, refreshToken) = CreateTokenPair(user);

        await refreshTokenRepository.AddAsync(refreshToken, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(
            accessToken,
            refreshToken.Token,
            expiresAt,
            new UserResponse(user.Id, user.Name, user.Email));
    }

    private (string AccessToken, DateTime ExpiresAt, RefreshToken RefreshToken) CreateTokenPair(User user)
    {
        var (accessToken, expiresAt) = jwtTokenService.GenerateAccessToken(user);
        var refreshToken = new RefreshToken
        {
            Token = jwtTokenService.GenerateRefreshToken(),
            UserId = user.Id,
            ExpiresAt = jwtTokenService.GetRefreshTokenExpiration()
        };

        return (accessToken, expiresAt, refreshToken);
    }
}
