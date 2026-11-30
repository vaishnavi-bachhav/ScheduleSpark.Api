using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Repositories;

namespace ScheduleSpark.Api.Tests.Integration;

public sealed class PlanningApiTests
{
    [Fact(DisplayName = "IT-01 PlanningWorkspace_ReturnsMongoData")]
    public async Task PlanningWorkspace_ReturnsMongoData()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/planning/workspace/Fall%202026", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.True(json.RootElement.GetProperty("offerings").GetArrayLength() > 0);
        Assert.True(json.RootElement.GetProperty("instructors").GetArrayLength() > 0);
        Assert.True(json.RootElement.GetProperty("rooms").GetArrayLength() > 0);
        Assert.True(json.RootElement.GetProperty("constraints").GetArrayLength() > 0);
    }

    [Fact(DisplayName = "IT-02 CreateOffering_StoresOfferingInMongoDB")]
    public async Task CreateOffering_StoresOfferingInMongoDB()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        var payload = new { courseCode = "TEST 680", courseTitle = "Integration Testing", semester = "Spring 2031", credits = 3, historicalEnrollment = 10, predictedEnrollment = 20, requiresLab = false, crossListedWith = (string?)null, coLocationGroup = (string?)null };

        using var response = await client.PostAsJsonAsync("/api/planning/offerings", payload, cancellationToken);
        response.EnsureSuccessStatusCode();
        var offering = await response.Content.ReadFromJsonAsync<CourseOffering>(cancellationToken);
        Assert.NotNull(offering);

        using var scope = factory.Services.CreateScope();
        var persisted = await scope.ServiceProvider.GetRequiredService<IOfferingRepository>().GetAsync(offering.Id);
        Assert.NotNull(persisted);
        Assert.Equal("TEST 680", persisted.CourseCode);
    }
}
