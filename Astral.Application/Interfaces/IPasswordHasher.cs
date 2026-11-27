using Astral.Core.Entities;

namespace Astral.Application.Interfaces;

public interface IPasswordHasher
{
    string Hash(User user, string password);
    bool Verify(User user, string passwordHash, string providedPassword, out bool needsRehash);
}
