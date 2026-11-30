using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using ScheduleSpark.Api.Infrastructure;
using ScheduleSpark.Api.Models;

namespace ScheduleSpark.Api.Tests.Integration;

public sealed class DraftApiTests
{
    [Fact(DisplayName = "IT-05 SaveDraft_CanBeRetrieved")]
    public async Task SaveDraft_CanBeRetrieved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        using var save = await client.PostAsJsonAsync("/api/schedules/drafts", new ScheduleDraft { Name = "IT save", Semester = "Spring 2034" }, cancellationToken);
        save.EnsureSuccessStatusCode();
        var saved = await save.Content.ReadFromJsonAsync<ScheduleDraft>(cancellationToken);
        Assert.NotNull(saved);

        using var get = await client.GetAsync($"/api/schedules/drafts/{saved.Id}", cancellationToken);
        get.EnsureSuccessStatusCode();
        var loaded = await get.Content.ReadFromJsonAsync<ScheduleDraft>(cancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(saved.Id, loaded.Id);
        Assert.Equal("IT save", loaded.Name);
    }

    [Fact(DisplayName = "IT-06 SaveDraftTwice_UpdatesExistingRecord")]
    public async Task SaveDraftTwice_UpdatesExistingRecord()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        using var firstResponse = await client.PostAsJsonAsync("/api/schedules/drafts", new ScheduleDraft { Name = "Before", Semester = "Spring 2035" }, cancellationToken);
        firstResponse.EnsureSuccessStatusCode();
        var draft = (await firstResponse.Content.ReadFromJsonAsync<ScheduleDraft>(cancellationToken))!;
        draft.Name = "After";
        using var secondResponse = await client.PostAsJsonAsync("/api/schedules/drafts", draft, cancellationToken);
        secondResponse.EnsureSuccessStatusCode();
        var updated = (await secondResponse.Content.ReadFromJsonAsync<ScheduleDraft>(cancellationToken))!;
        using var scope = factory.Services.CreateScope();
        var count = await scope.ServiceProvider.GetRequiredService<MongoDbContext>().Drafts.CountDocumentsAsync(item => item.Id == draft.Id, cancellationToken: cancellationToken);

        Assert.Equal("After", updated.Name);
        Assert.Equal(2, updated.VersionNumber);
        Assert.Equal(1, count);
    }
}
