# Astral Backend (.NET 10 + Clean Architecture + EF Core + Scalar)

## Arquitetura Limpa

- **Astral.Core**: Entidades de domínio (`User`, `RefreshToken`) e interfaces de repositório/UnitOfWork. Sem dependências externas.
- **Astral.Application**: DTOs, contratos de serviços (`IAuthService`, `IJwtTokenService`, `IPasswordHasher`) e casos de uso (`AuthService` com rotação de refresh token). Depende apenas de `Astral.Core`.
- **Astral.Infrastructure**: `AppDbContext`, configurações EF Core, repositórios, `PasswordHasherService`, `JwtTokenService` e `AddInfrastructure`. Não possui referência nem conhecimento das migrations (que ficam em `../Astral-migrations`).
- **Astral.Api**: Controllers (`AuthController`), configuração JWT, OpenAPI + **Scalar** (`/scalar/v1` em Development).
- **Astral.Tests**: Testes unitários (`xUnit`) da camada de aplicação.

## Endpoints

- `POST /api/auth/register` — `{ "name": "...", "email": "...", "password": "..." }`
- `POST /api/auth/login` — `{ "email": "...", "password": "..." }`
- `POST /api/auth/refresh` — `{ "refreshToken": "..." }` (rotaciona o refresh token)
- `POST /api/auth/revoke` — `{ "refreshToken": "..." }`
- `GET /api/auth/me` — requer `Authorization: Bearer <accessToken>`
- `GET /scalar/v1` — documentação interativa OpenAPI com Scalar (em Development)
