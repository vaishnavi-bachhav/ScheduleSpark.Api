# Deploy ScheduleSpark to Google Cloud

1. `schedulespark-api`: ASP.NET Core API.
2. `schedulespark-web`: React site served by Nginx.

MongoDB runs in MongoDB Atlas. Do not run the local Docker Compose MongoDB service as the production database: Cloud Run containers can stop and restart, so a database stored only inside a container is not durable. Google Cloud describes Cloud Run as an image-based service and requires the container to listen on its configured port ([Cloud Run deployment](https://cloud.google.com/run/docs/deploying), [container contract](https://cloud.google.com/run/docs/container-contract)).

> This guide deploys a capstone/demo environment. For a real production environment, restrict Atlas network access to a fixed Cloud Run egress IP or private connection; do not leave Atlas open to all IPs.

## 1. Prepare the workspace

The application has a frontend repository and a separate API repository. Put them in this layout so the commands below can locate both projects:

```text
<workspace-folder>/
├── course_scheduler/             # frontend repository
└── ScheduleSpark/
    └── ScheduleSpark.Api/        # API repository (this guide is here)
```

If you are starting from an empty folder, clone the repositories into these paths:

```powershell
git clone https://github.com/yhshin316/course_scheduler.git .\course_scheduler
New-Item -ItemType Directory -Force .\ScheduleSpark | Out-Null
git clone https://github.com/vaishnavi-bachhav/ScheduleSpark.Api.git .\ScheduleSpark\ScheduleSpark.Api
```

If you already have both folders, keep using them. In the next step, open PowerShell in `<workspace-folder>`—the folder that contains both `course_scheduler` and `ScheduleSpark`.

## What you need

- Access to the ScheduleSpark repository.
- A Google Cloud project with billing enabled and permission to enable APIs, create Artifact Registry repositories, deploy Cloud Run services, and use Secret Manager.
- Google Cloud CLI (`gcloud`) and Docker Desktop installed and running.
- A MongoDB Atlas account and a MongoDB database user.
- A Google OAuth 2.0 **Web application** client ID.

The API's runtime service account needs permission to read the secrets it uses. Google recommends Secret Manager for secrets and documents the `Secret Manager Secret Accessor` role ([Cloud Run secrets](https://cloud.google.com/run/docs/configuring/secrets)).

## 2. Set up Google Cloud

Open PowerShell in the repository root. Replace the project ID with your team's Google Cloud project ID. Choose one region and use it for both Cloud Run services and Artifact Registry.

```powershell
$PROJECT_ID = 'your-google-cloud-project-id'
$REGION = 'us-east1'
$REPOSITORY = 'schedulespark'
$API_SERVICE = 'schedulespark-api'
$WEB_SERVICE = 'schedulespark-web'

gcloud auth login
gcloud config set project $PROJECT_ID
gcloud services enable run.googleapis.com artifactregistry.googleapis.com secretmanager.googleapis.com

gcloud artifacts repositories create $REPOSITORY `
  --repository-format=docker `
  --location=$REGION `
  --description='ScheduleSpark application images'

gcloud auth configure-docker "$REGION-docker.pkg.dev"
```

If the Artifact Registry repository already exists, skip the `repositories create` command. Cloud Run can deploy images from Artifact Registry, and Docker uses `gcloud auth configure-docker` to authenticate to the registry ([push and pull images](https://cloud.google.com/artifact-registry/docs/docker/store-docker-container-images)).

## 3. Create a MongoDB Atlas database

1. In Atlas, create a cluster in a Google Cloud region near `$REGION` when available.
2. Create a database user for ScheduleSpark. Grant only the `readWrite` role on the `schedulespark` database. Do not reuse your Atlas administrator account.
3. In **Network Access**, add an IP access list entry.
   - For a short-lived class/demo deployment, you can use `0.0.0.0/0` so Cloud Run's dynamic egress can reach Atlas. Use a strong database password and remove this entry after the demo.
   - For production, configure Cloud Run to route all egress through a VPC and Cloud NAT with a reserved static IP, then allowlist that IP in Atlas. Google documents this in [Cloud Run static outbound IP](https://cloud.google.com/run/docs/configuring/static-outbound-ip). Atlas warns that `0.0.0.0/0` allows connections from anywhere ([Atlas IP access lists](https://www.mongodb.com/docs/atlas/security/ip-access-list/)).
4. In Atlas, select **Connect → Drivers** and copy the SRV connection string. Replace the username/password placeholders and set the database path to `schedulespark`, for example:

   ```text
   mongodb+srv://<db-user>:<encoded-password>@<cluster-host>/schedulespark?retryWrites=true&w=majority
   ```

   URL-encode special characters in the password. Keep the full URI private.

## 4. Create the Google Sign-In client and secrets

Create an OAuth client in Google Cloud Console under **Google Auth Platform → Clients**. Select **Web application**. You will add the deployed website URL as an Authorized JavaScript origin in Step 7. This sign-in flow uses a browser callback and does not need an authorized redirect URI. Google requires the exact site origin in **Authorized JavaScript origins** ([Google Identity Services client setup](https://developers.google.com/identity/gsi/web/guides/get-google-api-clientid)).

Copy the Web client ID. The same value is passed to the API as `Google__ClientId` and compiled into the frontend as `VITE_GOOGLE_CLIENT_ID`. The client ID is visible to browsers; do not put a client secret in the frontend.

Generate a random API signing key in PowerShell:

```powershell
$keyBytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($keyBytes)
$SESSION_SIGNING_KEY = [Convert]::ToBase64String($keyBytes)
$rng.Dispose()
```

In Google Cloud Console, open **Security → Secret Manager → Create secret** and create these two secrets:

| Secret name | Secret value |
| --- | --- |
| `schedulespark-mongodb-uri` | The complete Atlas connection string from Step 3 |
| `schedulespark-session-signing-key` | The value of `$SESSION_SIGNING_KEY` |

Do not paste secrets into source files, Docker build arguments, or Git. Docker build arguments are only used for public frontend configuration in this guide.

Creating a Secret Manager secret with a value creates its first version. The deploy command below pins Cloud Run to version `1`; if you rotate a value later, add a secret version and deploy a new Cloud Run revision referencing that version.

Create a dedicated service account for the API and grant it access to these two secrets:

```powershell
$RUNTIME_ACCOUNT = 'schedulespark-api-runtime'
gcloud iam service-accounts create $RUNTIME_ACCOUNT --display-name='ScheduleSpark API runtime'
$RUNTIME_SA = "$RUNTIME_ACCOUNT@$PROJECT_ID.iam.gserviceaccount.com"

gcloud secrets add-iam-policy-binding schedulespark-mongodb-uri `
  --member="serviceAccount:$RUNTIME_SA" `
  --role='roles/secretmanager.secretAccessor'

gcloud secrets add-iam-policy-binding schedulespark-session-signing-key `
  --member="serviceAccount:$RUNTIME_SA" `
  --role='roles/secretmanager.secretAccessor'
```

## 5. Build and deploy the API

In the same PowerShell window, set the Web client ID from Step 4, then build and push the API image:

```powershell
$GOOGLE_CLIENT_ID = 'your-web-client-id.apps.googleusercontent.com'
$TAG = Get-Date -Format 'yyyyMMdd-HHmmss'
$API_IMAGE = "$REGION-docker.pkg.dev/$PROJECT_ID/$REPOSITORY/api:$TAG"

Set-Location .\ScheduleSpark\ScheduleSpark.Api
docker build -t $API_IMAGE .
docker push $API_IMAGE
```

Deploy the API. Its first CORS origin is a temporary placeholder; Step 7 replaces it with the actual frontend URL.

```powershell
gcloud run deploy $API_SERVICE `
  --image $API_IMAGE `
  --region $REGION `
  --allow-unauthenticated `
  --port 8080 `
  --memory 1Gi `
  --max 3 `
  --service-account $RUNTIME_SA `
  --set-env-vars="MongoDb__DatabaseName=schedulespark,Google__ClientId=$GOOGLE_CLIENT_ID,Session__Issuer=ScheduleSpark,Session__Audience=ScheduleSpark.Web,FrontendOrigins__0=https://placeholder.invalid" `
  --set-secrets="MongoDb__ConnectionString=schedulespark-mongodb-uri:1,Session__SigningKey=schedulespark-session-signing-key:1"

$API_URL = gcloud run services describe $API_SERVICE --region $REGION --format='value(status.url)'
Write-Host "API URL: $API_URL"
Invoke-RestMethod "$API_URL/health"
```

The health request should return a JSON status with `"status":"ok"`. The API container listens on port 8080. Cloud Run terminates HTTPS at its edge and forwards requests to the container over HTTP; the container must listen on `0.0.0.0` at the configured port ([Cloud Run container contract](https://cloud.google.com/run/docs/container-contract)).

`--allow-unauthenticated` allows browsers to reach the API service. ScheduleSpark itself still requires its application session token for protected API endpoints; the Google login endpoint is used to obtain that token.

## 6. Build and deploy the frontend

The Vite API URL and Google client ID are public configuration embedded into the website bundle at build time. The repository's frontend Dockerfile accepts these as build arguments. Build from `course_scheduler`:

```powershell
Set-Location ..\..\course_scheduler
$WEB_IMAGE = "$REGION-docker.pkg.dev/$PROJECT_ID/$REPOSITORY/web:$TAG"

docker build `
  --build-arg "VITE_API_BASE_URL=$API_URL" `
  --build-arg "VITE_GOOGLE_CLIENT_ID=$GOOGLE_CLIENT_ID" `
  -t $WEB_IMAGE .
docker push $WEB_IMAGE

gcloud run deploy $WEB_SERVICE `
  --image $WEB_IMAGE `
  --region $REGION `
  --allow-unauthenticated `
  --port 8080 `
  --max 3

$WEB_URL = gcloud run services describe $WEB_SERVICE --region $REGION --format='value(status.url)'
Write-Host "Website URL: $WEB_URL"
```

## 7. Connect the website to the API

Set the API's CORS allowlist to the exact Cloud Run website origin:

```powershell
gcloud run services update $API_SERVICE `
  --region $REGION `
  --update-env-vars="FrontendOrigins__0=$WEB_URL"
```

Then return to the OAuth client in Google Cloud Console and add `$WEB_URL` under **Authorized JavaScript origins**. Enter only the origin, with `https://` and no trailing path. Save the client. If the OAuth app is still in **Testing** mode, add your teammate's Google account as a test user on the Google Auth Platform audience page.

## 8. Verify the deployment

1. Open `$WEB_URL` in a browser.
2. Sign in with a Google account allowed by the OAuth app's audience/consent settings.
3. Confirm the Fall 2026 sample offerings load in the Planning Workspace.
4. Open **Instructors**, **Rooms**, and **University Blocks**. Confirm the seeded records are visible and approved blocks are enabled.
5. Generate a one-course schedule, validate it, and save a draft.
6. Check the API health endpoint at `$API_URL/health` and the API documentation at `$API_URL/swagger`.

## Updating a deployment

Run the image build/push/deploy steps again with a new `$TAG`. Keep the same service names and region. For a frontend-only change, rebuild the frontend image; for API changes, rebuild the API image. Use Cloud Run's revision history to inspect or roll back a bad deployment. Cloud Run creates a new revision when service configuration changes ([Cloud Run deployments](https://cloud.google.com/run/docs/deploying)).

## Troubleshooting

| Symptom | Check |
| --- | --- |
| API revision will not start | Open Cloud Run → `schedulespark-api` → **Logs**. Check that both secrets exist, the runtime service account has Secret Accessor on them, and `Session__SigningKey` is at least 32 bytes. |
| `/health` works but planning requests fail | Confirm Atlas is running, its network access list allows the API, and `schedulespark-mongodb-uri` has a valid URI and database user. |
| Browser reports a CORS error | `FrontendOrigins__0` must exactly equal `$WEB_URL`. Redeploy the API after changing it. |
| Google Sign-In reports an origin/client error | Ensure the same Web client ID is used in the frontend and API, and the exact `$WEB_URL` is listed as an Authorized JavaScript origin. |
| Website loads but calls `localhost` | Rebuild the frontend image with the deployed `$API_URL` as `VITE_API_BASE_URL`; changing a Cloud Run runtime variable cannot rewrite a Vite bundle that was already built. |
| Image push is denied | Re-run `gcloud auth configure-docker "$REGION-docker.pkg.dev"` and confirm the selected Google Cloud project and Artifact Registry region. |

## Remove demo resources

To stop incurring Cloud Run or Atlas costs after a demo, delete or pause the Cloud Run services and Atlas cluster in their consoles. Delete the Artifact Registry repository and Secret Manager secrets only if the team no longer needs them. Check the current Google Cloud and Atlas pricing before creating paid resources.
