using System.Net.Http.Json;
using EquipmentBorrowing.Application.Models;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// Base class for Lab 6 integration tests that use the real ASP.NET Core
/// HTTP pipeline and real PostgreSQL database.
/// Each test method resets fixtures independently (no execution-order dependency).
/// </summary>
[Collection("IntegrationTests")]
public abstract class IntegrationTestBase : IAsyncLifetime
{
    protected readonly TestWebApplicationFactory Factory;
    protected readonly HttpClient Client;

    protected IntegrationTestBase(TestWebApplicationFactory factory)
    {
        Factory = factory;
        Client = factory.CreateClient();
    }

    public async Task InitializeAsync()
    {
        await Factory.EnsureDatabaseAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// Resets and re-seeds the deterministic S1-S4 / E1-E7 fixtures.
    /// Call at the start of each test method for isolation.
    /// </summary>
    protected async Task<FixtureIds> ResetFixturesAsync()
    {
        await using var db = Factory.CreateFreshDbContext();
        await Lab6Fixtures.SeedAsync(db);
        return await Lab6Fixtures.GetIdsAsync(db);
    }

    /// <summary>
    /// Creates a fresh independent DbContext for readback verification.
    /// </summary>
    protected EquipmentBorrowingDbContext FreshDb() => Factory.CreateFreshDbContext();

    /// <summary>
    /// Convenience: GET a JSON list of equipment responses.
    /// </summary>
    protected async Task<List<EquipmentResponse>> GetEquipmentAsync(string query = "")
    {
        var response = await Client.GetAsync($"/api/v1/equipment{query}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<EquipmentResponse>>())!;
    }

    /// <summary>
    /// Convenience: GET a JSON list of borrowing responses.
    /// </summary>
    protected async Task<List<BorrowingResponse>> GetBorrowingsAsync(string query = "")
    {
        var response = await Client.GetAsync($"/api/v1/borrowings{query}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>())!;
    }
}

[CollectionDefinition("IntegrationTests")]
public class IntegrationTestCollection : ICollectionFixture<TestWebApplicationFactory>
{
}
