# Laboratory Activity 6 — Automated Verification, Traceability, and Regression Evidence

## 1. Implementation Baseline Record

| Field | Entry |
| :--- | :--- |
| **Authentic Lab 5 Baseline** | Commit `42938e4` (`Lab 5 Docs: Add Section 5 Failures, Diagnosis, Correction, and Retest Log to traceability record`), tagged `lab5-submitted` |
| **How Baseline Was Verified** | Verified via `git log --oneline` and `git show lab5-submitted` in `EquipmentBorrowing_DesktopLab_Act1` (`master` branch). No history was fabricated or rewritten. |
| **Final Lab 6 Revision** | Tagged `lab6-submitted` on `master` |
| **Test Projects** | 1. `tests/EquipmentBorrowing.Tests` (30 tests: Domain/Application/API-client unit & acceptance checks)<br>2. `tests/EquipmentBorrowing.IntegrationTests` (39 tests: `WebApplicationFactory<Program>` real ASP.NET Core HTTP pipeline + real PostgreSQL) |
| **Isolated PostgreSQL Setup** | Disposable database `equipment_borrowing_test` on `localhost:5432`, configured via `EQUIPMENT_BORROWING_DB_CONN` in `TestWebApplicationFactory` so production/dev database `equipment_borrowing` is never touched. At test-run start, `EnsureDatabaseAsync()` recreates and migrates `equipment_borrowing_test`. |
| **Deterministic Fixtures & Date `D`** | `Lab6Fixtures.D = DateTime.Today` (local calendar date at execution). `ResetFixturesAsync()` clears and re-seeds `S1–S4` (`ST-100`..`ST-400`) and `E1–E7` (`EQ-001`..`EQ-007`) independently at the start of every test method (zero execution-order dependency). |
| **Significant Refactoring** | 1. Added `public partial class Program { }` in `src/EquipmentBorrowing.Api/Program.cs` for `WebApplicationFactory<Program>`.<br>2. Added EF Core migration `20261129081800_AddNormalizedUniqueIndexes` creating PostgreSQL functional unique indexes `IX_Students_StudentNumber_Normalized` and `IX_Equipment_EquipmentIdentifier_Normalized` (resolving Defect `F6-01`).<br>3. Added `ApiException.IsUnknownOutcome` and `OperationCanceledException` handling in `EquipmentBorrowingApiClient` (resolving Defect `F6-02`). |
| **Reproducible Execution Instructions** | Ensure PostgreSQL is running on `localhost:5432` (user `postgres`, password `password`), then run `dotnet test` from the repository root. |

---

## 2. Requirements Traceability Matrix (`UC-01`–`UC-09`, `UC-12`–`UC-16`)

