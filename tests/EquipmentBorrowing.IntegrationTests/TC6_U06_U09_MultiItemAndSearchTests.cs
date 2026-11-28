using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// TC6-U06: Atomic multi-item success — Assert both record IDs, references and item states.
/// Related: UC-06; BR-08-12,14-16,19; API-11
/// </summary>
public class TC6_U06_AtomicMultiItemTests : IntegrationTestBase
{
    public TC6_U06_AtomicMultiItemTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U06_CheckoutS4_E2E6_Creates2BorrowingsAndBothUnavailable()
    {
        var ids = await ResetFixturesAsync();

        // POST S4 checkout E2/E6 due D+2
        var request = new CheckoutRequest(ids.S4, new List<int> { ids.E2, ids.E6 }, Lab6Fixtures.FutureDate(2));
        var response = await Client.PostAsJsonAsync("/api/v1/checkout-requests", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var checkout = await response.Content.ReadFromJsonAsync<CheckoutResponse>();
        Assert.NotNull(checkout);
        Assert.Equal(2, checkout.Borrowings.Count);

        // Both must reference S4 and the correct equipment
        var eqIds = checkout.Borrowings.Select(b => b.EquipmentId).ToHashSet();
        Assert.Contains(ids.E2, eqIds);
        Assert.Contains(ids.E6, eqIds);

        foreach (var b in checkout.Borrowings)
        {
            Assert.Equal(ids.S4, b.StudentId);
            Assert.Equal("Active", b.Status);
            Assert.True(b.Id > 0);
        }

        // Fresh DB inspection: two active records, both items unavailable
        await using var db = FreshDb();

        var dbE2 = await db.Equipment.FirstAsync(e => e.Id == ids.E2);
        Assert.False(dbE2.IsAvailable);

        var dbE6 = await db.Equipment.FirstAsync(e => e.Id == ids.E6);
        Assert.False(dbE6.IsAvailable);

        var s4Active = await db.Borrowings
            .Where(b => b.StudentId == ids.S4 && b.Status == EquipmentBorrowing.Domain.BorrowingStatus.Active)
            .CountAsync();
        Assert.Equal(2, s4Active);
    }
}

/// <summary>
/// TC6-U07: Student history — Assert associations, dates, status and empty/missing.
/// Related: UC-07; BR-14,19; API-03,15
/// </summary>
public class TC6_U07_StudentHistoryTests : IntegrationTestBase
{
    public TC6_U07_StudentHistoryTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U07_GetS1History_ShowsActiveE1AndReturnedE3()
    {
        var ids = await ResetFixturesAsync();

        // GET S1 borrowing history
        var response = await Client.GetAsync($"/api/v1/students/{ids.S1}/borrowings");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var history = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(history);
        Assert.Equal(2, history.Count);

        // E1 active borrowing
        var e1Record = history.First(b => b.EquipmentId == ids.E1);
        Assert.Equal("Active", e1Record.Status);
        Assert.Equal(ids.S1, e1Record.StudentId);

        // E3 returned borrowing
        var e3Record = history.First(b => b.EquipmentId == ids.E3);
        Assert.Equal("Returned", e3Record.Status);
        Assert.NotNull(e3Record.ReturnedDate);
    }

    [Fact]
    public async Task U07_GetS4History_ReturnsEmptyArray()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync($"/api/v1/students/{ids.S4}/borrowings");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var history = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(history);
        Assert.Empty(history);
    }

    [Fact]
    public async Task U07_GetMissingStudentHistory_Returns404()
    {
        await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/students/99999/borrowings");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

/// <summary>
/// TC6-U08: Equipment history — Assert correct student/item relationships and empty/missing.
/// Related: UC-08; BR-14,19; API-07,16
/// </summary>
public class TC6_U08_EquipmentHistoryTests : IntegrationTestBase
{
    public TC6_U08_EquipmentHistoryTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U08_GetE1History_ShowsActiveS1()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync($"/api/v1/equipment/{ids.E1}/borrowings");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var history = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(history);
        Assert.Single(history);
        Assert.Equal(ids.S1, history[0].StudentId);
        Assert.Equal("Active", history[0].Status);
    }

    [Fact]
    public async Task U08_GetE3History_ShowsReturnedS1()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync($"/api/v1/equipment/{ids.E3}/borrowings");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var history = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(history);
        Assert.Single(history);
        Assert.Equal(ids.S1, history[0].StudentId);
        Assert.Equal("Returned", history[0].Status);
    }

    [Fact]
    public async Task U08_GetE2History_ReturnsEmptyArray()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync($"/api/v1/equipment/{ids.E2}/borrowings");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var history = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(history);
        Assert.Empty(history);
    }

    [Fact]
    public async Task U08_GetMissingEquipmentHistory_Returns404()
    {
        await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/equipment/99999/borrowings");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

/// <summary>
/// TC6-U09: Search and ordering — Assert case-insensitive partial matches, filters,
/// combined criteria and deterministic ordering.
/// Related: UC-09; BR-17,19; API-14
/// </summary>
public class TC6_U09_SearchAndOrderingTests : IntegrationTestBase
{
    public TC6_U09_SearchAndOrderingTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U09_SearchByPartialStudentName_CaseInsensitive()
    {
        var ids = await ResetFixturesAsync();

        // Search "ada" (lowercase) should find S1's borrowings
        var response = await Client.GetAsync("/api/v1/borrowings?search=ada");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var results = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(results);
        Assert.True(results.Count >= 1);
        Assert.All(results, b => Assert.Equal(ids.S1, b.StudentId));
    }

    [Fact]
    public async Task U09_FilterByActiveStatus()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/borrowings?status=Active");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var results = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(results);
        Assert.Equal(3, results.Count);
        Assert.All(results, b => Assert.Equal("Active", b.Status));
    }

    [Fact]
    public async Task U09_FilterByReturnedStatus()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/borrowings?status=Returned");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var results = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(results);
        Assert.Single(results);
        Assert.Equal("Returned", results[0].Status);
        Assert.Equal(ids.E3, results[0].EquipmentId);
    }

    [Fact]
    public async Task U09_SortByExpectedReturnDate_Descending()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/borrowings?sort=expectedReturnDate&direction=desc");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var results = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(results);
        Assert.Equal(4, results.Count);

        // Verify descending order: dates should be non-increasing
        for (int i = 1; i < results.Count; i++)
        {
            Assert.True(
                string.Compare(results[i - 1].ExpectedReturnDate, results[i].ExpectedReturnDate, StringComparison.Ordinal) >= 0,
                $"Expected {results[i - 1].ExpectedReturnDate} >= {results[i].ExpectedReturnDate}");
        }
    }

    [Fact]
    public async Task U09_SearchNoMatch_ReturnsEmptyArray()
    {
        await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/borrowings?search=NONEXISTENT_TERM_XYZ");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var results = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(results);
        Assert.Empty(results);
    }

    [Fact]
    public async Task U09_CombinedSearchAndStatusFilter()
    {
        var ids = await ResetFixturesAsync();

        // Search for "Cara" with Active status
        var response = await Client.GetAsync("/api/v1/borrowings?search=Cara&status=Active");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var results = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(results);
        Assert.Equal(2, results.Count);
        Assert.All(results, b =>
        {
            Assert.Equal(ids.S3, b.StudentId);
            Assert.Equal("Active", b.Status);
        });
    }
}
