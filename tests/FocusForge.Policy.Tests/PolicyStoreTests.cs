using FocusForge.Contracts;
using FocusForge.Service.Data;
using FocusForge.Service.Policy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FocusForge.Policy.Tests;

public sealed class PolicyStoreTests
{
    [Fact]
    public void BlocklistParser_AcceptsDomainsAndHostsFormat()
    {
        var result = BlocklistParser.ParseDomains(
            "example.com\n0.0.0.0 social.example # comment\n127.0.0.1 localhost\nEXAMPLE.com", 100);

        Assert.Equal(["example.com", "social.example"], result);
    }

    [Fact]
    public async Task LockedSession_RejectsPolicyMutation()
    {
        await using var fixture = await StoreFixture.CreateAsync();
        await fixture.AddSessionAsync(locked: true, focusMinutes: 0, breakMinutes: 0, elapsedMinutes: 0);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Store.UpsertWebsiteRuleAsync(
                WebsiteRuleKind.Domain, "example.com", RuleAction.Block, null, CancellationToken.None));

        Assert.Contains("Locked Mode", error.Message);
    }

    [Fact]
    public async Task PomodoroBreak_DisablesEnforcementUntilFocusResumes()
    {
        await using var fixture = await StoreFixture.CreateAsync();
        await fixture.AddSessionAsync(locked: false, focusMinutes: 1, breakMinutes: 5, elapsedMinutes: 2);

        var policy = await fixture.Store.LoadAsync(DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.False(policy.SessionActive);
    }

    private sealed class StoreFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<FocusForgeDbContext> _options;
        public PolicyStore Store { get; }

        private StoreFixture(SqliteConnection connection, DbContextOptions<FocusForgeDbContext> options)
        {
            _connection = connection;
            _options = options;
            Store = new PolicyStore(new TestContextFactory(options));
        }

        public static async Task<StoreFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<FocusForgeDbContext>()
                .UseSqlite(connection)
                .Options;
            await using var context = new FocusForgeDbContext(options);
            await context.Database.EnsureCreatedAsync();
            return new(connection, options);
        }

        public async Task AddSessionAsync(
            bool locked, int focusMinutes, int breakMinutes, int elapsedMinutes)
        {
            var now = DateTimeOffset.UtcNow;
            await using var context = new FocusForgeDbContext(_options);
            context.FocusSessions.Add(new FocusSessionEntity
            {
                Id = Guid.NewGuid(), Name = "Test", Locked = locked,
                StartsAtUtcTicks = now.AddMinutes(-elapsedMinutes).UtcTicks,
                EndsAtUtcTicks = now.AddHours(1).UtcTicks,
                FocusMinutes = focusMinutes, BreakMinutes = breakMinutes,
                UpdatedAtUtcTicks = now.UtcTicks
            });
            await context.SaveChangesAsync();
        }

        public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<FocusForgeDbContext> options)
        : IDbContextFactory<FocusForgeDbContext>
    {
        public FocusForgeDbContext CreateDbContext() => new(options);
    }
}
