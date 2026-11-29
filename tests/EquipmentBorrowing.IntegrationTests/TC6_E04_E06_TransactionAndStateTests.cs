using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Application.Models;
using EquipmentBorrowing.Domain;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// TC6-E04: PostgreSQL rollback — Assert fault reached after write, failure and identical independent fresh state.
/// Related: UC-06; BR-12,15-16,18; API-11
/// </summary>
public class TC6_E04_PostgreSqlRollbackTests : IntegrationTestBase
{
    public TC6_E04_PostgreSqlRollbackTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task E04_SimulatedFailureAfterWrite_ReturnsSafe500_AndRollsBackCleanly()
    {
        var ids = await ResetFixturesAsync();

        // Baseline count
        int baselineBorrowings;
        await using (var dbBefore = FreshDb())
        {
            baselineBorrowings = await dbBefore.Borrowings.CountAsync();
            Assert.True((await dbBefore.Equipment.FirstAsync(e => e.Id == ids.E2)).IsAvailable);
            Assert.True((await dbBefore.Equipment.FirstAsync(e => e.Id == ids.E6)).IsAvailable);
        }

        // Induce controlled failure after first PostgreSQL write inside transaction
        var request = new CheckoutRequest(ids.S4, new List<int> { ids.E2, ids.E6 }, Lab6Fixtures.FutureDate(2));
        var response = await Client.PostAsJsonAsync("/api/v1/checkout-requests?simulateFailure=true", request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("StackTrace", body);
        Assert.DoesNotContain("Password=", body);

        // Fresh independent connection readback: zero new borrowings, E2 & E6 remain available
        await using var dbAfter = FreshDb();
        Assert.Equal(baselineBorrowings, await dbAfter.Borrowings.CountAsync());
        Assert.True((await dbAfter.Equipment.FirstAsync(e => e.Id == ids.E2)).IsAvailable);
        Assert.True((await dbAfter.Equipment.FirstAsync(e => e.Id == ids.E6)).IsAvailable);
    }
}

/// <summary>
/// TC6-E05: Stale and conflicting state — Assert conflict, active count, other item and actual database rejection.
/// Related: UC-03,06; BR-10,15-16; API-10,11
/// </summary>
public class TC6_E05_StaleAndConflictingStateTests : IntegrationTestBase
{
    public TC6_E05_StaleAndConflictingStateTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task E05_StaleBorrowAfterConcurrentIssue_Returns409_AndPostgresRejectsDuplicateActiveRow()
    {
        var ids = await ResetFixturesAsync();

        // 1. Client A observes E2 is available
        var catalogBefore = await GetEquipmentAsync("?available=true");
        Assert.Contains(catalogBefore, e => e.Id == ids.E2);

        // 2. Client B issues E2 to S4 -> 201
        using var clientB = Factory.CreateClient();
        var issueB = await clientB.PostAsJsonAsync(
            "/api/v1/borrowings",
            new SingleBorrowRequest(ids.S4, ids.E2, Lab6Fixtures.FutureDate(2)));
        Assert.Equal(HttpStatusCode.Created, issueB.StatusCode);

        // 3. Client A submits stale request for E2 (via multi-item checkout with E2 & E6) -> 409
        var staleResp = await Client.PostAsJsonAsync(
            "/api/v1/checkout-requests",
            new CheckoutRequest(ids.S1, new List<int> { ids.E2, ids.E6 }, Lab6Fixtures.FutureDate(2)));
        Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);

        // 4. Direct PostgreSQL attempt to insert a second Active borrowing row for E2 -> rejected by IX_Borrowings_EquipmentId_Active
        await using (var db = FreshDb())
        {
            db.Borrowings.Add(new Borrowing(0, ids.S1, ids.E2, Lab6Fixtures.D, Lab6Fixtures.D.AddDays(2)));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // 5. Fresh DB check: exactly one active E2 record, E6 remains available (no partial write)
        await using (var db = FreshDb())
        {
            var e2ActiveCount = await db.Borrowings
                .CountAsync(b => b.EquipmentId == ids.E2 && b.Status == BorrowingStatus.Active);
            Assert.Equal(1, e2ActiveCount);
            Assert.True((await db.Equipment.FirstAsync(e => e.Id == ids.E6)).IsAvailable);
        }
    }
}

/// <summary>
/// TC6-E06: Optional and protected fields — Assert nulls, statuses and fresh before/after rows.
/// Related: UC-13,16; BR-02-03,06-07,14,16; API-05,09
/// </summary>
public class TC6_E06_OptionalAndProtectedFieldsTests : IntegrationTestBase
{
    public TC6_E06_OptionalAndProtectedFieldsTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task E06_ClearOptionalFields_RejectBlankAndProtectedIsAvailable_VerifyFreshRows()
    {
        var ids = await ResetFixturesAsync();

        // 1. Clear optional student contact -> 200
        var clearStudentResp = await Client.PutAsJsonAsync(
            $"/api/v1/students/{ids.S1}",
            new StudentUpdateRequest("ST-100", "Ada", null));
        Assert.Equal(HttpStatusCode.OK, clearStudentResp.StatusCode);
        var clearedStudent = await clearStudentResp.Content.ReadFromJsonAsync<StudentResponse>();
        Assert.Null(clearedStudent!.Contact);

        // 2. Clear optional equipment description -> 200
        var clearEquipResp = await Client.PutAsJsonAsync(
            $"/api/v1/equipment/{ids.E1}",
            new EquipmentUpdateRequest("EQ-001", "Camera", null));
        Assert.Equal(HttpStatusCode.OK, clearEquipResp.StatusCode);
        var clearedEquip = await clearEquipResp.Content.ReadFromJsonAsync<EquipmentResponse>();
        Assert.Null(clearedEquip!.Description);
        Assert.False(clearedEquip.IsAvailable);

        // 3. Try blank required field -> 400
        var blankResp = await Client.PutAsJsonAsync(
            $"/api/v1/equipment/{ids.E1}",
            new EquipmentUpdateRequest("EQ-001", "   ", null));
        Assert.Equal(HttpStatusCode.BadRequest, blankResp.StatusCode);

        // 4. Try protected isAvailable update via PUT -> 400
        var protectedResp = await Client.PutAsJsonAsync(
            $"/api/v1/equipment/{ids.E1}",
            new EquipmentUpdateRequest("EQ-001", "Camera", "Desc", IsAvailable: true));
        Assert.Equal(HttpStatusCode.BadRequest, protectedResp.StatusCode);

        // 5. Try duplicate equipmentCode via PUT -> 409
        var dupResp = await Client.PutAsJsonAsync(
            $"/api/v1/equipment/{ids.E1}",
            new EquipmentUpdateRequest("EQ-002", "Camera", null));
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // Fresh DB verification
        await using var db = FreshDb();
        var dbS1 = await db.Students.FirstAsync(s => s.Id == ids.S1);
        Assert.Null(dbS1.ContactInfo);

        var dbE1 = await db.Equipment.FirstAsync(e => e.Id == ids.E1);
        Assert.Null(dbE1.Description);
        Assert.False(dbE1.IsAvailable); // Unchanged
        Assert.Equal("EQ-001", dbE1.EquipmentIdentifier);
        Assert.Equal(1, await db.Borrowings.CountAsync(b => b.EquipmentId == ids.E1));
    }
}
