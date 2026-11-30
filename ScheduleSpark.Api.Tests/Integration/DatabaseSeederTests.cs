using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using ScheduleSpark.Api.Infrastructure;

namespace ScheduleSpark.Api.Tests.Integration;

public sealed class DatabaseSeederTests
{
    [Fact(DisplayName = "IT-07 DatabaseSeeder_AddsInitialDataOnlyWhenEmpty")]
    public async Task DatabaseSeeder_AddsInitialDataOnlyWhenEmpty()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<MongoDbContext>();
        var countsBefore = await CountsAsync(context, cancellationToken);
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
        var countsAfter = await CountsAsync(context, cancellationToken);

        foreach (var collection in countsBefore.Keys) Assert.Equal(countsBefore[collection], countsAfter[collection]);
    }

    private static async Task<Dictionary<string, long>> CountsAsync(MongoDbContext db, CancellationToken cancellationToken) => new()
    {
        ["offerings"] = await db.Offerings.CountDocumentsAsync(_ => true, cancellationToken: cancellationToken),
        ["instructors"] = await db.Instructors.CountDocumentsAsync(_ => true, cancellationToken: cancellationToken),
        ["rooms"] = await db.Rooms.CountDocumentsAsync(_ => true, cancellationToken: cancellationToken),
        ["constraints"] = await db.Constraints.CountDocumentsAsync(_ => true, cancellationToken: cancellationToken),
        ["semesters"] = await db.Semesters.CountDocumentsAsync(_ => true, cancellationToken: cancellationToken),
        ["catalog"] = await db.CourseCatalog.CountDocumentsAsync(_ => true, cancellationToken: cancellationToken)
    };
}
