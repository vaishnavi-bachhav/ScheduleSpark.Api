using MongoDB.Driver;
using ScheduleSpark.Api.Infrastructure;
using ScheduleSpark.Api.Repositories;
using ScheduleSpark.Api.Services;
using Microsoft.OpenApi;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<MongoDbSettings>(builder.Configuration.GetSection("MongoDb"));
builder.Services.Configure<GoogleAuthSettings>(builder.Configuration.GetSection("Google"));
builder.Services.Configure<SessionSettings>(builder.Configuration.GetSection("Session"));
builder.Services.AddSingleton<IMongoClient>(sp =>
{
    var settings = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MongoDbSettings>>().Value;
    return new MongoClient(settings.ConnectionString);
});
builder.Services.AddSingleton<MongoDbContext>();
builder.Services.AddScoped<DatabaseSeeder>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddSingleton<IGoogleIdentityVerifier, GoogleIdentityVerifier>();
builder.Services.AddSingleton<IApplicationSessionIssuer, ApplicationSessionIssuer>();
builder.Services.AddScoped<IAuthenticationService, AuthenticationService>();

var sessionSettings = builder.Configuration.GetSection("Session").Get<SessionSettings>() ?? new SessionSettings();
if (Encoding.UTF8.GetByteCount(sessionSettings.SigningKey) < 32)
    throw new InvalidOperationException("Configure Session__SigningKey with a random secret of at least 32 bytes.");
var enableE2EAuthentication = builder.Environment.IsEnvironment("Testing")
    && builder.Configuration.GetValue<bool>("ScheduleSpark:E2EAuthentication");
if (enableE2EAuthentication)
{
    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = E2ETestAuthenticationHandler.SchemeName;
        options.DefaultChallengeScheme = E2ETestAuthenticationHandler.SchemeName;
    }).AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, E2ETestAuthenticationHandler>(
        E2ETestAuthenticationHandler.SchemeName, _ => { });
}
else
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = sessionSettings.Issuer,
            ValidateAudience = true, ValidAudience = sessionSettings.Audience,
            ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(sessionSettings.SigningKey)),
            ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30), NameClaimType = "name"
        };
    });
}
builder.Services.AddAuthorization(options => options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddRateLimiter(options => options.AddPolicy("google-login", context => RateLimitPartition.GetFixedWindowLimiter(
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true })));

builder.Services.AddScoped<IOfferingRepository, OfferingRepository>();
builder.Services.AddScoped<ICourseCatalogRepository, CourseCatalogRepository>();
builder.Services.AddScoped<IInstructorRepository, InstructorRepository>();
builder.Services.AddScoped<IRoomRepository, RoomRepository>();
builder.Services.AddScoped<IConstraintRepository, ConstraintRepository>();
builder.Services.AddScoped<IScheduleBlockConfigurationRepository, ScheduleBlockConfigurationRepository>();
builder.Services.AddScoped<IInstructorAvailabilityRepository, InstructorAvailabilityRepository>();
builder.Services.AddScoped<IRoomSemesterAvailabilityRepository, RoomSemesterAvailabilityRepository>();
builder.Services.AddScoped<ISemesterRepository, SemesterRepository>();
builder.Services.AddScoped<IScheduleImportService, ScheduleImportService>();
builder.Services.AddScoped<IDraftRepository, DraftRepository>();
builder.Services.AddScoped<IDraftVersionRepository, DraftVersionRepository>();
builder.Services.AddScoped<IPlanningService, PlanningService>();
builder.Services.AddScoped<ISemesterManagementService, SemesterManagementService>();
builder.Services.AddScoped<ISchedulingService, SchedulingService>();
builder.Services.AddScoped<IConflictService, ConflictService>();
builder.Services.AddScoped<IDraftService, DraftService>();
builder.Services.AddScoped<IScheduleEditService, ScheduleEditService>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "ScheduleSpark API",
        Version = "v1",
        Description = "Course scheduling assistant API"
    });
});
var frontendOrigins = builder.Configuration.GetSection("FrontendOrigins").Get<string[]>() ?? ["http://localhost:5173", "https://localhost:5173"];
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    policy.WithOrigins(frontendOrigins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
}
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint(
        "/swagger/v1/swagger.json",
        "ScheduleSpark API v1");
});
app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ScheduleSpark.Api" })).AllowAnonymous();
app.Run();

public partial class Program { }
