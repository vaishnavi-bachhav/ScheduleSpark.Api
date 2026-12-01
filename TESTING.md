# ScheduleSpark testing

This guide covers API unit/integration tests, browser system tests, and frontend static checks. Run tests only against local or dedicated test data. Never point a test run at the team's production MongoDB database.

## Test layers

| Layer | Location | What it covers |
| --- | --- | --- |
| Backend unit tests | `ScheduleSpark/ScheduleSpark.Api/ScheduleSpark.Api.Tests/Unit/` | Scheduling rules, conflicts, planning, draft behavior, imports, edits, and semester isolation using in-memory repositories |
| Backend integration tests | `ScheduleSpark/ScheduleSpark.Api/ScheduleSpark.Api.Tests/Integration/` | API routes, MongoDB persistence, seeded resources, imports, schedule edits, and semester data using a dedicated Mongo test database |
| Browser system tests | `course_scheduler/tests/system/` | Planner navigation/search, schedule generation/validation/editing, and valid/invalid import workflows with Playwright |
| Frontend unit tests | `course_scheduler/tests/unit/` | Assignment recommendation ranking, grouping, and schedule-rule scenarios via `npm run test:unit` |
| Frontend checks | `course_scheduler/` | `npm run lint` and production bundle compilation with `npm run build` |

The browser tests use a test-only authentication handler. They do not contact Google or require a real Google account. They start a local API and Vite server automatically; their fixture creates and deletes test resources in a dedicated `schedulespark_e2e` database.

## Backend tests

Use .NET SDK 10. Run these commands from `ScheduleSpark/ScheduleSpark.Api`:

```powershell
dotnet restore .\ScheduleSpark.sln
dotnet build .\ScheduleSpark.sln
dotnet test .\ScheduleSpark.sln
```

Unit tests do not need MongoDB. Integration tests need a MongoDB server and `SCHEDULESPARK_TEST_MONGODB_CONNECTION`. To start the Compose Mongo service, wait for it to be ready, set that variable to the local published port, and run the suite:

```powershell
.\scripts\test-with-compose.ps1
```

The script starts only the `mongo` Compose service and sets `SCHEDULESPARK_TEST_MONGODB_CONNECTION=mongodb://localhost:27017` for the test run. It does not shut MongoDB down afterward. When finished, stop the service from this directory with:

```powershell
docker compose down
```

For a MongoDB server already running on the machine:

```powershell
$env:SCHEDULESPARK_TEST_MONGODB_CONNECTION = 'mongodb://localhost:27017'
dotnet test .\ScheduleSpark.sln
```

Integration test hosts use a unique `schedulespark_test_*` database and drop that database when disposed. They do not use the regular `schedulespark` application database. If the variable is unset, integration tests report **Skipped**.

This repository's [`global.json`](global.json) selects Microsoft Testing Platform. If `dotnet test` cannot start its test runner in a restricted shell, run the compiled xUnit in-process runner directly:

```powershell
dotnet .\ScheduleSpark.Api.Tests\bin\Debug\net10.0\ScheduleSpark.Api.Tests.dll
```

For verbose output:

```powershell
dotnet .\ScheduleSpark.Api.Tests\bin\Debug\net10.0\ScheduleSpark.Api.Tests.dll -reporter verbose
```

Coverage can be generated as Cobertura XML with:

```powershell
dotnet test .\ScheduleSpark.Api.Tests\ScheduleSpark.Api.Tests.csproj --coverage --coverage-output-format cobertura
```

## Browser system tests

The system tests need Node.js/npm, Docker, and a disposable MongoDB server. They use database `schedulespark_e2e`; run them against an isolated container rather than any database with team or production data.

In terminal 1, start a disposable MongoDB container on port 27018:

```powershell
docker run --rm --name schedulespark-e2e-mongo -p 27018:27017 mongo:8
```

In terminal 2, from `course_scheduler`:

```powershell
npm ci
npx playwright install chromium
$env:SCHEDULESPARK_E2E_MONGODB_CONNECTION = 'mongodb://localhost:27018'
npm run test:e2e
```

Playwright starts the API on port 8081 and Vite on port 5173. The 12 browser cases are in:

- `tests/system/workspace.spec.js`
- `tests/system/schedule-generation.spec.js`
- `tests/system/import-center.spec.js`

The run produces an HTML report. Open it with:

```powershell
npm run test:e2e:report
```

Stop the disposable Mongo container with `Ctrl+C` in terminal 1. The `--rm` option removes that container when it stops.

## Frontend checks

From `course_scheduler`:

```powershell
npm ci
npm run lint
npm run test:unit
npm run build
```

## Test summary for this checkout

Latest verification (2026-12-01):

- **Backend solution build:** passed, 0 warnings and 0 errors.
- **Backend tests with Compose MongoDB:** 76 passed, 0 failed, including all 10 MongoDB integration tests (`.\scripts\test-with-compose.ps1`).
- **Playwright system tests:** 12 passed, 0 failed (latest user-reported `npm run test:e2e` run).
- **Frontend assignment recommendation tests:** 16 passed, 0 failed (`npm run test:unit`).
- **Frontend lint:** passed (`npm run lint`).
- **Frontend production build:** passed (`npm run build`).
- **Coverage percentage:** not measured in this verification.

The backend runner discovered 76 test cases total: all 76 passed in the Compose-backed run. The 12 browser tests cover workspace navigation and search, schedule generation, draft validation and saving, assignment edits, approved time blocks, and import validation.
