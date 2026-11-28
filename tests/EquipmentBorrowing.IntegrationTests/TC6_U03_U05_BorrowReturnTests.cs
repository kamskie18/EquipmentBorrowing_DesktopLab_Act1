using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// TC6-U03: Single borrowing — Assert ID, date, Location, active record and persisted item.
/// Related: UC-03; BR-08-11,14-16,19; API-10,13
/// </summary>
public class TC6_U03_SingleBorrowingTests : IntegrationTestBase
{
    public TC6_U03_SingleBorrowingTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U03_PostBorrowS4E2_Returns201WithLocation_FreshDbConfirmsActiveRecord()
    {
        var ids = await ResetFixturesAsync();

        // POST S4/E2 due D+2
        var request = new SingleBorrowRequest(ids.S4, ids.E2, Lab6Fixtures.FutureDate(2));
        var response = await Client.PostAsJsonAsync("/api/v1/borrowings", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Verify Location header
        var location = response.Headers.Location?.ToString();
        Assert.NotNull(location);
        Assert.Contains("/api/v1/borrowings/", location);

        // Parse response body
        var borrowing = await response.Content.ReadFromJsonAsync<BorrowingResponse>();
        Assert.NotNull(borrowing);
        Assert.True(borrowing.Id > 0);
        Assert.Equal(ids.S4, borrowing.StudentId);
        Assert.Equal(ids.E2, borrowing.EquipmentId);
        Assert.Equal("Active", borrowing.Status);
        Assert.Equal(Lab6Fixtures.FutureDate(2), borrowing.ExpectedReturnDate);

        // GET the borrowing via Location
        var getResponse = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<BorrowingResponse>();
        Assert.NotNull(fetched);
        Assert.Equal(borrowing.Id, fetched.Id);
        Assert.Equal("Active", fetched.Status);

        // Fresh database readback: confirm S4/E2 record and E2 unavailable
        await using var db = FreshDb();
        var dbBorrowing = await db.Borrowings.FirstOrDefaultAsync(b => b.Id == borrowing.Id);
        Assert.NotNull(dbBorrowing);
        Assert.Equal(ids.S4, dbBorrowing.StudentId);
        Assert.Equal(ids.E2, dbBorrowing.EquipmentId);

        var dbEquipment = await db.Equipment.FirstOrDefaultAsync(e => e.Id == ids.E2);
        Assert.NotNull(dbEquipment);
        Assert.False(dbEquipment.IsAvailable); // E2 should now be unavailable
    }
}

/// <summary>
/// TC6-U04: Active borrowings — Assert exact IDs and related records; exclude returned E3.
/// Related: UC-04; BR-14,19; API-14
/// </summary>
public class TC6_U04_ActiveBorrowingsTests : IntegrationTestBase
{
    public TC6_U04_ActiveBorrowingsTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U04_GetActiveBorrowings_ReturnsE1E4E5_ExcludesReturnedE3()
    {
        var ids = await ResetFixturesAsync();

        var response = await Client.GetAsync("/api/v1/borrowings?status=Active");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var borrowings = await response.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(borrowings);
        Assert.Equal(3, borrowings.Count);

        // E1 active (S1)
        var b1 = borrowings.First(b => b.EquipmentId == ids.E1);
        Assert.Equal(ids.S1, b1.StudentId);
        Assert.Equal("Active", b1.Status);

        // E4 active (S3)
        var b4 = borrowings.First(b => b.EquipmentId == ids.E4);
        Assert.Equal(ids.S3, b4.StudentId);
        Assert.Equal("Active", b4.Status);

        // E5 active (S3)
        var b5 = borrowings.First(b => b.EquipmentId == ids.E5);
        Assert.Equal(ids.S3, b5.StudentId);
        Assert.Equal("Active", b5.Status);

        // E3 (returned) should NOT appear
        Assert.DoesNotContain(borrowings, b => b.EquipmentId == ids.E3);

        // Fresh DB: no changes from read-only GET
        await using var db = FreshDb();
        Assert.Equal(4, await db.Borrowings.CountAsync()); // 4 total borrowings unchanged
    }
}

/// <summary>
/// TC6-U05: Return and history — Assert transition, date, original identity and repeat unchanged.
/// Related: UC-05; BR-10,13-14,19; API-12,13
/// </summary>
public class TC6_U05_ReturnAndHistoryTests : IntegrationTestBase
{
    public TC6_U05_ReturnAndHistoryTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U05_ReturnS1E1_TransitionsToReturned_RepeatReturns409()
    {
        var ids = await ResetFixturesAsync();

        // Return S1/E1
        var returnResponse = await Client.PostAsync($"/api/v1/borrowings/{ids.B_S1_E1}/return", null);
        Assert.Equal(HttpStatusCode.OK, returnResponse.StatusCode);

        var returned = await returnResponse.Content.ReadFromJsonAsync<BorrowingResponse>();
        Assert.NotNull(returned);
        Assert.Equal("Returned", returned.Status);
        Assert.NotNull(returned.ReturnedDate);
        Assert.Equal(ids.S1, returned.StudentId);
        Assert.Equal(ids.E1, returned.EquipmentId);

        // GET the borrowing: confirms transition persisted
        var getResponse = await Client.GetAsync($"/api/v1/borrowings/{ids.B_S1_E1}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<BorrowingResponse>();
        Assert.Equal("Returned", fetched!.Status);
        Assert.Equal(returned.Id, fetched.Id); // Same record, identity preserved

        // Attempt return again: should get 409
        var repeatResponse = await Client.PostAsync($"/api/v1/borrowings/{ids.B_S1_E1}/return", null);
        Assert.Equal(HttpStatusCode.Conflict, repeatResponse.StatusCode);

        // Fresh database readback: same record retained, E1 now available
        await using var db = FreshDb();
        var dbBorrowing = await db.Borrowings.FirstOrDefaultAsync(b => b.Id == ids.B_S1_E1);
        Assert.NotNull(dbBorrowing);
        Assert.Equal(EquipmentBorrowing.Domain.BorrowingStatus.Returned, dbBorrowing.Status);

        var dbEquipment = await db.Equipment.FirstOrDefaultAsync(e => e.Id == ids.E1);
        Assert.NotNull(dbEquipment);
        Assert.True(dbEquipment.IsAvailable); // E1 now available after return
    }
}
