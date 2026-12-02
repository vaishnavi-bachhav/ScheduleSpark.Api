# deploy-backend.ps1 (place inside ScheduleSpark.Api)
$ErrorActionPreference = "Stop"

$ProjectDir = $PSScriptRoot
$DockerfilePath = Join-Path $ProjectDir "Dockerfile"

$ProjectId = "coursescheduler-515701"
$Region = "us-central1"
$ServiceName = "schedulespark-api"
$RepoName = "schedulespark"
$ImageUri = "$Region-docker.pkg.dev/$ProjectId/$RepoName/${ServiceName}:latest"

$GoogleClientId = "463732376341-rmlq0l83v6vhfqdo815vnrkpckcv7g3n.apps.googleusercontent.com"
$FrontendOrigin = "https://course-scheduler-463732376341.us-central1.run.app"
$MongoDbConnectionString = "mongodb+srv://yhshin316_db_user:hyFvBD8Za2NtMjAg@cluster0.jjg5ubu.mongodb.net/schedulespark?retryWrites=true&w=majority"
$MongoDbDatabaseName = "schedulespark"

if ([string]::IsNullOrWhiteSpace($env:SESSION_SIGNING_KEY)) {
  throw "Set SESSION_SIGNING_KEY first, e.g.: `$env:SESSION_SIGNING_KEY = [Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Maximum 256 }))"
}

gcloud config set project $ProjectId
gcloud auth configure-docker "$Region-docker.pkg.dev" --quiet

docker build --platform linux/amd64 -f $DockerfilePath -t $ImageUri $ProjectDir
docker push $ImageUri

# Escape '&' with '^' for gcloud --set-env-vars
# $EscapedMongoUri = $MongoDbConnectionString -replace '&', '^&'
$EscapedMongoUri = $MongoDbConnectionString
$EnvVars = "ASPNETCORE_ENVIRONMENT=Production,Google__ClientId=$GoogleClientId,Session__SigningKey=$($env:SESSION_SIGNING_KEY),Session__Issuer=ScheduleSpark,Session__Audience=ScheduleSpark.Web,Session__AccessTokenMinutes=30,FrontendOrigins__0=$FrontendOrigin,FrontendOrigins__1=http://localhost:5173,MongoDb__ConnectionString=$EscapedMongoUri,MongoDb__DatabaseName=$MongoDbDatabaseName"

gcloud run deploy $ServiceName `
  --image=$ImageUri `
  --region=$Region `
  --platform=managed `
  --allow-unauthenticated `
  --port=8080 `
  --set-env-vars="$EnvVars"

Invoke-RestMethod -Uri "https://schedulespark-api-463732376341.us-central1.run.app/health"