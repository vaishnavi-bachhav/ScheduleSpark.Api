# ScheduleSpark

ScheduleSpark is a course scheduling assistant for managing semester offerings and teaching resources, generating schedules, reviewing conflicts, and saving schedule drafts.

This repository contains the ASP.NET Core 10 API. The React 19 frontend is maintained in the separate [`course_scheduler` repository](https://github.com/yhshin316/course_scheduler). The two repositories are used together during local development and deployment.

```text
Browser → React/Vite frontend → ASP.NET Core API → MongoDB
                                  ↳ Google Identity Services sign-in
```

| Guide | What it covers |
| --- | --- |
| [DEPLOYMENT.md](DEPLOYMENT.md) | Deploy the frontend and API to Google Cloud Run with MongoDB Atlas |
| [TESTING.md](TESTING.md) | Backend and browser tests, safe test data, and current test results |
| [Frontend README](https://github.com/yhshin316/course_scheduler/blob/main/README.md) | Frontend setup and commands |

The API provides semester planning, course and resource management, CSV/Excel import validation, schedule generation and editing, conflict validation, and saved draft/version history.

## Backend API

The API uses MongoDB for persistent scheduling data and validates Google Sign-In ID tokens before issuing ScheduleSpark session tokens.

## Requirements

- .NET 10 SDK for local development (see `ScheduleSpark.Api.csproj`)
- MongoDB 8, either installed locally or started with Docker Compose
- Docker Desktop / Docker Engine for the containerized setup
- Google Cloud OAuth 2.0 Web application client ID

## Google Sign-In setup

ScheduleSpark uses Google Identity Services in the browser to obtain an ID token. The API validates the token signature, issuer, expiry, and audience using `Google.Apis.Auth`; the browser never supplies trusted profile data. The API then issues its own short-lived JWT. No Google client secret is used or stored by this flow. Google documents the server-side validation checks and recommends using an official client library: [Verify Google ID tokens](https://developers.google.com/identity/gsi/web/guides/verify-google-id-token).

1. In [Google Cloud Console](https://console.cloud.google.com/), create or select a project.
2. Configure the OAuth consent screen (Google Auth Platform → Branding/Audience). For local development, add test users if the app remains in Testing mode.
3. Create an OAuth Client ID with application type **Web application**. This sign-in flow does not need an authorized redirect URI because it uses a JavaScript callback.
4. Add the Vite origin under **Authorized JavaScript origins**. For the default dev server, add `http://localhost:5173` (and `http://127.0.0.1:5173` if used). Google recommends adding localhost origins with the exact port for development: [Client ID setup](https://developers.google.com/identity/gsi/web/guides/get-google-api-clientid).
5. Copy the Web client ID to `course_scheduler/.env.local` as `VITE_GOOGLE_CLIENT_ID`. Copy the same value to the API configuration as `Google__ClientId`.

Set API configuration in the shell/environment that runs the API (keep signing material out of source control):

```sh
export Google__ClientId='your-web-client-id.apps.googleusercontent.com'
export Session__SigningKey="$(openssl rand -base64 48)"
export Session__Issuer='ScheduleSpark'
export Session__Audience='ScheduleSpark.Web'
export FrontendOrigins__0='http://localhost:5173'
export FrontendOrigins__1='https://localhost:5173'
```

For Windows PowerShell, use environment variables with the same names. The signing key must contain at least 32 bytes. Access tokens expire after 30 minutes by default (configurable with `Session__AccessTokenMinutes`, clamped to 5–60 minutes). The frontend stores only the ScheduleSpark access token; it does not persist Google's ID token. Logout clears that app token. Do not use the development HTTP API beyond localhost; deploy behind HTTPS and set `VITE_API_BASE_URL`, `FrontendOrigins`, and Google authorized JavaScript origins to the real HTTPS site origin. No redirect URI is required for the callback flow. Configure a production consent screen and verify the OAuth app before public launch.

User documents are stored in MongoDB's `users` collection with `GoogleSubjectId`, `Email`, `EmailVerified`, `Name`, `ProfilePicture`, `CreatedAt`, and `LastLoginAt`. Startup creates a unique index on `GoogleSubjectId`; login upserts by that stable identifier and refreshes profile/login fields.

### Local development

Copy `.env.example` to `.env.local` in `course_scheduler`, fill in the Web client ID, and run Vite at `http://localhost:5173`. Start the API using the HTTPS launch profile (`https://localhost:52141`) and trust the ASP.NET development certificate with `dotnet dev-certs https --trust`. Start MongoDB as described above and set the API environment variables before `dotnet run`. `https://localhost:52141` is the default frontend API URL; set `VITE_API_BASE_URL` if your API uses a different URL. For Docker's HTTP-only local API, explicitly set `VITE_API_BASE_URL=http://localhost:8080` and do not expose that setup publicly.

### Authentication tests

Backend authentication tests use test handlers and do not need a real Google account. For backend and browser test commands, test data isolation, and the current test summary, see the [testing guide](TESTING.md).

## Quick start with Docker Compose

From this directory (`ScheduleSpark/ScheduleSpark.Api`), set auth configuration first:

```sh
export GOOGLE_CLIENT_ID='your-web-client-id.apps.googleusercontent.com'
export SESSION_SIGNING_KEY="$(openssl rand -base64 48)"
docker compose up --build
```

This starts MongoDB and the API. MongoDB is exposed on port `27017`; the API is exposed at `http://localhost:8080`.

- Swagger UI: <http://localhost:8080/swagger>
- Health check: <http://localhost:8080/health>

Stop the services with `Ctrl+C`, or run `docker compose down` in another terminal. The named `schedulespark-data` volume keeps MongoDB data when containers stop. Removing that volume with `docker compose down -v` permanently deletes the saved local database.

Configure the frontend to use this API by setting `VITE_API_BASE_URL=http://localhost:8080` in `course_scheduler/.env.local`, then restart the frontend dev server. See the [frontend README](../../course_scheduler/README.md).

## Run locally without Docker

Start a MongoDB server on `localhost:27017`, then from this directory run:

```sh
dotnet restore
dotnet run
```

The checked-in .NET launch profile listens on `https://localhost:52141` and `http://localhost:52142`. Open Swagger at <http://localhost:52142/swagger> or <https://localhost:52141/swagger>. If using the HTTPS URL from the frontend, trust the local ASP.NET Core development certificate or use the HTTP URL instead.

The default database settings are:

| Setting | Default |
| --- | --- |
| MongoDB connection | `mongodb://localhost:27017` |
| Database name | `schedulespark` |

Override settings with ASP.NET Core configuration environment variables when needed:

```text
MongoDb__ConnectionString=mongodb://localhost:27017
MongoDb__DatabaseName=schedulespark
```

For a fixed local HTTP port instead of the launch profile, set `ASPNETCORE_URLS` to `http://localhost:8080` and run without the profile. For example, in PowerShell:

```powershell
$env:ASPNETCORE_URLS = 'http://localhost:8080'
dotnet run --no-launch-profile
```

In that setup, use `http://localhost:8080` as `VITE_API_BASE_URL` in the frontend.

## Build

```sh
dotnet build ScheduleSpark.sln
```

To run the API project explicitly from this directory, use `dotnet run --project ScheduleSpark.Api.csproj` after configuring the Google client ID and session signing key described above.

## Startup data

At startup, `DatabaseSeeder` creates or updates the sample Fall 2026 offerings and rooms, inserts missing default constraints, and migrates two legacy constraint names. It seeds 14 synthetic instructors using only the seeded course list and approved university time blocks. Seeded instructor profiles are matched by their synthetic names or email addresses; other instructor profiles are preserved. Approved schedule blocks are managed separately; configure them in the frontend under **Planning Workspace → University Blocks** before saving instructor availability or generating a schedule.

The seed records are sample data for development and demonstration. Review or remove sample data before using a production database. Keep production connection strings and credentials out of source control, and use a dedicated MongoDB database for each environment.

## API overview

All endpoints are available from Swagger at `/swagger`.

### Planning and imports

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/planning/semesters` | List semesters |
| `POST` | `/api/planning/semesters` | Create a semester and optionally copy selected settings |
| `DELETE` | `/api/planning/semesters/{name}` | Delete a semester and selected associated data |
| `GET` | `/api/planning/workspace/{semester}` | Load semester offerings, resources, constraints, and block settings |
| `GET` | `/api/courses/catalog` | List reusable course catalog entries |
| `POST` | `/api/courses/catalog` | Add a course to the reusable course catalog |
| `PUT` | `/api/courses/catalog/{courseCode}` | Update a course catalog entry |
| `POST` | `/api/planning/offerings` | Add an offering |
| `PUT` | `/api/planning/blocks/{semester}` | Save approved scheduling blocks |
| `PUT` | `/api/planning/instructors/{instructorId}/availability/{semester}` | Save instructor availability |
| `PUT` | `/api/planning/rooms/{roomId}/availability/{semester}` | Save room availability |
| `POST` | `/api/planning/import/preview` | Validate uploaded CSV or Excel files without importing |
| `POST` | `/api/planning/import/confirm` | Confirm a validated import batch |

### Instructors, rooms, and constraints

Resources use the `/api` prefix:

- `/api/instructors` — list, create, retrieve, update, and delete instructors.
- `/api/rooms` — list, create, retrieve, update, and delete rooms.
- `/api/constraints` — list, create, update, and delete scheduling constraints.

Use `GET`, `POST`, and `PUT` on each collection or resource as appropriate; `DELETE /api/{instructors|rooms|constraints}/{id}` removes a resource.

### Schedules and drafts

| Method | Path | Purpose |
| --- | --- | --- |
| `POST` | `/api/schedules/generate` | Generate a draft from the supplied offering IDs |
| `POST` | `/api/schedules/validate` | Validate draft assignments and return conflicts |
| `PUT` | `/api/schedules/drafts/{draftId}/sections/{courseCode}` | Edit a course assignment in a draft |
| `GET` | `/api/schedules/drafts` | List saved drafts |
| `GET` | `/api/schedules/drafts/{id}` | Retrieve a saved draft |
| `POST` | `/api/schedules/drafts` | Save a draft |
| `DELETE` | `/api/schedules/drafts/{id}` | Delete a draft |
| `POST` | `/api/schedules/drafts/{id}/duplicate` | Duplicate a draft |
| `GET` | `/api/schedules/drafts/{id}/versions` | List draft versions |
| `POST` | `/api/schedules/drafts/{id}/versions/{versionNumber}/restore` | Restore a saved version |

### Health

`GET /health` returns a small JSON status response to confirm that the API process is running. Swagger is available at `/swagger` in the current application configuration.

For example, generate a draft by sending `POST /api/schedules/generate` with JSON shaped like this (replace the IDs with offering IDs returned by the workspace endpoint):

```json
{
  "semester": "Fall 2026",
  "offeringIds": ["offering-id-1", "offering-id-2"]
}
```

## Troubleshooting

- **MongoDB connection failure on startup:** confirm MongoDB is listening at the configured connection string. With Compose, check `docker compose ps` and the API logs with `docker compose logs api`.
- **Frontend cannot reach the API:** set `VITE_API_BASE_URL` to the API origin, including scheme and port, then restart Vite. Make sure that exact frontend origin is included in the API's `FrontendOrigins` configuration.
- **Google sign-in is unavailable:** verify that `VITE_GOOGLE_CLIENT_ID` and `Google__ClientId` contain the same Web application client ID and that the frontend origin exactly matches an authorized JavaScript origin in Google Cloud Console.
- **Availability says a block is disabled or unapproved:** enable and save that block for the selected semester in the Planning Workspace before saving availability.
- **Swagger is unavailable:** check the API's actual listening URL in its startup output or the configured launch profile.
