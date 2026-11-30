$ErrorActionPreference = 'Stop'

$testMongoConnection = 'mongodb://localhost:27017'
$maxAttempts = 30
$previousGoogleClientId = $env:GOOGLE_CLIENT_ID
$previousSessionSigningKey = $env:SESSION_SIGNING_KEY

try {
    # Compose interpolates required API values even when only its Mongo service is requested.
    # These placeholders are used only while resolving the Compose file; the API service is not started.
    if ([string]::IsNullOrWhiteSpace($env:GOOGLE_CLIENT_ID)) { $env:GOOGLE_CLIENT_ID = 'test-placeholder-not-used' }
    if ([string]::IsNullOrWhiteSpace($env:SESSION_SIGNING_KEY)) { $env:SESSION_SIGNING_KEY = 'test-only-placeholder-signing-key-not-used-by-mongo' }

    docker compose up -d mongo
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not start the MongoDB Compose service. Make sure Docker Desktop is running.'
    }

    $mongoReady = $false
    for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
        $pingResult = docker compose exec -T mongo mongosh --quiet --eval 'db.adminCommand("ping").ok' 2>$null
        if ($LASTEXITCODE -eq 0 -and (($pingResult | Out-String).Trim() -eq '1')) {
            $mongoReady = $true
            break
        }
        Start-Sleep -Seconds 1
    }

    if (-not $mongoReady) {
        throw "MongoDB did not become ready after $maxAttempts seconds."
    }
}
finally {
    $env:GOOGLE_CLIENT_ID = $previousGoogleClientId
    $env:SESSION_SIGNING_KEY = $previousSessionSigningKey
}

$previousTestConnection = $env:SCHEDULESPARK_TEST_MONGODB_CONNECTION
try {
    $env:SCHEDULESPARK_TEST_MONGODB_CONNECTION = $testMongoConnection
    dotnet test .\ScheduleSpark.sln
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
finally {
    $env:SCHEDULESPARK_TEST_MONGODB_CONNECTION = $previousTestConnection
}
