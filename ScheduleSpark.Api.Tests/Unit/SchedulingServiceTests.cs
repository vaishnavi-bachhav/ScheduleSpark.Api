using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;
using ScheduleSpark.Api.Tests.TestData;
using ScheduleSpark.Api.Tests.TestDoubles;

namespace ScheduleSpark.Api.Tests.Unit;

public sealed class SchedulingServiceTests
{
    [Fact(DisplayName = "UT-06 GenerateDraftAsync_CreatesSectionForOffering")]
    public async Task GenerateDraftAsync_CreatesSectionForEverySelectedOffering()
    {
        var offeringRepository = new FakeOfferingRepository();
        var first = TestDataFactory.Offering("CSI 501");
        var second = TestDataFactory.Offering("CSI 502");
        offeringRepository.Items.AddRange([first, second]);
        var (service, _) = Create(offeringRepository);

        var draft = await service.GenerateDraftAsync(new GenerateDraftRequest(TestDataFactory.Fall, [first.Id, second.Id]));

        Assert.Equal(2, draft.Sections.Count);
        Assert.Contains(draft.Sections, item => item.CourseOfferingId == first.Id);
        Assert.Contains(draft.Sections, item => item.CourseOfferingId == second.Id);
    }

    [Fact(DisplayName = "UT-07 GenerateDraftAsync_AssignsQualifiedInstructor")]
    public async Task GenerateDraftAsync_AssignsQualifiedInstructorAndAvailableRoom()
    {
        var offering = TestDataFactory.Offering();
        var (service, instructorRepository) = Create(offerings: WithOffering(offering));

        var draft = await service.GenerateDraftAsync(new GenerateDraftRequest(TestDataFactory.Fall, [offering.Id]));

        var section = Assert.Single(draft.Sections);
        Assert.Contains(offering.CourseCode, instructorRepository.Items.Single(x => x.Id == section.InstructorId).QualifiedCourses);
        Assert.Equal("room-1", section.RoomId);
    }

    [Fact]
    public async Task GenerateDraftAsync_LeavesSectionUnassignedWhenNoQualifiedInstructorExists()
    {
        var offering = TestDataFactory.Offering();
        var instructors = new FakeInstructorRepository();
        var instructor = TestDataFactory.InstructorFor(); instructor.QualifiedCourses = ["OTHER 100"]; instructors.Items.Add(instructor);
        var (service, _) = Create(WithOffering(offering), instructors: instructors);

        var draft = await service.GenerateDraftAsync(new GenerateDraftRequest(TestDataFactory.Fall, [offering.Id]));

        var section = Assert.Single(draft.Sections);
        Assert.Equal("", section.InstructorId);
        Assert.Equal("Instructor unassigned", section.InstructorName);
    }

    private static FakeOfferingRepository WithOffering(CourseOffering offering) { var repository = new FakeOfferingRepository(); repository.Items.Add(offering); return repository; }

    private static (SchedulingService Service, FakeInstructorRepository Instructors) Create(FakeOfferingRepository? offerings = null,
        FakeInstructorRepository? instructors = null)
    {
        if (instructors is null)
        {
            instructors = new FakeInstructorRepository();
            instructors.Items.Add(TestDataFactory.InstructorFor());
        }
        var rooms = new FakeRoomRepository(); rooms.Items.Add(TestDataFactory.Room());
        var drafts = new FakeDraftRepository();
        var service = new SchedulingService(offerings ?? new(), instructors, rooms, new FakeConstraintRepository(), new FakeConflictService(),
            drafts, new FakeScheduleBlockConfigurationRepository(), new FakeInstructorAvailabilityRepository());
        return (service, instructors);
    }
}
