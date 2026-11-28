using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// TC6-U12: Register student — Assert identity, defaults, fields, Location and persisted row.
/// Related: UC-12; BR-01-02,16,19; API-03,04
/// </summary>
public class TC6_U12_RegisterStudentTests : IntegrationTestBase
{
    public TC6_U12_RegisterStudentTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U12_PostUniqueStudent_Returns201WithLocationAndPersistedRow()
    {
        await ResetFixturesAsync();

        var request = new StudentCreateRequest("ST-500", "Eve", "eve@test.edu");
        var response = await Client.PostAsJsonAsync("/api/v1/students", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Verify Location header
        var location = response.Headers.Location?.ToString();
        Assert.NotNull(location);
        Assert.Contains("/api/v1/students/", location);

        // Verify response body
        var student = await response.Content.ReadFromJsonAsync<StudentResponse>();
        Assert.NotNull(student);
        Assert.True(student.Id > 0);
        Assert.Equal("ST-500", student.StudentNumber);
        Assert.Equal("Eve", student.FullName);
        Assert.True(student.IsEligible); // Default eligible=true

        // GET via Location
        var getResponse = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<StudentResponse>();
        Assert.Equal(student.Id, fetched!.Id);

        // Fresh database readback
        await using var db = FreshDb();
        var dbStudent = await db.Students.FirstOrDefaultAsync(s => s.StudentNumber == "ST-500");
        Assert.NotNull(dbStudent);
        Assert.Equal("Eve", dbStudent.Name);
        Assert.True(dbStudent.IsAllowedToBorrow);
    }
}

/// <summary>
/// TC6-U13: Update student — Assert edited data and unchanged active/returned foreign keys.
/// Related: UC-13; BR-01-03,14,16,19; API-02,03,05,15
/// </summary>
public class TC6_U13_UpdateStudentTests : IntegrationTestBase
{
    public TC6_U13_UpdateStudentTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U13_SearchAndUpdateS1_PreservesBorrowingHistory()
    {
        var ids = await ResetFixturesAsync();

        // API-02: Search for ST-100
        var searchResponse = await Client.GetAsync("/api/v1/students?search=ST-100");
        Assert.Equal(HttpStatusCode.OK, searchResponse.StatusCode);
        var searchResults = await searchResponse.Content.ReadFromJsonAsync<List<StudentResponse>>();
        Assert.NotNull(searchResults);
        Assert.Single(searchResults);
        Assert.Equal("ST-100", searchResults[0].StudentNumber);

        // API-02: Search with no match
        var noMatchResponse = await Client.GetAsync("/api/v1/students?search=NONEXISTENT");
        Assert.Equal(HttpStatusCode.OK, noMatchResponse.StatusCode);
        var noMatchResults = await noMatchResponse.Content.ReadFromJsonAsync<List<StudentResponse>>();
        Assert.NotNull(noMatchResults);
        Assert.Empty(noMatchResults);

        // GET S1 details
        var getResponse = await Client.GetAsync($"/api/v1/students/{ids.S1}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        // PUT changed name/contact
        var updateRequest = new StudentUpdateRequest("ST-100", "Ada Updated", "ada.updated@test.edu");
        var putResponse = await Client.PutAsJsonAsync($"/api/v1/students/{ids.S1}", updateRequest);
        Assert.Equal(HttpStatusCode.OK, putResponse.StatusCode);

        var updated = await putResponse.Content.ReadFromJsonAsync<StudentResponse>();
        Assert.NotNull(updated);
        Assert.Equal(ids.S1, updated.Id); // Same ID
        Assert.Equal("Ada Updated", updated.FullName);
        Assert.Equal("ada.updated@test.edu", updated.Contact);

        // GET S1 borrowing history: unchanged
        var historyResponse = await Client.GetAsync($"/api/v1/students/{ids.S1}/borrowings");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(history);
        Assert.Equal(2, history.Count); // E1 active + E3 returned still there

        // Fresh DB: same ID and borrowing relationships
        await using var db = FreshDb();
        var dbStudent = await db.Students.FirstAsync(s => s.Id == ids.S1);
        Assert.Equal("Ada Updated", dbStudent.Name);

        var dbBorrowings = await db.Borrowings.Where(b => b.StudentId == ids.S1).CountAsync();
        Assert.Equal(2, dbBorrowings);
    }
}

/// <summary>
/// TC6-U14: Eligibility transitions — Assert restriction, no new loan, return and re-enabled issue.
/// Related: UC-14; BR-04,08,13-14,19; API-06,10,12
/// </summary>
public class TC6_U14_EligibilityTransitionsTests : IntegrationTestBase
{
    public TC6_U14_EligibilityTransitionsTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U14_RestrictS1_BlockIssue_ReturnE1_PermitS1_IssueE2()
    {
        var ids = await ResetFixturesAsync();

        // 1. Restrict S1
        var restrictResponse = await Client.PatchAsJsonAsync(
            $"/api/v1/students/{ids.S1}/eligibility",
            new StudentEligibilityRequest(false));
        Assert.Equal(HttpStatusCode.OK, restrictResponse.StatusCode);

        var restricted = await restrictResponse.Content.ReadFromJsonAsync<StudentResponse>();
        Assert.False(restricted!.IsEligible);

        // 2. Attempt E2 issue while restricted -> 409
        var borrowRequest = new SingleBorrowRequest(ids.S1, ids.E2, Lab6Fixtures.FutureDate(2));
        var issueResponse = await Client.PostAsJsonAsync("/api/v1/borrowings", borrowRequest);
        Assert.Equal(HttpStatusCode.Conflict, issueResponse.StatusCode);

        // 3. Return E1 (should work even while restricted — returns are not blocked)
        var returnResponse = await Client.PostAsync($"/api/v1/borrowings/{ids.B_S1_E1}/return", null);
        Assert.Equal(HttpStatusCode.OK, returnResponse.StatusCode);

        // 4. Permit S1 again
        var permitResponse = await Client.PatchAsJsonAsync(
            $"/api/v1/students/{ids.S1}/eligibility",
            new StudentEligibilityRequest(true));
        Assert.Equal(HttpStatusCode.OK, permitResponse.StatusCode);

        // 5. Issue E2 now succeeds
        var issueResponse2 = await Client.PostAsJsonAsync("/api/v1/borrowings", borrowRequest);
        Assert.Equal(HttpStatusCode.Created, issueResponse2.StatusCode);

        // Fresh DB: original loan (E1 returned) survives, new E2 loan exists
        await using var db = FreshDb();
        var dbE1Borrowing = await db.Borrowings.FirstAsync(b => b.Id == ids.B_S1_E1);
        Assert.Equal(EquipmentBorrowing.Domain.BorrowingStatus.Returned, dbE1Borrowing.Status);

        var e2Active = await db.Borrowings
            .AnyAsync(b => b.StudentId == ids.S1 && b.EquipmentId == ids.E2
                && b.Status == EquipmentBorrowing.Domain.BorrowingStatus.Active);
        Assert.True(e2Active);
    }
}

/// <summary>
/// TC6-U15: Register equipment — Assert identity, default, duplicate rejection and durable row.
/// Related: UC-15; BR-05-06,10,16,19; API-07,08
/// </summary>
public class TC6_U15_RegisterEquipmentTests : IntegrationTestBase
{
    public TC6_U15_RegisterEquipmentTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U15_PostEQ008_Returns201_DuplicateEQ001Returns409()
    {
        await ResetFixturesAsync();

        // POST new equipment EQ-008
        var createRequest = new EquipmentCreateRequest("EQ-008", "Whiteboard", "Portable Whiteboard");
        var response = await Client.PostAsJsonAsync("/api/v1/equipment", createRequest);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var location = response.Headers.Location?.ToString();
        Assert.NotNull(location);

        var created = await response.Content.ReadFromJsonAsync<EquipmentResponse>();
        Assert.NotNull(created);
        Assert.True(created.Id > 0);
        Assert.Equal("EQ-008", created.EquipmentCode);
        Assert.True(created.IsAvailable); // Default available=true

        // GET via Location
        var getResponse = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        // Attempt duplicate EQ-001 -> 409
        var dupRequest = new EquipmentCreateRequest("EQ-001", "Duplicate Camera", null);
        var dupResponse = await Client.PostAsJsonAsync("/api/v1/equipment", dupRequest);
        Assert.Equal(HttpStatusCode.Conflict, dupResponse.StatusCode);

        // Fresh DB: EQ-008 exists, no duplicate EQ-001
        await using var db = FreshDb();
        var dbEq8 = await db.Equipment.FirstOrDefaultAsync(e => e.EquipmentIdentifier == "EQ-008");
        Assert.NotNull(dbEq8);
        Assert.True(dbEq8.IsAvailable);

        var eq001Count = await db.Equipment.CountAsync(e => e.EquipmentIdentifier == "EQ-001");
        Assert.Equal(1, eq001Count); // Only the original
    }
}

/// <summary>
/// TC6-U16: Update equipment — Assert update and unchanged availability/relationships.
/// Related: UC-16; BR-05-07,10,14,16,19; API-07,09,16
/// </summary>
public class TC6_U16_UpdateEquipmentTests : IntegrationTestBase
{
    public TC6_U16_UpdateEquipmentTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task U16_EditE1Description_PreservesUnavailableAndHistory()
    {
        var ids = await ResetFixturesAsync();

        // Edit E1 descriptive field
        var updateRequest = new EquipmentUpdateRequest("EQ-001", "Camera Pro", "Updated DSLR Camera");
        var putResponse = await Client.PutAsJsonAsync($"/api/v1/equipment/{ids.E1}", updateRequest);
        Assert.Equal(HttpStatusCode.OK, putResponse.StatusCode);

        var updated = await putResponse.Content.ReadFromJsonAsync<EquipmentResponse>();
        Assert.NotNull(updated);
        Assert.Equal("Camera Pro", updated.Name);
        Assert.Equal("Updated DSLR Camera", updated.Description);
        Assert.False(updated.IsAvailable); // Still unavailable (active borrowing)

        // Retrieve E1 borrowing history: original active record should remain
        var historyResponse = await Client.GetAsync($"/api/v1/equipment/{ids.E1}/borrowings");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<List<BorrowingResponse>>();
        Assert.NotNull(history);
        Assert.Single(history);
        Assert.Equal(ids.S1, history[0].StudentId);
        Assert.Equal("Active", history[0].Status);

        // Fresh DB: same ID, unavailable state and history intact
        await using var db = FreshDb();
        var dbEquipment = await db.Equipment.FirstAsync(e => e.Id == ids.E1);
        Assert.Equal("Camera Pro", dbEquipment.Name);
        Assert.False(dbEquipment.IsAvailable);

        var dbHistory = await db.Borrowings.CountAsync(b => b.EquipmentId == ids.E1);
        Assert.Equal(1, dbHistory);
    }
}