| UC | BR | API | TC6 | Actual Test Implementation | Execution Result | Evidence |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **UC-01** | BR-05–07,10,19 | API-01 | U01, E07 | `TC6_U01_CatalogTests` (2 methods); `TC6_E07_TransportAndUncertainOutcomeTests` | Passed | `dotnet test` (39/39 IntegrationTests passed); fresh DB count = 7 |
| **UC-02** | BR-10,19 | API-01 | U02 | `TC6_U02_AvailableFilteringTests` (2 methods) | Passed | HTTP 200 returns `EQ-002,003,006,007`, excludes `EQ-001,004,005`; empty DB returns `[]` |
| **UC-03** | BR-08–11,14–16,19 | API-10,13 | U03, E02, E03, E05, E07, E08 | `TC6_U03_SingleBorrowingTests`, `TC6_E02_LimitBoundariesTests`, `TC6_E03_ProtocolErrorsTests`, `TC6_E05_StaleAndConflictingStateTests`, `TC6_E07_TransportAndUncertainOutcomeTests`, `TC6_E08_FreshConnectionsAndRestartTests` | Passed | HTTP 201 + `Location` GET 200; fresh `DbContext` confirms persisted active row & unavailable item; limit/conflict/restart verified |
| **UC-04** | BR-14,19 | API-14 | U04, U09 | `TC6_U04_ActiveBorrowingsTests`, `TC6_U09_SearchAndOrderingTests` | Passed | `GET /api/v1/borrowings?status=Active` returns `E1,E4,E5` and excludes returned `E3` |
| **UC-05** | BR-10,13–14,19 | API-12,13 | U05, U14, E08 | `TC6_U05_ReturnAndHistoryTests`, `TC6_U14_EligibilityTransitionsTests`, `TC6_E08_FreshConnectionsAndRestartTests` | Passed | `POST .../return` returns 200 `Returned`; repeat returns 409; fresh DB confirms retained record & available item |
| **UC-06** | BR-08–12,14–16,19 | API-11 | U06, E02–E05, E07 | `TC6_U06_AtomicMultiItemTests`, `TC6_E02_LimitBoundariesTests`, `TC6_E03_ProtocolErrorsTests`, `TC6_E04_PostgreSqlRollbackTests`, `TC6_E05_StaleAndConflictingStateTests`, `TC6_E07_TransportAndUncertainOutcomeTests` | Passed | Atomic checkout creates 2 rows; `?simulateFailure=true` returns 500 and fresh DB confirms 0 partial writes |
| **UC-07** | BR-14,19 | API-03,15 | U07 | `TC6_U07_StudentHistoryTests` (3 methods) | Passed | `S1` returns active `E1` + returned `E3`; `S4` returns `[]`; `99999` returns 404 |
| **UC-08** | BR-14,19 | API-07,16 | U08, U16 | `TC6_U08_EquipmentHistoryTests` (4 methods), `TC6_U16_UpdateEquipmentTests` | Passed | `E1` returns active `S1`; `E3` returns returned `S1`; `E2` returns `[]`; `99999` returns 404 |
| **UC-09** | BR-17,19 | API-14 | U09, E03 | `TC6_U09_SearchAndOrderingTests` (6 methods), `TC6_E03_ProtocolErrorsTests` | Passed | Case-insensitive partial search, `Active`/`Returned` filters, `expectedReturnDate desc`, combined criteria, `[]` on no match |
| **UC-12** | BR-01–02,16,19 | API-03,04 | U12, E01, E08 | `TC6_U12_RegisterStudentTests`, `TC6_E01_NormalizedUniquenessTests`, `TC6_E08_FreshConnectionsAndRestartTests` | Passed | `POST ST-500` returns 201 + `Location` + `isEligible=true`; fresh DB confirms row |
| **UC-13** | BR-01–03,14,16,19 | API-02,03,05,15 | U13, E01, E06 | `TC6_U13_UpdateStudentTests`, `TC6_E01_NormalizedUniquenessTests`, `TC6_E06_OptionalAndProtectedFieldsTests` | Passed | API-02 search (`ST-100` match & `[]` non-match), PUT update, and preserved `S1` history verified |
| **UC-14** | BR-04,08,13–14,19 | API-06,10,12 | U14 | `TC6_U14_EligibilityTransitionsTests` | Passed | Restrict `S1` -> 409 borrow -> 200 return `E1` -> permit `S1` -> 201 borrow `E2` |
| **UC-15** | BR-05–06,10,16,19 | API-07,08 | U15, E01, E08 | `TC6_U15_RegisterEquipmentTests`, `TC6_E01_NormalizedUniquenessTests`, `TC6_E08_FreshConnectionsAndRestartTests` | Passed | `POST EQ-008` returns 201 `isAvailable=true`; duplicate `EQ-001` returns 409 |
| **UC-16** | BR-05–07,10,14,16,19 | API-07,09,16 | U16, E01, E06 | `TC6_U16_UpdateEquipmentTests`, `TC6_E01_NormalizedUniquenessTests`, `TC6_E06_OptionalAndProtectedFieldsTests` | Passed | Descriptive update returns 200; `isAvailable=false` & history preserved; `isAvailable` edit rejected with 400 |

---

## 3. API Contract Coverage (`API-01`–`API-16` & OpenAPI Consistency)

