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

    [Fact]
    public async Task GenerateDraftAsync_LimitsEachDayAndBlockToFourCourses()
    {
        var offerings = new FakeOfferingRepository();
        var instructors = new FakeInstructorRepository();
        var rooms = new FakeRoomRepository();
        for (var index = 0; index < 5; index++)
        {
            var courseCode = $"CSI {700 + index}";
            offerings.Items.Add(TestDataFactory.Offering(courseCode));
            instructors.Items.Add(new Instructor
            {
                Id = $"instructor-{index}", Name = $"Instructor {index}", QualifiedCourses = [courseCode],
                MaximumCourseLoad = 5, AvailableBlocks = ["Monday 15:00-16:20"]
            });
            rooms.Items.Add(new Room
            {
                Id = $"room-{index}", RoomNumber = $"Room {index}", Capacity = 40, RoomType = "Lecture",
                AvailableBlocks = ["Monday 15:00-16:20"]
            });
        }
        var service = new SchedulingService(offerings, instructors, rooms, new FakeConstraintRepository(), new FakeConflictService(),
            new FakeDraftRepository(), new FakeScheduleBlockConfigurationRepository(), new FakeInstructorAvailabilityRepository());

        var draft = await service.GenerateDraftAsync(new GenerateDraftRequest(TestDataFactory.Fall, []));

        Assert.Equal(4, draft.Sections.Count(section => section.TimeBlock == "15:00-16:20"));
        Assert.Single(draft.Sections, section => string.IsNullOrEmpty(section.TimeBlock));
        Assert.Equal(4, draft.Sections.Where(section => section.TimeBlock == "15:00-16:20").Select(section => section.InstructorId).Distinct().Count());
        Assert.Equal(4, draft.Sections.Where(section => section.TimeBlock == "15:00-16:20").Select(section => section.RoomId).Distinct().Count());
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
