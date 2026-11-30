using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ScheduleSpark.Api.Tests.Integration;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly MongoClient _mongoClient;
    public string DatabaseName { get; } = $"schedulespark_test_{Guid.NewGuid():N}";

    private CustomWebApplicationFactory(string connectionString)
    {
        _connectionString = connectionString;
        _mongoClient = new MongoClient(connectionString);
    }

    public static async Task<CustomWebApplicationFactory> CreateAsync()
    {
        var connection = Environment.GetEnvironmentVariable("SCHEDULESPARK_TEST_MONGODB_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) Assert.Skip("Mongo integration test skipped: set SCHEDULESPARK_TEST_MONGODB_CONNECTION to a dedicated test MongoDB server.");
        try
        {
            await new MongoClient(connection).GetDatabase($"schedulespark_test_probe_{Guid.NewGuid():N}")
                .RunCommandAsync<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument("ping", 1), cancellationToken: TestContext.Current.CancellationToken);
        }
        catch (Exception exception)
        {
            Assert.Skip($"Mongo integration test skipped because the configured test server is unavailable: {exception.GetType().Name}.");
        }
        return new CustomWebApplicationFactory(connection!);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MongoDb:ConnectionString"] = _connectionString,
            ["MongoDb:DatabaseName"] = DatabaseName,
            ["Session:SigningKey"] = "ScheduleSpark test-only signing secret with 40 bytes",
            ["Session:Issuer"] = "ScheduleSpark.Tests",
            ["Session:Audience"] = "ScheduleSpark.Tests"
        }));
        builder.ConfigureTestServices(services => services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { }));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _mongoClient.DropDatabase(DatabaseName);
    }
}

internal sealed class TestAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ScheduleSpark.Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "integration-test"), new Claim(ClaimTypes.Name, "Integration Test")], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