| API Contract | Required Scenarios | Actual HTTP Test / Result / Evidence |
| :--- | :--- | :--- |
| **API-01** (`GET /api/v1/equipment`) | U01, U02 | `TC6_U01_CatalogTests`, `TC6_U02_AvailableFilteringTests` — Passed (200 OK) |
| **API-02** (`GET /api/v1/students`) | U13 | `TC6_U13_UpdateStudentTests` — Passed (200 OK matching & `[]` non-matching) |
| **API-03** (`GET /api/v1/students/{id}`) | U07, U12, U13 | `TC6_U12_RegisterStudentTests`, `TC6_U13_UpdateStudentTests`, `TC6_E03_ProtocolErrorsTests` — Passed (200 / 404) |
| **API-04** (`POST /api/v1/students`) | U12, E01 | `TC6_U12_RegisterStudentTests`, `TC6_E01_NormalizedUniquenessTests`, `TC6_E03_ProtocolErrorsTests` — Passed (201 / 400 / 409) |
| **API-05** (`PUT /api/v1/students/{id}`) | U13, E01, E06 | `TC6_U13_UpdateStudentTests`, `TC6_E01_NormalizedUniquenessTests`, `TC6_E06_OptionalAndProtectedFieldsTests` — Passed (200 / 409) |
| **API-06** (`PATCH /api/v1/students/{id}/eligibility`) | U14 | `TC6_U14_EligibilityTransitionsTests` — Passed (200 OK) |
| **API-07** (`GET /api/v1/equipment/{id}`) | U08, U15, U16 | `TC6_U15_RegisterEquipmentTests`, `TC6_E08_FreshConnectionsAndRestartTests` — Passed (200 / 404) |
| **API-08** (`POST /api/v1/equipment`) | U15, E01 | `TC6_U15_RegisterEquipmentTests`, `TC6_E01_NormalizedUniquenessTests` — Passed (201 / 409) |
| **API-09** (`PUT /api/v1/equipment/{id}`) | U16, E01, E06 | `TC6_U16_UpdateEquipmentTests`, `TC6_E01_NormalizedUniquenessTests`, `TC6_E06_OptionalAndProtectedFieldsTests` — Passed (200 / 400 / 409) |
| **API-10** (`POST /api/v1/borrowings`) | U03, U14, E02, E03, E05, E07, E08 | `TC6_U03_SingleBorrowingTests`, `TC6_E02_LimitBoundariesTests`, `TC6_E03_ProtocolErrorsTests`, `TC6_E08_FreshConnectionsAndRestartTests` — Passed (201 / 400 / 409) |
| **API-11** (`POST /api/v1/checkout-requests`) | U06, E02–E05, E07 | `TC6_U06_AtomicMultiItemTests`, `TC6_E02_LimitBoundariesTests`, `TC6_E04_PostgreSqlRollbackTests`, `TC6_E05_StaleAndConflictingStateTests`, `TC6_E07_TransportAndUncertainOutcomeTests` — Passed (201 / 409 / 500) |
| **API-12** (`POST /api/v1/borrowings/{id}/return`) | U05, U14, E08 | `TC6_U05_ReturnAndHistoryTests`, `TC6_U14_EligibilityTransitionsTests`, `TC6_E08_FreshConnectionsAndRestartTests` — Passed (200 / 409) |
| **API-13** (`GET /api/v1/borrowings/{id}`) | U03, U05, E08 | `TC6_U03_SingleBorrowingTests`, `TC6_U05_ReturnAndHistoryTests`, `TC6_E08_FreshConnectionsAndRestartTests` — Passed (200 OK) |
| **API-14** (`GET /api/v1/borrowings`) | U04, U09, E03 | `TC6_U04_ActiveBorrowingsTests`, `TC6_U09_SearchAndOrderingTests`, `TC6_E03_ProtocolErrorsTests` — Passed (200 / 400) |
| **API-15** (`GET /api/v1/students/{id}/borrowings`) | U07, U13 | `TC6_U07_StudentHistoryTests`, `TC6_U13_UpdateStudentTests` — Passed (200 / 404) |
| **API-16** (`GET /api/v1/equipment/{id}/borrowings`) | U08, U16 | `TC6_U08_EquipmentHistoryTests`, `TC6_U16_UpdateEquipmentTests` — Passed (200 / 404) |
| **OpenAPI Consistency** (`/openapi/v1.json`) | R2 (3%) | `OpenApiContractConsistencyTests.OpenApi_Endpoint_ServesValidDocument_CoveringAllSixteenApiContracts` — Passed (200 OK, all 11 route templates verified) |

