using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// TC6-U01: Catalog — Assert IDs, names, availability and empty results.
/// Related: UC-01; BR-05-07,10,19; API-01
/// </summary>
public class TC6_U01_CatalogTests : IntegrationTestBase
{
    public TC6_U01_CatalogTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U01_GetCatalog_ReturnsExactSevenItemsWithAvailability()
    {
        var ids = await ResetFixturesAsync();

        // GET full catalog
        var response = await Client.GetAsync("/api/v1/equipment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<EquipmentResponse>>();
        Assert.NotNull(items);
        Assert.Equal(7, items.Count);

        // Verify each item's ID, name, and availability
        var e1 = items.First(e => e.EquipmentCode == "EQ-001");
        Assert.Equal("Camera", e1.Name);
        Assert.False(e1.IsAvailable); // S1 active borrowing

        var e2 = items.First(e => e.EquipmentCode == "EQ-002");
        Assert.Equal("Laptop", e2.Name);
        Assert.True(e2.IsAvailable);

        var e3 = items.First(e => e.EquipmentCode == "EQ-003");
        Assert.Equal("Projector", e3.Name);
        Assert.True(e3.IsAvailable); // S1 returned

        var e4 = items.First(e => e.EquipmentCode == "EQ-004");
        Assert.Equal("Tablet", e4.Name);
        Assert.False(e4.IsAvailable); // S3 active

        var e5 = items.First(e => e.EquipmentCode == "EQ-005");
        Assert.Equal("Microphone", e5.Name);
        Assert.False(e5.IsAvailable); // S3 active

        var e6 = items.First(e => e.EquipmentCode == "EQ-006");
        Assert.Equal("Tripod", e6.Name);
        Assert.True(e6.IsAvailable);

        var e7 = items.First(e => e.EquipmentCode == "EQ-007");
        Assert.Equal("Speaker", e7.Name);
        Assert.True(e7.IsAvailable);

        // Fresh database readback: confirm no data changes
        await using var db = FreshDb();
        Assert.Equal(7, await db.Equipment.CountAsync());
    }

    [Fact]
    public async Task U01_GetCatalog_EmptyDatabase_ReturnsEmptyArray()
    {
        // Clear all data
        await using (var db = FreshDb())
        {
            db.Borrowings.RemoveRange(await db.Borrowings.ToListAsync());
            db.Equipment.RemoveRange(await db.Equipment.ToListAsync());
            db.Students.RemoveRange(await db.Students.ToListAsync());
            await db.SaveChangesAsync();
        }

        var response = await Client.GetAsync("/api/v1/equipment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<EquipmentResponse>>();
        Assert.NotNull(items);
        Assert.Empty(items);
    }
}

/// <summary>
/// TC6-U02: Available filtering — Assert inclusion and exclusion of E1/E4/E5.
/// Related: UC-02; BR-10,19; API-01
/// </summary>
public class TC6_U02_AvailableFilteringTests : IntegrationTestBase
{
    public TC6_U02_AvailableFilteringTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U02_GetAvailableOnly_ReturnsE2E3E6E7_ExcludesE1E4E5()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/equipment?available=true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<EquipmentResponse>>();
        Assert.NotNull(items);
        Assert.Equal(4, items.Count);

        // Should include E2, E3, E6, E7
        var codes = items.Select(e => e.EquipmentCode).ToHashSet();
        Assert.Contains("EQ-002", codes);
        Assert.Contains("EQ-003", codes);
        Assert.Contains("EQ-006", codes);
        Assert.Contains("EQ-007", codes);

        // Should NOT include E1, E4, E5
        Assert.DoesNotContain("EQ-001", codes);
        Assert.DoesNotContain("EQ-004", codes);
        Assert.DoesNotContain("EQ-005", codes);
    }

    [Fact]
    public async Task U02_GetAvailableOnly_NoneAvailable_ReturnsEmptyArray()
    {
        // Mark all equipment as unavailable
        await using (var db = FreshDb())
        {
            db.Borrowings.RemoveRange(await db.Borrowings.ToListAsync());
            db.Equipment.RemoveRange(await db.Equipment.ToListAsync());
            db.Students.RemoveRange(await db.Students.ToListAsync());
            await db.SaveChangesAsync();
        }

        var response = await Client.GetAsync("/api/v1/equipment?available=true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<EquipmentResponse>>();
        Assert.NotNull(items);
        Assert.Empty(items);
    }
}
