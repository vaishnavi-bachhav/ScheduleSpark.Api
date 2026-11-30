using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;
using ScheduleSpark.Api.Tests.TestData;
using ScheduleSpark.Api.Tests.TestDoubles;

namespace ScheduleSpark.Api.Tests.Unit;

public sealed class DraftServiceTests
{
    [Fact(DisplayName = "UT-08 SaveAsync_PersistsNewDraft")]
    public async Task SaveAsync_PersistsNewDraftAndPopulatesNameAndCreatedAt()
    {
        var repository = new FakeDraftRepository();
        var service = new DraftService(repository, new FakeDraftVersionRepository());
        var draft = new ScheduleDraft { Name = "", Semester = TestDataFactory.Fall, CreatedAtUtc = default };

        var saved = await service.SaveAsync(draft);

        Assert.Single(repository.Items);
        Assert.Equal($"{TestDataFactory.Fall} Draft", saved.Name);
        Assert.NotEqual(default, saved.CreatedAtUtc);
        Assert.Equal(draft.Id, saved.Id);
    }

    [Fact(DisplayName = "UT-09 SaveAsync_UpdatesExistingDraft")]
    public async Task SaveAsync_UpdatesExistingDraftWithoutCreatingDuplicate()
    {
        var repository = new FakeDraftRepository();
        var versions = new FakeDraftVersionRepository();
        var service = new DraftService(repository, versions);
        var draft = await service.SaveAsync(new ScheduleDraft { Name = "First", Semester = TestDataFactory.Fall });
        draft.Name = "Updated";
        draft.Sections.Add(TestDataFactory.Section(TestDataFactory.Offering()));

        var updated = await service.SaveAsync(draft);

        Assert.Single(repository.Items);
        Assert.Equal("Updated", updated.Name);
        Assert.Equal(2, updated.VersionNumber);
        Assert.Single(versions.Items);
    }

    [Fact(DisplayName = "UT-10 GetDraftAsync_ReturnsSavedDraft")]
    public async Task GetAsync_ReturnsSavedDraftById()
    {
        var repository = new FakeDraftRepository();
        var service = new DraftService(repository, new FakeDraftVersionRepository());
        var expected = await service.SaveAsync(new ScheduleDraft { Name = "Saved", Semester = TestDataFactory.Fall });

        var actual = await service.GetAsync(expected.Id);

        Assert.NotNull(actual);
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal("Saved", actual.Name);
    }
}