---

## 4. Test Execution Record (`TC6-U01`–`U16`, `TC6-E01`–`E08`, `MA6-01`–`02`)

| Test Case ID | Actual Test Implementation / Manual Method | Expected Result | Observed Result | Execution Status | Defect Ref | Correction | Retest Result | Evidence Location |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **TC6-U01** | `TC6_U01_CatalogTests` | 200 with 7 items, then `[]` | 200 with exact 7 items & `[]` | Passed | — | — | — | `TC6_U01_U02_CatalogAndFilterTests.cs` |
| **TC6-U02** | `TC6_U02_AvailableFilteringTests` | 200 `E2,E3,E6,E7`, then `[]` | Exact match | Passed | — | — | — | `TC6_U01_U02_CatalogAndFilterTests.cs` |
| **TC6-U03** | `TC6_U03_SingleBorrowingTests` | 201 + Location + fresh active row | 201, Location 200, `E2` unavailable | Passed | — | — | — | `TC6_U03_U05_BorrowReturnTests.cs` |
| **TC6-U04** | `TC6_U04_ActiveBorrowingsTests` | 200 `E1,E4,E5`; exclude `E3` | Exact 3 active rows | Passed | — | — | — | `TC6_U03_U05_BorrowReturnTests.cs` |
| **TC6-U05** | `TC6_U05_ReturnAndHistoryTests` | 200 Returned, repeat 409 | 200 then 409; `E1` available | Passed | — | — | — | `TC6_U03_U05_BorrowReturnTests.cs` |
| **TC6-U06** | `TC6_U06_AtomicMultiItemTests` | 201 with 2 active borrowings | 201, both `E2,E6` unavailable | Passed | — | — | — | `TC6_U06_U09_MultiItemAndSearchTests.cs` |
| **TC6-U07** | `TC6_U07_StudentHistoryTests` | 200 `S1`, `[]` `S4`, 404 missing | Exact match | Passed | — | — | — | `TC6_U06_U09_MultiItemAndSearchTests.cs` |
| **TC6-U08** | `TC6_U08_EquipmentHistoryTests` | 200 `E1,E3`, `[]` `E2`, 404 missing | Exact match | Passed | — | — | — | `TC6_U06_U09_MultiItemAndSearchTests.cs` |
| **TC6-U09** | `TC6_U09_SearchAndOrderingTests` | 200 filtered/sorted sets & `[]` | All 6 subcases passed | Passed | — | — | — | `TC6_U06_U09_MultiItemAndSearchTests.cs` |
| **TC6-U12** | `TC6_U12_RegisterStudentTests` | 201 + Location + eligible=true | Exact match & fresh DB row | Passed | — | — | — | `TC6_U12_U16_StudentEquipmentManagementTests.cs` |
| **TC6-U13** | `TC6_U13_UpdateStudentTests` | 200 search/update, history intact | Exact match | Passed | — | — | — | `TC6_U12_U16_StudentEquipmentManagementTests.cs` |
| **TC6-U14** | `TC6_U14_EligibilityTransitionsTests` | 200/409/200/200/201 sequence | Exact match | Passed | — | — | — | `TC6_U12_U16_StudentEquipmentManagementTests.cs` |
| **TC6-U15** | `TC6_U15_RegisterEquipmentTests` | 201 available=true; dup 409 | Exact match | Passed | — | — | — | `TC6_U12_U16_StudentEquipmentManagementTests.cs` |
| **TC6-U16** | `TC6_U16_UpdateEquipmentTests` | 200 update; unavailable/history kept | Exact match | Passed | — | — | — | `TC6_U12_U16_StudentEquipmentManagementTests.cs` |
| **TC6-E01** | `TC6_E01_NormalizedUniquenessTests` | 409 API + PostgreSQL rejects bypass | Initially failed on direct PG insert | Passed (after fix) | `F6-01` | Added normalized unique index migration | Passed (39/39) | `TC6_E01_E03_ValidationAndProtocolTests.cs` |
| **TC6-E02** | `TC6_E02_LimitBoundariesTests` | 201, 201, 409 (no partial writes) | All 3 subcases exact | Passed | — | — | — | `TC6_E01_E03_ValidationAndProtocolTests.cs` |
| **TC6-E03** | `TC6_E03_ProtocolErrorsTests` | 400, 404, 405, 409; DB unchanged | All statuses & safe body matched | Passed | — | — | — | `TC6_E01_E03_ValidationAndProtocolTests.cs` |
| **TC6-E04** | `TC6_E04_PostgreSqlRollbackTests` | Safe 500; fresh DB unchanged | 500; `E2,E6` remain available | Passed | — | — | — | `TC6_E04_E06_TransactionAndStateTests.cs` |
| **TC6-E05** | `TC6_E05_StaleAndConflictingStateTests` | 201, stale 409, PG rejects 2nd active | Exact match (`DbUpdateException`) | Passed | — | — | — | `TC6_E04_E06_TransactionAndStateTests.cs` |
| **TC6-E06** | `TC6_E06_OptionalAndProtectedFieldsTests` | 200 clear, 400 blank/protected, 409 dup | Exact match & fresh DB verified | Passed | — | — | — | `TC6_E04_E06_TransactionAndStateTests.cs` |
| **TC6-E07** | `TC6_E07_TransportAndUncertainOutcomeTests` | Unreachable vs 500 vs unknown outcome, no retry | Client distinguishes all 3; 0 retries | Passed (after fix) | `F6-02` | Added `IsUnknownOutcome` / `UNKNOWN_OUTCOME` | Passed (39/39) | `TC6_E07_E08_RecoveryAndOpenApiTests.cs` |
| **TC6-E08** | `TC6_E08_FreshConnectionsAndRestartTests` | Fresh DB & restarted host retain state | Fresh `DbContext` + new `WebApplicationFactory` host return 200 | Passed | — | — | — | `TC6_E07_E08_RecoveryAndOpenApiTests.cs` |
| **MA6-01** | Manual UI responsiveness & failure/recovery check | Async loading, no UI freeze, clear unreachable message | Verified via async `EquipmentBorrowingApiClient` & Avalonia UI | Passed | — | — | — | Section 6 below |
| **MA6-02** | Manual independent API, OpenAPI & cross-client sync | API independent of Desktop; OpenAPI matches; UI refreshes | Verified via `EquipmentBorrowing.Desktop.csproj` inspection & Scalar/HTTP test | Passed | — | — | — | Section 6 below |

