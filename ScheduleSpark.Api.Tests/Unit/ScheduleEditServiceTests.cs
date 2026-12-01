using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;
using ScheduleSpark.Api.Tests.TestData;
using ScheduleSpark.Api.Tests.TestDoubles;

namespace ScheduleSpark.Api.Tests.Unit;

public sealed class ScheduleEditServiceTests
{
    [Fact]
    public async Task EditSectionAsync_UpdatesAssignmentAndSavesDraft()
    {
        var offering = TestDataFactory.Offering();
        var draft = new ScheduleDraft { Semester = TestDataFactory.Fall, Sections = [TestDataFactory.Section(offering)] };
        var repo = new FakeDraftRepository(); await repo.AddAsync(draft);
        var draftService = new DraftService(repo, new FakeDraftVersionRepository());
        var instructors = new FakeInstructorRepository(); instructors.Items.Add(TestDataFactory.InstructorFor());
        var rooms = new FakeRoomRepository(); rooms.Items.Add(TestDataFactory.Room());
        var service = new ScheduleEditService(draftService, new FakeConflictService(), instructors, rooms, new FakeScheduleBlockConfigurationRepository());

        var result = await service.EditSectionAsync(draft.Id, offering.CourseCode, new EditScheduleSectionRequest("instructor-1", "room-1", "Tuesday", TestDataFactory.Block));

        Assert.NotNull(result.Draft);
        var updated = Assert.Single(result.Draft.Sections);
        Assert.Equal("Tuesday", updated.Day);
        Assert.Equal("Valid", result.Draft.Status);
    }

    [Fact]
    public async Task EditSectionAsync_ReturnsConflictAndDoesNotSaveInvalidBlock()
    {
        var offering = TestDataFactory.Offering();
        var section = TestDataFactory.Section(offering);
        var draft = new ScheduleDraft { Semester = TestDataFactory.Fall, Sections = [section] };
        var repo = new FakeDraftRepository(); await repo.AddAsync(draft);
        var versions = new FakeDraftVersionRepository();
        var service = new ScheduleEditService(new DraftService(repo, versions), new FakeConflictService(),
            new FakeInstructorRepository(), new FakeRoomRepository(), new FakeScheduleBlockConfigurationRepository());

        var result = await service.EditSectionAsync(draft.Id, offering.CourseCode, new EditScheduleSectionRequest("", "", "Tuesday", "12:00-13:00"));

        Assert.Contains(result.Conflicts, item => item.Code == "INVALID_TIME_BLOCK");
        Assert.Equal("Monday", section.Day);
        Assert.Equal(TestDataFactory.Block, section.TimeBlock);
        Assert.Empty(versions.Items);
    }

    [Fact]
    public async Task EditSectionAsync_SavesExtendedMeetingDuration()
    {
        var offering = TestDataFactory.Offering();
        var draft = new ScheduleDraft { Semester = TestDataFactory.Fall, Sections = [TestDataFactory.Section(offering)] };
        var repo = new FakeDraftRepository(); await repo.AddAsync(draft);
        var service = new ScheduleEditService(new DraftService(repo, new FakeDraftVersionRepository()), new FakeConflictService(),
            new FakeInstructorRepository(), new FakeRoomRepository(), new FakeScheduleBlockConfigurationRepository());

        var result = await service.EditSectionAsync(draft.Id, offering.CourseCode, new EditScheduleSectionRequest("", "", "Tuesday", "16:30-17:50", MeetingDays: ["Tuesday"], DurationMinutes: UniversityScheduleRules.ExtendedMeetingDurationMinutes));

        Assert.NotNull(result.Draft);
        Assert.Equal(UniversityScheduleRules.ExtendedMeetingDurationMinutes, Assert.Single(result.Draft.Sections).DurationMinutes);
    }

    [Fact]
    public async Task EditSectionAsync_RejectsExtendedMeetingWithoutConsecutiveBlock()
    {
        var offering = TestDataFactory.Offering();
        var draft = new ScheduleDraft { Semester = TestDataFactory.Fall, Sections = [TestDataFactory.Section(offering)] };
        var repo = new FakeDraftRepository(); await repo.AddAsync(draft);
        var versions = new FakeDraftVersionRepository();
        var service = new ScheduleEditService(new DraftService(repo, versions), new FakeConflictService(),
            new FakeInstructorRepository(), new FakeRoomRepository(), new FakeScheduleBlockConfigurationRepository());

        var result = await service.EditSectionAsync(draft.Id, offering.CourseCode, new EditScheduleSectionRequest("", "", "Monday", "08:00-09:20", MeetingDays: ["Monday"], DurationMinutes: UniversityScheduleRules.ExtendedMeetingDurationMinutes));

        Assert.Contains(result.Conflicts, item => item.Code == "INVALID_TIME_BLOCK" && item.Category == "Meeting duration");
        Assert.Equal(TestDataFactory.Block, Assert.Single(draft.Sections).TimeBlock);
        Assert.Empty(versions.Items);
    }

    [Fact]
    public async Task EditSectionAsync_ReturnsNotFoundWhenDraftDoesNotExist()
    {
        var service = new ScheduleEditService(new DraftService(new FakeDraftRepository(), new FakeDraftVersionRepository()), new FakeConflictService(),
            new FakeInstructorRepository(), new FakeRoomRepository(), new FakeScheduleBlockConfigurationRepository());

        var result = await service.EditSectionAsync("missing", "CSI 501", new EditScheduleSectionRequest("", "", "Monday", TestDataFactory.Block));

        Assert.Null(result.Draft);
    }
}
