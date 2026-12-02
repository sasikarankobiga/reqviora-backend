using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Repositories;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class UserRegistrationPersistenceTests
{
    [NativeRegistrationDatabaseFact]
    public async Task A_stale_registration_lookup_creates_only_one_account()
    {
        foreach (var provider in NativeRegistrationDatabaseFactAttribute.Providers())
        {
            await using var database = await PersistenceDatabase.CreateAsync(provider);
            await using var first = database.Open();
            await using var second = database.Open();
            var firstUsers = new UserRepository(first);
            var secondUsers = new UserRepository(second);
            var winner = Candidate("member@example.test");
            var duplicate = Candidate("MEMBER@example.test");

            Assert.Null(await firstUsers.GetByEmailAsync(winner.NormalizedEmail));
            Assert.Null(await secondUsers.GetByEmailAsync(duplicate.NormalizedEmail));
            Assert.True(await firstUsers.TryCreateAsync(winner));
            Assert.False(await secondUsers.TryCreateAsync(duplicate));

            Assert.Equal(EntityState.Detached, second.Entry(duplicate).State);
            Assert.Equal(winner.Id, (await second.Users.AsNoTracking().SingleAsync()).Id);
        }
    }

    private static User Candidate(string email) => new()
    {
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        DisplayName = "Synthetic member",
        PasswordHash = "fixture"
    };
}

public sealed class NativeRegistrationDatabaseFactAttribute : FactAttribute
{
    public NativeRegistrationDatabaseFactAttribute()
    {
        if (!Providers().Any())
            Skip = "Registration conflicts require a configured disposable native database.";
    }

    internal static IEnumerable<string> Providers() =>
        PersistenceDatabase.Providers().Select(row => (string)row[0]).Where(name => name != "sqlite");
}