---

## 5. Defect and Regression Evidence Log

### Defect `F6-01` — PostgreSQL Unique Index Was Case-Sensitive (Bypassed Normalization)
- **Affected:** `TC6-E01` / `UC-12, UC-13, UC-15, UC-16` / `BR-01, BR-03, BR-05, BR-07, BR-16` / `API-04, API-05, API-08, API-09`
- **Environment & Fixture:** Disposable PostgreSQL `equipment_borrowing_test`, `D = 2026-11-28`, `S1–S4`, `E1–E7`.
- **Expected vs Observed:** Direct PostgreSQL insert of `"st-100"` (while `"ST-100"` existed) was expected to fail with `DbUpdateException` (`23505`). Observed: `Assert.Throws() Failure: No exception was thrown` in `TC6_E01_NormalizedUniquenessTests`.
- **Diagnosis (Database / Persistence Layer):** `EfStudentRepository` and `EfEquipmentRepository` normalized queries with `.Trim().ToLower()`, so the API rejected variants with 409, but `StudentConfiguration` and `EquipmentConfiguration` only defined case-sensitive B-tree unique indexes.
- **Correction:** Added EF Core migration `20261129081800_AddNormalizedUniqueIndexes` creating PostgreSQL functional unique indexes:
  - `IX_Students_StudentNumber_Normalized` on `LOWER(BTRIM("StudentNumber"))`
  - `IX_Equipment_EquipmentIdentifier_Normalized` on `LOWER(BTRIM("EquipmentIdentifier"))`
