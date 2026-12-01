# Backend test guide

This project contains the ScheduleSpark API unit and MongoDB integration tests. For the full testing guide, browser test instructions, and coverage commands, see the API repository [TESTING.md](../TESTING.md).

## Run backend tests

Run these commands from `ScheduleSpark/ScheduleSpark.Api`:

```powershell
dotnet restore .\ScheduleSpark.sln
dotnet build .\ScheduleSpark.sln
dotnet test .\ScheduleSpark.sln
```

Unit tests do not require MongoDB. Integration tests require a dedicated database connection in `SCHEDULESPARK_TEST_MONGODB_CONNECTION`; if it is unset, those tests are skipped. The full testing guide explains how to start the test database safely.

## Latest test summary

Latest verification (2026-12-01):

- **Backend solution build:** passed with 0 warnings and 0 errors.
- **Backend tests with Compose MongoDB:** 76 passed, 0 failed, including all 10 MongoDB integration tests (`.\scripts\test-with-compose.ps1`).
- **Browser system tests:** 12 passed, 0 failed in the latest user-reported `npm run test:e2e` run. These tests are maintained in the frontend repository and are separate from this backend test assembly.
- **Backend coverage:** not measured in this verification.

The backend test assembly discovered 76 cases: all 76 passed in the Compose-backed run.
