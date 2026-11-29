using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using EquipmentBorrowing.Infrastructure.Persistence;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// Custom WebApplicationFactory that redirects the API to an isolated
/// disposable PostgreSQL test database (equipment_borrowing_test).
/// Each test class creates its own scope, seeds deterministic S1-S4 / E1-E7
/// fixtures, and resets between scenarios.
/// </summary>
public class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// Isolated test database connection string — never the production DB.
    /// </summary>
    public const string TestConnectionString =
        "Host=localhost;Port=5432;Database=equipment_borrowing_test;Username=postgres;Password=password";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Set the environment variable so DatabaseConfiguration.GetConnectionString() picks it up
        Environment.SetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN", TestConnectionString);

        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            // Remove the existing DbContext registration
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<EquipmentBorrowingDbContext>));
            if (descriptor != null)
                services.Remove(descriptor);

            // Re-register with the test database
            services.AddDbContext<EquipmentBorrowingDbContext>(options =>
            {
                options.UseNpgsql(TestConnectionString);
            });
        });
    }

    private static bool _dbInitialized;
    private static readonly SemaphoreSlim _initLock = new(1, 1);

    /// <summary>
    /// Ensures the disposable test database is freshly created and migrated
    /// once per test run.
    /// </summary>
    public async Task EnsureDatabaseAsync()
    {
        if (_dbInitialized) return;
        await _initLock.WaitAsync();
        try
        {
            if (_dbInitialized) return;
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
            _dbInitialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <summary>
    /// Creates a fresh independent DbContext for readback verification,
    /// completely separate from any request-scoped context.
    /// </summary>
    public EquipmentBorrowingDbContext CreateFreshDbContext()
    {
        var options = new DbContextOptionsBuilder<EquipmentBorrowingDbContext>()
            .UseNpgsql(TestConnectionString)
            .Options;
        return new EquipmentBorrowingDbContext(options);
    }
}