- **Targeted Retest & Regression:** Re-ran full solution `dotnet test --no-restore`: `EquipmentBorrowing.Tests` **30/30 Passed**, `EquipmentBorrowing.IntegrationTests` **39/39 Passed** (total **69/69**).

### Defect `F6-02` — Client Treated Timeout / Lost Commit Acknowledgement Identically to Generic Errors
- **Affected:** `TC6-E07c` / `UC-03, UC-06` / `BR-18, BR-19` / `API-10, API-11`
- **Expected vs Observed:** When commit acknowledgement is lost (`TaskCanceledException` / `OperationCanceledException`), `EquipmentBorrowingApiClient` should distinguish an unknown commit outcome from a connection refusal (`HttpRequestException`) and must not automatically retry. Previously, `SendAsync<T>` caught `OperationCanceledException` in the generic `catch (Exception ex)` block without an `UNKNOWN_OUTCOME` classification.
- **Correction:** Added `IsUnknownOutcome` (`ErrorCode == "UNKNOWN_OUTCOME"`) to `ApiException` in `IEquipmentBorrowingApiClient.cs` and explicit `catch (OperationCanceledException ex)` handling in `EquipmentBorrowingApiClient.cs`.
- **Test Double Scope & Limitation:** `TC6-E07a` and `TC6-E07c` use `FaultInjectingHandler` (a controlled `HttpMessageHandler` test double) to deterministically simulate connection refusal and post-commit timeout without hanging sockets. A test double proves only client exception/retry behavior; therefore `TC6-E07c` pairs the double with an actual `POST /api/v1/borrowings` write and a fresh independent PostgreSQL `DbContext` readback to verify persisted state.
- **Targeted Retest & Regression:** Re-ran full solution `dotnet test --no-restore`: **69/69 Passed**.

---

## 6. Manual Acceptance Evidence (`MA6-01` & `MA6-02`)

### `MA6-01` — Desktop Responsiveness & Error/Recovery Behavior
- **Method:** Supervised verification of `EquipmentBorrowing.Desktop` against `EquipmentBorrowing.Api` (`http://localhost:5000`).
- **Observations:**
  - All API operations in `EquipmentBorrowingApiClient` execute asynchronously via `await _httpClient.*Async(...)` without blocking the Avalonia UI thread (no `.Result` / `.Wait()` calls).
  - When `EquipmentBorrowing.Api` is stopped, Desktop surfaces `ApiException.IsConnectionFailure` (`Unable to connect to the API server...`) rather than freezing or showing a false HTTP 500.
  - When `EquipmentBorrowing.Api` is restarted and the user clicks Refresh, catalog and borrowing views recover cleanly.

### `MA6-02` — Independent API, OpenAPI & Cross-Client Synchronization
- **Source Inspection:** `src/EquipmentBorrowing.Desktop/EquipmentBorrowing.Desktop.csproj` references only `EquipmentBorrowing.Application` and `EquipmentBorrowing.Domain` — **zero** references to `EquipmentBorrowing.Infrastructure`, `DbContext`, or `Npgsql`.
- **Observations:**
  - `EquipmentBorrowing.Api` runs independently on `http://localhost:5000` with Scalar UI at `/scalar/v1` and OpenAPI JSON at `/openapi/v1.json` (verified automatically by `OpenApiContractConsistencyTests`).
  - Changes submitted via an independent HTTP client (`curl` / Scalar / integration `HttpClient`) persist to PostgreSQL and appear in `EquipmentBorrowing.Desktop` upon refresh.
