using Microsoft.AspNetCore.Identity;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Features.Authentication.DTOs;
using Reqviora.Application.Features.Authentication.Interfaces;
using Reqviora.Application.Features.Authentication.Services;
using Reqviora.Domain.Entities;
using Xunit;

namespace Reqviora.Application.Tests.Authentication;

public sealed class AuthServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Register_hashes_password_without_issuing_session()
    {
        var fixture = new Fixture();

        var result = await fixture.Service.RegisterAsync(
            new RegisterRequestDto(" Person@Example.com ", "StrongPassword123!", "Test Person"));

        Assert.True(result.Succeeded);
        var user = Assert.Single(fixture.Repository.Users);
        Assert.Equal("PERSON@EXAMPLE.COM", user.NormalizedEmail);
        Assert.NotEqual("StrongPassword123!", user.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            fixture.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash, "StrongPassword123!"));
        Assert.Empty(fixture.Repository.RefreshTokens);
        Assert.False(result.Value!.EmailVerified);
        Assert.Equal(1, fixture.Repository.CreateCount);
    }

    [Fact]
    public async Task Register_returns_duplicate_result_if_another_request_creates_the_account_first()
    {
        var fixture = new Fixture();
        fixture.Repository.RejectCreate = true;

        var result = await fixture.Service.RegisterAsync(
            new RegisterRequestDto("person@example.test", "StrongPassword123!", "Test Person"));

        Assert.False(result.Succeeded);
        Assert.Equal("Email is already registered.", result.Error);
        Assert.Equal(1, fixture.Repository.CreateCount);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_generic_failure_without_session()
    {
        var fixture = new Fixture();
        var user = fixture.AddUser("person@example.com", "CorrectPassword123!");

        var result = await fixture.Service.LoginAsync(
            new LoginRequestDto(user.Email, "WrongPassword123!"));

        Assert.False(result.Succeeded);
        Assert.Equal("Invalid email or password.", result.Error);
        Assert.Empty(fixture.Repository.RefreshTokens);
        Assert.Equal(0, fixture.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Unverified_user_cannot_login_or_refresh()
    {
        var fixture = new Fixture();
        var user = fixture.AddUser("person@example.com", "CorrectPassword123!");
        user.EmailVerified = false;
        var login = await fixture.Service.LoginAsync(new LoginRequestDto(user.Email, "CorrectPassword123!"));
        Assert.False(login.Succeeded);
        Assert.Equal("Email verification required.", login.Error);
        Assert.Empty(fixture.Repository.RefreshTokens);
        fixture.Repository.RefreshTokens.Add(new RefreshToken { UserId = user.Id, User = user,
            TokenHash = "HASH-old-refresh", ExpiresAt = Now.AddDays(1) });
        Assert.False((await fixture.Service.RefreshAsync(new RefreshTokenRequestDto("old-refresh"))).Succeeded);
        Assert.Single(fixture.Repository.RefreshTokens);
    }

    [Fact]
    public async Task Refresh_rotates_token_and_revokes_previous_token()
    {
        var fixture = new Fixture();
        var user = fixture.AddUser("person@example.com", "CorrectPassword123!");
        var previousToken = new RefreshToken
        {
            UserId = user.Id,
            User = user,
            TokenHash = "HASH-old-refresh",
            ExpiresAt = Now.AddDays(1)
        };
        fixture.Repository.RefreshTokens.Add(previousToken);

        var result = await fixture.Service.RefreshAsync(new RefreshTokenRequestDto("old-refresh"));

        Assert.True(result.Succeeded);
        Assert.Equal(Now, previousToken.RevokedAt);
        Assert.Equal("HASH-refresh-1", previousToken.ReplacedByTokenHash);
        Assert.Equal(2, fixture.Repository.RefreshTokens.Count);
        Assert.Equal("refresh-1", result.Value!.RefreshToken);
        Assert.Equal(1, fixture.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Replayed_rotated_token_revokes_only_its_successor_session()
    {
        var fixture = new Fixture();
        var user = fixture.AddUser("person@example.com", "CorrectPassword123!");
        var original = new RefreshToken { UserId = user.Id, User = user, TokenHash = "HASH-original",
            ExpiresAt = Now.AddDays(1), RevokedAt = Now, ReplacedByTokenHash = "HASH-middle" };
        var middle = new RefreshToken { UserId = user.Id, User = user, TokenHash = "HASH-middle",
            ExpiresAt = Now.AddDays(1), RevokedAt = Now, ReplacedByTokenHash = "HASH-current" };
        var current = new RefreshToken { UserId = user.Id, User = user, TokenHash = "HASH-current",
            ExpiresAt = Now.AddDays(1) };
        var independent = new RefreshToken { UserId = user.Id, User = user, TokenHash = "HASH-independent",
            ExpiresAt = Now.AddDays(1) };
        fixture.Repository.RefreshTokens.AddRange([original, middle, current, independent]);
        Assert.False((await fixture.Service.RefreshAsync(new RefreshTokenRequestDto("original"))).Succeeded);
        Assert.Equal(Now, current.RevokedAt);
        Assert.Null(independent.RevokedAt);
        Assert.False((await fixture.Service.RefreshAsync(new RefreshTokenRequestDto("current"))).Succeeded);
        Assert.Equal(0, fixture.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Replay_never_revokes_a_different_users_session()
    {
        var fixture = new Fixture();
        var owner = fixture.AddUser("owner@example.com", "CorrectPassword123!");
        var other = fixture.AddUser("other@example.com", "CorrectPassword123!");
        var original = new RefreshToken { UserId = owner.Id, User = owner, TokenHash = "HASH-original",
            ExpiresAt = Now.AddDays(1), RevokedAt = Now, ReplacedByTokenHash = "HASH-other" };
        var foreign = new RefreshToken { UserId = other.Id, User = other, TokenHash = "HASH-other",
            ExpiresAt = Now.AddDays(1) };
        fixture.Repository.RefreshTokens.AddRange([original, foreign]);
        Assert.False((await fixture.Service.RefreshAsync(new RefreshTokenRequestDto("original"))).Succeeded);
        Assert.Null(foreign.RevokedAt);
        Assert.Equal(0, fixture.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Logout_revokes_active_token_and_is_idempotent()
    {
        var fixture = new Fixture();
        var user = fixture.AddUser("person@example.com", "CorrectPassword123!");
        var refreshToken = new RefreshToken
        {
            UserId = user.Id,
            User = user,
            TokenHash = "HASH-active-refresh",
            ExpiresAt = Now.AddDays(1)
        };
        fixture.Repository.RefreshTokens.Add(refreshToken);

        var first = await fixture.Service.LogoutAsync(new RefreshTokenRequestDto("active-refresh"));
        var second = await fixture.Service.LogoutAsync(new RefreshTokenRequestDto("active-refresh"));

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        Assert.Equal(Now, refreshToken.RevokedAt);
        Assert.Equal(0, fixture.UnitOfWork.SaveCount);
    }

    private sealed class Fixture
    {
        public FakeUserRepository Repository { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public PasswordHasher<User> PasswordHasher { get; } = new();
        public AuthService Service { get; }

        public Fixture()
        {
            Service = new AuthService(
                Repository,
                new FakeTokenService(),
                PasswordHasher,
                new FakeLoginSecurity(),
                UnitOfWork,
                new FixedTimeProvider(Now));
        }

        public User AddUser(string email, string password)
        {
            var user = new User
            {
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                DisplayName = "Test Person",
                EmailVerified = true
            };
            user.PasswordHash = PasswordHasher.HashPassword(user, password);
            Repository.Users.Add(user);
            return user;
        }
    }

    private sealed class FakeLoginSecurity : ILoginSecurityService
    {
        public Task<bool> RequiresOtpAsync(User user, string ipAddress, string deviceId,
            CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> VerifyLoginOtpAsync(User user, string ipAddress, string deviceId, string? code,
            CancellationToken cancellationToken) => Task.FromResult(false);
        public bool ValidateOtp(User user, string code) => false;
        public Task<bool> IsAdminAsync(User user, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task RecordAsync(User? user, string normalizedEmail, string ipAddress, string deviceId, bool succeeded,
            bool otpRequired, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        public List<User> Users { get; } = [];
        public List<RefreshToken> RefreshTokens { get; } = [];
        public bool RejectCreate { get; set; }
        public int CreateCount { get; private set; }

        public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.SingleOrDefault(user => user.NormalizedEmail == email));

        public Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.SingleOrDefault(user => user.Id == userId));

        public Task<RefreshToken?> GetRefreshTokenByHashAsync(
            string tokenHash,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(RefreshTokens.SingleOrDefault(token => token.TokenHash == tokenHash));

        public Task RevokeRefreshSessionAsync(Guid userId, string tokenHash, DateTimeOffset now,
            CancellationToken cancellationToken = default)
        {
            string? current = tokenHash;
            while (current is not null)
            {
                var token = RefreshTokens.SingleOrDefault(item => item.UserId == userId && item.TokenHash == current);
                if (token is null) break;
                token.RevokedAt ??= now;
                current = token.ReplacedByTokenHash;
            }
            return Task.CompletedTask;
        }

        public Task<bool> TryCreateAsync(User user, CancellationToken cancellationToken = default)
        {
            CreateCount++;
            if (RejectCreate)
                return Task.FromResult(false);
            Users.Add(user);
            return Task.FromResult(true);
        }

        public Task AddRefreshTokenAsync(
            RefreshToken refreshToken,
            CancellationToken cancellationToken = default)
        {
            RefreshTokens.Add(refreshToken);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }
    }

    private sealed class FakeTokenService : ITokenService
    {
        private int _refreshTokenCount;

        public AccessTokenResult CreateAccessToken(User user) =>
            new("access-token", Now.AddMinutes(15));

        public RefreshTokenResult CreateRefreshToken()
        {
            var token = $"refresh-{++_refreshTokenCount}";
            return new RefreshTokenResult(token, HashRefreshToken(token), Now.AddDays(7));
        }

        public string HashRefreshToken(string token) => $"HASH-{token}";
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
