using System.Net;
using System.Net.Http.Json;
using System.Text;
using EquipmentBorrowing.Application.Models;
using EquipmentBorrowing.Domain;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// TC6-E01: Normalized uniqueness — Assert normalization and real database rejection with fresh counts.
/// Related: UC-12-13,15-16; BR-01,03,05,07,16; API-04,05,08,09
/// </summary>
public class TC6_E01_NormalizedUniquenessTests : IntegrationTestBase
{
    public TC6_E01_NormalizedUniquenessTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task E01_ApiRejectsCaseAndWhitespaceVariants_AndPostgresRejectsDirectBypass()
    {
        var ids = await ResetFixturesAsync();

        // 1. API-04: Create student with lowercase/whitespace variant of ST-100 -> 409
        var dupStudentCreate = await Client.PostAsJsonAsync(
            "/api/v1/students",
            new StudentCreateRequest("  st-100 ", "Duplicate Ada", null));
        Assert.Equal(HttpStatusCode.Conflict, dupStudentCreate.StatusCode);

        // 2. API-05: Update S4 studentNumber to lowercase/whitespace variant of ST-100 -> 409
        var dupStudentUpdate = await Client.PutAsJsonAsync(
            $"/api/v1/students/{ids.S4}",
            new StudentUpdateRequest(" st-100  ", "Dani", null));
        Assert.Equal(HttpStatusCode.Conflict, dupStudentUpdate.StatusCode);

        // 3. API-08: Create equipment with lowercase/whitespace variant of EQ-001 -> 409
        var dupEquipCreate = await Client.PostAsJsonAsync(
            "/api/v1/equipment",
            new EquipmentCreateRequest(" eq-001 ", "Duplicate Camera", null));
        Assert.Equal(HttpStatusCode.Conflict, dupEquipCreate.StatusCode);

        // 4. API-09: Update E2 equipmentCode to lowercase/whitespace variant of EQ-001 -> 409
        var dupEquipUpdate = await Client.PutAsJsonAsync(
            $"/api/v1/equipment/{ids.E2}",
            new EquipmentUpdateRequest("  eq-001 ", "Laptop", null));
        Assert.Equal(HttpStatusCode.Conflict, dupEquipUpdate.StatusCode);

        // 5. Direct PostgreSQL bypass attempt: insert case/whitespace duplicate directly via EF/Npgsql
        await using (var db = FreshDb())
        {
            db.Students.Add(new Student(0, "st-100", "Direct Bypass Ada"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using (var db = FreshDb())
        {
            db.Equipment.Add(new Equipment(0, "eq-001", "Direct Bypass Camera"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // 6. Fresh readback counts: still exactly 4 students and 7 equipment
        await using (var db = FreshDb())
        {
            Assert.Equal(4, await db.Students.CountAsync());
            Assert.Equal(7, await db.Equipment.CountAsync());
        }
    }
}

/// <summary>
/// TC6-E02: Limit boundaries — Assert each status, exact counts and fresh item states.
/// Related: UC-03,06; BR-08-12,15; API-10,11
/// </summary>
public class TC6_E02_LimitBoundariesTests : IntegrationTestBase
{
    public TC6_E02_LimitBoundariesTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task E02_Subcase1_S3PlusE2ViaApi10_ReachesExactLimit3_Returns201()
    {
        var ids = await ResetFixturesAsync();

        // S3 has 2 active borrowings (E4, E5). Adding E2 reaches exact limit of 3.
        var response = await Client.PostAsJsonAsync(
            "/api/v1/borrowings",
            new SingleBorrowRequest(ids.S3, ids.E2, Lab6Fixtures.FutureDate(2)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        await using var db = FreshDb();
        var s3ActiveCount = await db.Borrowings
            .CountAsync(b => b.StudentId == ids.S3 && b.Status == BorrowingStatus.Active);
        Assert.Equal(3, s3ActiveCount);

        var e2 = await db.Equipment.FirstAsync(e => e.Id == ids.E2);
        Assert.False(e2.IsAvailable);
    }

    [Fact]
    public async Task E02_Subcase2_S1PlusE2E6ViaApi11_ReachesExactLimit3_Returns201()
    {
        var ids = await ResetFixturesAsync();

        // S1 has 1 active borrowing (E1). Checking out E2 + E6 reaches exact limit of 3.
        var response = await Client.PostAsJsonAsync(
            "/api/v1/checkout-requests",
            new CheckoutRequest(ids.S1, new List<int> { ids.E2, ids.E6 }, Lab6Fixtures.FutureDate(2)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        await using var db = FreshDb();
        var s1ActiveCount = await db.Borrowings
            .CountAsync(b => b.StudentId == ids.S1 && b.Status == BorrowingStatus.Active);
        Assert.Equal(3, s1ActiveCount);

        Assert.False((await db.Equipment.FirstAsync(e => e.Id == ids.E2)).IsAvailable);
        Assert.False((await db.Equipment.FirstAsync(e => e.Id == ids.E6)).IsAvailable);
    }

    [Fact]
    public async Task E02_Subcase3_S3PlusE2E6ViaApi11_ExceedsLimit4_Returns409WithNoPartialWrites()
    {
        var ids = await ResetFixturesAsync();

        // S3 has 2 active borrowings (E4, E5). Checking out E2 + E6 would be 4 > 3.
        var response = await Client.PostAsJsonAsync(
            "/api/v1/checkout-requests",
            new CheckoutRequest(ids.S3, new List<int> { ids.E2, ids.E6 }, Lab6Fixtures.FutureDate(2)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var db = FreshDb();
        var s3ActiveCount = await db.Borrowings
            .CountAsync(b => b.StudentId == ids.S3 && b.Status == BorrowingStatus.Active);
        Assert.Equal(2, s3ActiveCount); // Unchanged

        Assert.True((await db.Equipment.FirstAsync(e => e.Id == ids.E2)).IsAvailable);
        Assert.True((await db.Equipment.FirstAsync(e => e.Id == ids.E6)).IsAvailable);
    }
}

/// <summary>
/// TC6-E03: Protocol errors — Assert each status, safe error body and fresh database state.
/// Related: UC-03,06,09,12,15; BR-08-12,17-18; API-04,08,10,11,14
/// </summary>
public class TC6_E03_ProtocolErrorsTests : IntegrationTestBase
{
    public TC6_E03_ProtocolErrorsTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task E03_InvalidRequests_MissingResource_WrongMethod_AndConflict_ReturnExpectedStatuses()
    {
        var ids = await ResetFixturesAsync();

        // 1. Invalid JSON -> 400
        var invalidJsonContent = new StringContent("{ invalid json", Encoding.UTF8, "application/json");
        var badJsonResp = await Client.PostAsync("/api/v1/students", invalidJsonContent);
        Assert.Equal(HttpStatusCode.BadRequest, badJsonResp.StatusCode);

        // 2. Invalid fields (blank required fields) -> 400 with safe ErrorResponse
        var blankStudentResp = await Client.PostAsJsonAsync(
            "/api/v1/students",
            new StudentCreateRequest("", "  ", null));
        Assert.Equal(HttpStatusCode.BadRequest, blankStudentResp.StatusCode);
        var blankErr = await blankStudentResp.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(blankErr);
        Assert.Equal("BAD_REQUEST", blankErr.Code);
        Assert.DoesNotContain("Exception", blankErr.Message);

        // 3. Invalid return date (not later than today) -> 400
        var pastDateResp = await Client.PostAsJsonAsync(
            "/api/v1/borrowings",
            new SingleBorrowRequest(ids.S4, ids.E2, DateTime.Today.ToString("yyyy-MM-dd")));
        Assert.Equal(HttpStatusCode.BadRequest, pastDateResp.StatusCode);

        // 4. Unsupported status filter on API-14 -> 400
        var badFilterResp = await Client.GetAsync("/api/v1/borrowings?status=InvalidStatus");
        Assert.Equal(HttpStatusCode.BadRequest, badFilterResp.StatusCode);

        // 5. Missing resource -> 404
        var missingStudentResp = await Client.GetAsync("/api/v1/students/99999");
        Assert.Equal(HttpStatusCode.NotFound, missingStudentResp.StatusCode);

        // 6. Unknown route -> 404
        var unknownRouteResp = await Client.GetAsync("/api/v1/nonexistent-endpoint");
        Assert.Equal(HttpStatusCode.NotFound, unknownRouteResp.StatusCode);

        // 7. Unsupported HTTP method on known route -> 405
        var wrongMethodResp = await Client.DeleteAsync("/api/v1/equipment");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethodResp.StatusCode);

        // 8. Business conflict (ineligible student S2 borrowing E2) -> 409
        var conflictResp = await Client.PostAsJsonAsync(
            "/api/v1/borrowings",
            new SingleBorrowRequest(ids.S2, ids.E2, Lab6Fixtures.FutureDate(2)));
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);
        var conflictErr = await conflictResp.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(conflictErr);
        Assert.Equal("CONFLICT", conflictErr.Code);

        // Fresh DB: all rejected writes leave state completely unchanged
        await using var db = FreshDb();
        Assert.Equal(4, await db.Students.CountAsync());
        Assert.Equal(7, await db.Equipment.CountAsync());
        Assert.Equal(4, await db.Borrowings.CountAsync());
        Assert.True((await db.Equipment.FirstAsync(e => e.Id == ids.E2)).IsAvailable);
    }
}
