# ScheduleSpark testing

## Tools

- .NET SDK 10.0.400; test target `net10.0`.
- xUnit.net v3, package `xunit.v3` 4.0.3 (MTP v2 build), with `xunit.runner.visualstudio` 4.0.1 and the xUnit in-process runner 4.0.3.
- `Microsoft.NET.Test.Sdk` 18.12.0 and `Microsoft.AspNetCore.Mvc.Testing` 10.0.10.
- Microsoft Testing Platform Code Coverage 18.12.0.
- Integration tests use the real MongoDB driver and a dedicated database per test host. They do not use Testcontainers.
- The React app currently has no Playwright dependency or browser test setup.

The repository's [global.json](../global.json) selects Microsoft Testing Platform for `dotnet test`. MTP v2 uses its own command-line switches; the VSTest `--logger` and `--collect:"XPlat Code Coverage"` switches are not supported in this mode. Use the commands below instead.

## Commands

From the API solution directory:

```powershell
dotnet restore .\ScheduleSpark.sln
dotnet build .\ScheduleSpark.sln
dotnet test .\ScheduleSpark.sln
dotnet test .\ScheduleSpark.Api.Tests\ScheduleSpark.Api.Tests.csproj --coverage --coverage-output-format cobertura
```

To display the verbose xUnit runner output directly:

```powershell
dotnet .\ScheduleSpark.Api.Tests\bin\Debug\net10.0\ScheduleSpark.Api.Tests.dll -reporter verbose
```

Coverage output is written under `ScheduleSpark.Api.Tests\TestResults` as Cobertura XML. The `dotnet test` MTP runner requires local process communication; in locked-down environments, run it in a shell that permits the test runner's named-pipe IPC.

## MongoDB integration tests

The API container uses `mongodb://mongo:27017` because `mongo` is its Compose service name. Tests run by `dotnet test` on the host use the published port instead: `mongodb://localhost:27017`.

Start the Compose Mongo service, wait for its ping to succeed, set `SCHEDULESPARK_TEST_MONGODB_CONNECTION` for the test process, and run the suite with:

```powershell
.\scripts\test-with-compose.ps1
```

To set the variable manually when MongoDB is already running:

```powershell
$env:SCHEDULESPARK_TEST_MONGODB_CONNECTION = 'mongodb://localhost:27017'
dotnet test .\ScheduleSpark.sln
```

Each test host generates a unique `schedulespark_test_*` database name, replaces production auth only inside the test host with an authenticated test handler, and drops its database when disposed. The Compose Mongo instance is shared with the local development stack, but test code only connects to its unique test database and never uses the application's `schedulespark` database. If the environment variable is missing or MongoDB cannot be reached, each integration test is reported as **Skipped** with the reason. The API seeder runs on host startup against this unique test database.

## Test conventions

- Test names use `MethodUnderTest_ExpectedBehavior`; milestone mappings use `DisplayName` labels such as `UT-01` and `IT-01`.
- Unit tests use Arrange–Act–Assert and in-memory repository implementations. They do not connect to MongoDB.
- Integration tests exercise HTTP routes through `WebApplicationFactory` and the configured test MongoDB instance.
- Test authentication is registered only by `CustomWebApplicationFactory`; production Google authentication is unchanged.

## Results for this checkout

- Solution restore and build: passed; build reported zero warnings and zero errors.
- Unit tests: 31 passed.
- Mongo integration tests: 10 skipped because `SCHEDULESPARK_TEST_MONGODB_CONNECTION` was not configured in this environment. They compiled and were discovered; no Mongo-backed API behavior is claimed as verified here.
- Frontend system tests: 0; pending. The React package has no Playwright setup, and a UI test-auth workflow is not configured.
- Multi-meeting tests: pending. The current checked-out API model still stores one `Day` and `TimeBlock` on `ScheduledSection`; there is no `MeetingPattern` collection or meeting-frequency field. Generation, validation, editing, and the React calendar need those production changes before the requested one/two/three-day tests can be written against real behavior.
- Coverage: generated Cobertura report; total API line coverage was 25.47% and branch coverage was 35.57%. Mongo-backed behavior remains unmeasured while those tests skip.

## Milestone traceability

| Milestone ID | Test ID | Implemented test class | Status in this checkout |
| --- | --- | --- | --- |
| UT-01 | UT-01 | `Unit.PlanningServiceTests` | Passed |
| UT-02 | UT-02 | `Unit.PlanningServiceTests` | Passed (missing code and title) |
| UT-03 | UT-03 | `Unit.PlanningServiceTests` | Passed |
| UT-04 | UT-04 | `Unit.ConflictServiceTests` | Passed |
| UT-05 | UT-05 | `Unit.ConflictServiceTests` | Passed |
| UT-06 | UT-06 | `Unit.SchedulingServiceTests` | Passed |
| UT-07 | UT-07 | `Unit.SchedulingServiceTests` | Passed (qualified and unqualified instructor cases) |
| UT-08 | UT-08 | `Unit.DraftServiceTests` | Passed |
| UT-09 | UT-09 | `Unit.DraftServiceTests` | Passed |
| UT-10 | UT-10 | `Unit.DraftServiceTests` | Passed |
| IT-01 | IT-01 | `Integration.PlanningApiTests` | Skipped: dedicated MongoDB not configured |
| IT-02 | IT-02 | `Integration.PlanningApiTests` | Skipped: dedicated MongoDB not configured |
| IT-03 | IT-03 | `Integration.SchedulingApiTests` | Skipped: dedicated MongoDB not configured |
| IT-04 | IT-04 | `Integration.SchedulingApiTests` | Skipped: dedicated MongoDB not configured |
| IT-05 | IT-05 | `Integration.DraftApiTests` | Skipped: dedicated MongoDB not configured |
| IT-06 | IT-06 | `Integration.DraftApiTests` | Skipped: dedicated MongoDB not configured |
| IT-07 | IT-07 | `Integration.DatabaseSeederTests` | Skipped: dedicated MongoDB not configured |
| ST-01 | ST-01 | — | Pending: Playwright and test UI authentication setup are absent |
| ST-02 | ST-02 | — | Pending: Playwright and test UI authentication setup are absent |
| ST-03 | ST-03 | — | Pending: Playwright and test UI authentication setup are absent |
| ST-04 | ST-04 | — | Pending: Playwright and test UI authentication setup are absent |
| ST-05 | ST-05 | — | Pending: Playwright and test UI authentication setup are absent |
| ST-06 | ST-06 | — | Pending: Playwright and test UI authentication setup are absent |

Additional unit coverage covers room/instructor overlap and availability, invalid and disabled schedule blocks, capacity, room type, room equipment, instructor qualification and load, missing course/room records, schedule edits, CSV required-column validation, CSV aliases, duplicate instructor emails, import insert/update, and semester-scoped availability.
