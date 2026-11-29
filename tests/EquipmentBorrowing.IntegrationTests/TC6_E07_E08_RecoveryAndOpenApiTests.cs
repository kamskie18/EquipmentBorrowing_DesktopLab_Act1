using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EquipmentBorrowing.Application.Models;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Domain;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// TC6-E07: Transport and uncertain outcome — Assert distinct handling, no automatic retry and fresh all-or-none state.
/// Related: UC-03,06; BR-18-19; API-10,11
/// </summary>
public class TC6_E07_TransportAndUncertainOutcomeTests : IntegrationTestBase
{
    public TC6_E07_TransportAndUncertainOutcomeTests(TestWebApplicationFactory factory) : base(factory) { }

    private sealed class FaultInjectingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, Task<HttpResponseMessage>> _behavior;
        public int CallCount { get; private set; }

        public FaultInjectingHandler(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> behavior)
        {
            _behavior = behavior;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return _behavior(request, CallCount);
        }
    }

    [Fact]
    public async Task E07a_UnreachableApi_ThrowsConnectionFailureWithoutHttpStatus_NoRetry()
    {
        var handler = new FaultInjectingHandler((_, _) =>
            throw new HttpRequestException("Connection refused"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:59999") };
        var apiClient = new EquipmentBorrowingApiClient(http);

        var ex = await Assert.ThrowsAsync<ApiException>(() =>
            apiClient.BorrowEquipmentAsync(1, 2, Lab6Fixtures.FutureDate(2)));

        Assert.True(ex.IsConnectionFailure);
        Assert.Null(ex.StatusCode);
        Assert.False(ex.IsUnknownOutcome);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task E07b_ReachableApiSafe500_ThrowsServerErrorWithStatus500_FreshDbUnchanged()
    {
        var ids = await ResetFixturesAsync();

        // Hit real ASP.NET Core pipeline with ?simulateFailure=true
        var resp = await Client.PostAsJsonAsync(
            "/api/v1/checkout-requests?simulateFailure=true",
            new CheckoutRequest(ids.S4, new List<int> { ids.E2, ids.E6 }, Lab6Fixtures.FutureDate(2)));

        Assert.Equal(HttpStatusCode.InternalServerError, resp.StatusCode);

        // Also verify client mapping on real 500 response
        var handler = new FaultInjectingHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5000") };
        var apiClient = new EquipmentBorrowingApiClient(http);

        var ex = await Assert.ThrowsAsync<ApiException>(() =>
            apiClient.CheckoutMultipleAsync(ids.S4, new List<int> { ids.E2, ids.E6 }, Lab6Fixtures.FutureDate(2)));

        Assert.False(ex.IsConnectionFailure);
        Assert.True(ex.IsServerError);
        Assert.Equal(500, ex.StatusCode);

        // Fresh PostgreSQL readback: no partial writes
        await using var db = FreshDb();
        Assert.True((await db.Equipment.FirstAsync(e => e.Id == ids.E2)).IsAvailable);
        Assert.True((await db.Equipment.FirstAsync(e => e.Id == ids.E6)).IsAvailable);
    }

    [Fact]
    public async Task E07c_LostCommitAcknowledgement_ReportsUnknownOutcome_DoesNotRetry_VerifiesFreshDb()
    {
        var ids = await ResetFixturesAsync();

        // Simulate commit succeeding on server/DB, then acknowledgement lost (TaskCanceledException timeout)
        var handler = new FaultInjectingHandler(async (_, _) =>
        {
            await Client.PostAsJsonAsync(
                "/api/v1/borrowings",
                new SingleBorrowRequest(ids.S4, ids.E2, Lab6Fixtures.FutureDate(2)));
            throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout elapsing.");
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5000") };
        var apiClient = new EquipmentBorrowingApiClient(http);

        var ex = await Assert.ThrowsAsync<ApiException>(() =>
            apiClient.BorrowEquipmentAsync(ids.S4, ids.E2, Lab6Fixtures.FutureDate(2)));

        // Must report unknown outcome and must NOT automatically retry
        Assert.True(ex.IsUnknownOutcome);
        Assert.Equal("UNKNOWN_OUTCOME", ex.ErrorCode);
        Assert.Null(ex.StatusCode);
        Assert.Equal(1, handler.CallCount);

        // Verify actual state via fresh independent PostgreSQL read before taking any subsequent action
        await using var db = FreshDb();
        var committed = await db.Borrowings
            .AnyAsync(b => b.StudentId == ids.S4 && b.EquipmentId == ids.E2 && b.Status == BorrowingStatus.Active);
        Assert.True(committed);
        Assert.False((await db.Equipment.FirstAsync(e => e.Id == ids.E2)).IsAvailable);
    }
}

/// <summary>
/// TC6-E08: Fresh connections and restart — Automate persistence checks across disposed contexts
/// and fresh connections; verify host restart against persisted PostgreSQL state.
/// Related: UC-03,05,12,15; BR-13-14,19; API-03,07,10,12,13
/// </summary>
public class TC6_E08_FreshConnectionsAndRestartTests : IntegrationTestBase
{
    public TC6_E08_FreshConnectionsAndRestartTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task E08_CreateBorrowReturn_SurvivesDisposedContext_AndSurvivesApiHostRestart()
    {
        await ResetFixturesAsync();

        // 1. Create student & equipment, then issue a borrowing
        var stuResp = await Client.PostAsJsonAsync("/api/v1/students", new StudentCreateRequest("ST-800", "Grace", "grace@test.edu"));
        Assert.Equal(HttpStatusCode.Created, stuResp.StatusCode);
        var student = (await stuResp.Content.ReadFromJsonAsync<StudentResponse>())!;

        var eqResp = await Client.PostAsJsonAsync("/api/v1/equipment", new EquipmentCreateRequest("EQ-800", "Oscilloscope", "Digital Scope"));
        Assert.Equal(HttpStatusCode.Created, eqResp.StatusCode);
        var equipment = (await eqResp.Content.ReadFromJsonAsync<EquipmentResponse>())!;

        var borrowResp = await Client.PostAsJsonAsync(
            "/api/v1/borrowings",
            new SingleBorrowRequest(student.Id, equipment.Id, Lab6Fixtures.FutureDate(3)));
        Assert.Equal(HttpStatusCode.Created, borrowResp.StatusCode);
        var borrowing = (await borrowResp.Content.ReadFromJsonAsync<BorrowingResponse>())!;

        // 2. Assert persisted state through a fresh disposed PostgreSQL context
        await using (var db1 = FreshDb())
        {
            var s = await db1.Students.FirstOrDefaultAsync(x => x.Id == student.Id);
            var e = await db1.Equipment.FirstOrDefaultAsync(x => x.Id == equipment.Id);
            var b = await db1.Borrowings.FirstOrDefaultAsync(x => x.Id == borrowing.Id);
            Assert.NotNull(s);
            Assert.NotNull(e);
            Assert.NotNull(b);
            Assert.False(e.IsAvailable);
            Assert.Equal(BorrowingStatus.Active, b.Status);
        }

        // 3. Return the item and assert retained history & availability using another fresh connection
        var returnResp = await Client.PostAsync($"/api/v1/borrowings/{borrowing.Id}/return", null);
        Assert.Equal(HttpStatusCode.OK, returnResp.StatusCode);

        await using (var db2 = FreshDb())
        {
            var e = await db2.Equipment.FirstAsync(x => x.Id == equipment.Id);
            var b = await db2.Borrowings.FirstAsync(x => x.Id == borrowing.Id);
            Assert.True(e.IsAvailable);
            Assert.Equal(BorrowingStatus.Returned, b.Status);
            Assert.NotNull(b.ActualReturnDate);
        }

        // 4. Restart verification: spin up a brand-new TestWebApplicationFactory (fresh ASP.NET Core host)
        using var restartedFactory = new TestWebApplicationFactory();
        using var restartedClient = restartedFactory.CreateClient();

        var afterRestartStudent = await restartedClient.GetAsync($"/api/v1/students/{student.Id}");
        var afterRestartEquip = await restartedClient.GetAsync($"/api/v1/equipment/{equipment.Id}");
        var afterRestartBorrowing = await restartedClient.GetAsync($"/api/v1/borrowings/{borrowing.Id}");

        Assert.Equal(HttpStatusCode.OK, afterRestartStudent.StatusCode);
        Assert.Equal(HttpStatusCode.OK, afterRestartEquip.StatusCode);
        Assert.Equal(HttpStatusCode.OK, afterRestartBorrowing.StatusCode);

        var bAfter = (await afterRestartBorrowing.Content.ReadFromJsonAsync<BorrowingResponse>())!;
        Assert.Equal("Returned", bAfter.Status);
        Assert.Equal(student.Id, bAfter.StudentId);
        Assert.Equal(equipment.Id, bAfter.EquipmentId);
    }
}

/// <summary>
/// R2 OpenAPI Consistency Verification: Asserts /openapi/v1.json is served and covers API-01..API-16.
/// </summary>
public class OpenApiContractConsistencyTests : IntegrationTestBase
{
    public OpenApiContractConsistencyTests(TestWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task OpenApi_Endpoint_ServesValidDocument_CoveringAllSixteenApiContracts()
    {
        var resp = await Client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var json = await resp.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths");

        var expectedPaths = new[]
        {
            "/api/v1/equipment",
            "/api/v1/equipment/{id}",
            "/api/v1/equipment/{id}/borrowings",
            "/api/v1/students",
            "/api/v1/students/{id}",
            "/api/v1/students/{id}/eligibility",
            "/api/v1/students/{id}/borrowings",
            "/api/v1/borrowings",
            "/api/v1/borrowings/{id}",
            "/api/v1/borrowings/{id}/return",
            "/api/v1/checkout-requests"
        };

        foreach (var path in expectedPaths)
        {
            Assert.True(paths.TryGetProperty(path, out _), $"OpenAPI document missing path: {path}");
        }
    }
}
