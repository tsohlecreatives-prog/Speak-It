using EnglishSchool.Modules.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(EnglishSchool.IntegrationTests.Infrastructure.ApiFactory))]

namespace EnglishSchool.IntegrationTests.Infrastructure;

/// <summary>
/// One real PostgreSQL 17 container and one API host for the whole test run. Tests that need a changed host
/// (for example a replaced service) use <c>WithWebHostBuilder</c>, which shares the same database.
/// Email is captured instead of sent; the auth rate limit is raised so tests don't trip it (one test checks it).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17-alpine").Build();
    private Respawner? _respawner;

    public string ConnectionString => _database.GetConnectionString();

    public CapturingEmailSender Emails { get; } = new();

    public async ValueTask InitializeAsync() => await _database.StartAsync();

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    /// <summary>
    /// Deletes all rows written by tests, keeping seed data (countries, roles) and migration history.
    /// Test classes run one at a time (see xunit.runner.json), so this never races another class.
    /// </summary>
    public async Task ResetDatabaseAsync()
    {
        _ = Services; // make sure the host has started and migrations are applied

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["identity", "catalogue", "media", "enrolment", "learning"],
            TablesToIgnore = ["country_rules", "roles", "tracks", "__ef_migrations_history"],
        });
        await _respawner.ResetAsync(connection);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", ConnectionString);
        builder.UseSetting("Hangfire:ServerEnabled", "false");
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("RateLimiting:AuthPermitLimit", "10000");
        builder.UseSetting("Email:AppBaseUrl", "http://app.test");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
        });
    }
}
