using Astral.Application.Interfaces;
using Astral.Core.Entities;
using Microsoft.AspNetCore.Identity;

namespace Astral.Infrastructure.Services;

public class PasswordHasherService : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(User user, string password) =>
        _hasher.HashPassword(user, password);

    public bool Verify(User user, string passwordHash, string providedPassword, out bool needsRehash)
    {
        var result = _hasher.VerifyHashedPassword(user, passwordHash, providedPassword);
        needsRehash = result == PasswordVerificationResult.SuccessRehashNeeded;
        return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
    }
}
