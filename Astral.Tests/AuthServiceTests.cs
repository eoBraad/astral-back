using Astral.Application.Common;
using Astral.Application.DTOs;
using Astral.Application.Interfaces;
using Astral.Application.Services;
using Astral.Core.Entities;
using Astral.Core.Interfaces;

namespace Astral.Tests;

public class AuthServiceTests
{
    private readonly InMemoryUserRepository _userRepository = new();
    private readonly InMemoryRefreshTokenRepository _refreshTokenRepository = new();
    private readonly InMemoryUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _passwordHasher = new();
    private readonly FakeJwtTokenService _jwtTokenService = new();
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _sut = new AuthService(
            _userRepository,
            _refreshTokenRepository,
            _unitOfWork,
            _passwordHasher,
            _jwtTokenService);
    }

    [Fact]
    public async Task RegisterAsync_WhenEmailIsNew_CreatesUserAndReturnsTokens()
    {
        var request = new RegisterRequest("Alice", "Alice@Example.com", "Secret123!");

        var result = await _sut.RegisterAsync(request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal("alice@example.com", result.Data.User.Email);
        Assert.Equal("Alice", result.Data.User.Name);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.Data.RefreshToken));
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RegisterAsync_WhenEmailAlreadyExists_ReturnsConflict()
    {
        await _sut.RegisterAsync(new RegisterRequest("Alice", "alice@example.com", "Secret123!"));

        var result = await _sut.RegisterAsync(new RegisterRequest("Alice 2", "ALICE@example.com", "Secret123!"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AuthErrorType.Conflict, result.ErrorType);
    }

    [Fact]
    public async Task LoginAsync_WhenCredentialsAreValid_ReturnsTokens()
    {
        await _sut.RegisterAsync(new RegisterRequest("Bob", "bob@example.com", "Password123!"));

        var result = await _sut.LoginAsync(new LoginRequest("bob@example.com", "Password123!"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal("bob@example.com", result.Data.User.Email);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.RefreshToken));
    }

    [Fact]
    public async Task LoginAsync_WhenPasswordIsInvalid_ReturnsUnauthorized()
    {
        await _sut.RegisterAsync(new RegisterRequest("Bob", "bob@example.com", "Password123!"));

        var result = await _sut.LoginAsync(new LoginRequest("bob@example.com", "WrongPassword"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AuthErrorType.Unauthorized, result.ErrorType);
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTokenIsActive_RotatesTokenAndReturnsNewTokens()
    {
        var register = await _sut.RegisterAsync(new RegisterRequest("Carol", "carol@example.com", "Password123!"));
        var firstRefreshToken = register.Data!.RefreshToken;

        var refreshed = await _sut.RefreshTokenAsync(new RefreshTokenRequest(firstRefreshToken));

        Assert.True(refreshed.IsSuccess);
        Assert.NotNull(refreshed.Data);
        Assert.NotEqual(firstRefreshToken, refreshed.Data.RefreshToken);

        var replayAttempt = await _sut.RefreshTokenAsync(new RefreshTokenRequest(firstRefreshToken));
        Assert.False(replayAttempt.IsSuccess);
        Assert.Equal(AuthErrorType.Unauthorized, replayAttempt.ErrorType);
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenTokenIsExpired_ReturnsUnauthorized()
    {
        var user = new User { Name = "Dave", Email = "dave@example.com", PasswordHash = "hashed" };
        await _userRepository.AddAsync(user);
        await _refreshTokenRepository.AddAsync(new RefreshToken
        {
            Token = "expired-token",
            UserId = user.Id,
            User = user,
            ExpiresAt = DateTime.UtcNow.AddMinutes(-5)
        });

        var result = await _sut.RefreshTokenAsync(new RefreshTokenRequest("expired-token"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AuthErrorType.Unauthorized, result.ErrorType);
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_WhenTokenIsActive_RevokesAndReturnsTrue()
    {
        var register = await _sut.RegisterAsync(new RegisterRequest("Eve", "eve@example.com", "Password123!"));
        var refreshToken = register.Data!.RefreshToken;

        var revoked = await _sut.RevokeRefreshTokenAsync(refreshToken);
        var afterRevoke = await _sut.RefreshTokenAsync(new RefreshTokenRequest(refreshToken));

        Assert.True(revoked);
        Assert.False(afterRevoke.IsSuccess);
        Assert.Equal(AuthErrorType.Unauthorized, afterRevoke.ErrorType);
    }

    private sealed class InMemoryUserRepository : IUserRepository
    {
        private readonly List<User> _users = [];

        public Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.Any(u => u.Email == email));

        public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.FirstOrDefault(u => u.Email == email));

        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.FirstOrDefault(u => u.Id == id));

        public Task AddAsync(User user, CancellationToken cancellationToken = default)
        {
            _users.Add(user);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
    {
        private readonly List<RefreshToken> _tokens = [];

        public Task<RefreshToken?> GetByTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult(_tokens.FirstOrDefault(t => t.Token == token));

        public Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default)
        {
            _tokens.Add(refreshToken);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public string Hash(User user, string password) => $"HASH:{password}";

        public bool Verify(User user, string passwordHash, string providedPassword, out bool needsRehash)
        {
            needsRehash = false;
            return passwordHash == $"HASH:{providedPassword}";
        }
    }

    private sealed class FakeJwtTokenService : IJwtTokenService
    {
        private int _counter;

        public (string AccessToken, DateTime ExpiresAt) GenerateAccessToken(User user) =>
            ($"access-{user.Id}-{++_counter}", DateTime.UtcNow.AddMinutes(60));

        public string GenerateRefreshToken() => $"refresh-{++_counter}";

        public DateTime GetRefreshTokenExpiration() => DateTime.UtcNow.AddDays(7);
    }
}
