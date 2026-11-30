using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;
using ScheduleSpark.Api.Tests.TestData;
using ScheduleSpark.Api.Tests.TestDoubles;

namespace ScheduleSpark.Api.Tests.Unit;

public sealed class ConflictServiceTests
{
    [Fact(DisplayName = "UT-04 ValidateAsync_ReportsRoomCapacityViolation")]
    public async Task ValidateAsync_ReportsRoomCapacityViolation()
    {
        var (service, draft) = CreateScenario(enrollment: 50, capacity: 20);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "ROOM_CAPACITY" && item.CourseCode == "CSI 501");
    }

    [Fact(DisplayName = "UT-05 ValidateAsync_ReportsInstructorOverlap")]
    public async Task ValidateAsync_ReportsInstructorOverlapAcrossSections()
    {
        var (service, draft) = CreateScenario(twoSections: true);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INSTRUCTOR_OVERLAP");
    }

    [Fact(DisplayName = "Extra ValidateAsync_ReportsInvalidRoomAssignment")]
    public async Task ValidateAsync_ReportsInvalidRoomAssignment()
    {
        var (service, draft) = CreateScenario();
        draft.Sections[0].RoomId = "missing-room";

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "ROOM_UNASSIGNED");
    }

    [Fact]
    public async Task ValidateAsync_ReportsRoomOverlapAcrossSections()
    {
        var (service, draft) = CreateScenario(twoSections: true);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "ROOM_OVERLAP");
    }

    [Fact]
    public async Task ValidateAsync_ReportsMissingOffering()
    {
        var (service, draft) = CreateScenario(includeOffering: false);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "COURSE_NOT_FOUND" && item.CourseCode == "CSI 501");
    }

    [Fact]
    public async Task ValidateAsync_ReportsInvalidUniversityBlock()
    {
        var (service, draft) = CreateScenario(timeBlock: "12:00-13:00");

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INVALID_TIME_BLOCK");
    }

    [Fact]
    public async Task ValidateAsync_ReportsDisabledUniversityBlock()
    {
        var config = new FakeScheduleBlockConfigurationRepository();
        var blocks = UniversityScheduleBlocks.Defaults(); blocks.Single(x => x.TimeBlock == TestDataFactory.Block).Enabled = false;
        config.Items[TestDataFactory.Fall] = new() { Semester = TestDataFactory.Fall, Blocks = blocks };
        var (service, draft) = CreateScenario(blocks: config);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INVALID_TIME_BLOCK");
    }

    [Fact]
    public async Task ValidateAsync_ReportsInstructorAvailabilityViolation()
    {
        var instructor = TestDataFactory.InstructorFor(); instructor.AvailableBlocks = [];
        var (service, draft) = CreateScenario(instructor: instructor);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INSTRUCTOR_UNAVAILABLE");
    }

    [Fact]
    public async Task ValidateAsync_ReportsRoomAvailabilityViolation()
    {
        var room = TestDataFactory.Room(); room.AvailableBlocks = [];
        var (service, draft) = CreateScenario(room: room);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "ROOM_UNAVAILABLE");
    }

    [Fact]
    public async Task ValidateAsync_ReportsInstructorQualificationViolation()
    {
        var instructor = TestDataFactory.InstructorFor(); instructor.QualifiedCourses = [];
        var (service, draft) = CreateScenario(instructor: instructor);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INSTRUCTOR_UNQUALIFIED");
    }

    [Fact]
    public async Task ValidateAsync_ReportsLabAssignedToLectureRoom()
    {
        var (service, draft) = CreateScenario(lab: true, room: TestDataFactory.Room(type: "Lecture"));

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "ROOM_TYPE_MISMATCH");
    }

    [Fact]
    public async Task ValidateAsync_ReportsMissingRequiredEquipment()
    {
        var offering = TestDataFactory.Offering(lab: true);
        var room = TestDataFactory.Room(type: "Lab"); room.Equipment = [];
        var (service, draft) = CreateScenario(suppliedOffering: offering, room: room);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "ROOM_EQUIPMENT_MISSING");
    }

    [Fact]
    public async Task ValidateAsync_ReportsInstructorMaximumCourseLoad()
    {
        var (service, draft) = CreateScenario(twoSections: true, maximumLoad: 1, differentSlots: true);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INSTRUCTOR_MAX_LOAD");
    }

    private static (ConflictService Service, ScheduleDraft Draft) CreateScenario(int enrollment = 20, int capacity = 40,
        bool twoSections = false, bool includeOffering = true, string timeBlock = TestDataFactory.Block,
        Instructor? instructor = null, Room? room = null, bool lab = false, int maximumLoad = 2,
        bool differentSlots = false, FakeScheduleBlockConfigurationRepository? blocks = null, CourseOffering? suppliedOffering = null)
    {
        var offering = suppliedOffering ?? TestDataFactory.Offering(enrollment: enrollment, lab: lab);
        var offerings = new FakeOfferingRepository(); if (includeOffering) offerings.Items.Add(offering);
        var instructors = new FakeInstructorRepository(); instructors.Items.Add(instructor ?? TestDataFactory.InstructorFor(maximumLoad: maximumLoad));
        var rooms = new FakeRoomRepository(); rooms.Items.Add(room ?? TestDataFactory.Room(capacity: capacity, type: lab ? "Lab" : "Lecture"));
        var constraints = new FakeConstraintRepository();
        constraints.Items.AddRange(new[] { "Room capacity", "Avoid instructor time conflicts", "Avoid room conflicts", "Instructor availability", "Room availability", "Instructor qualification", "Required laboratory room", "Required room equipment", "Instructor maximum load" }.Select(TestDataFactory.Rule));
        var availability = new FakeInstructorAvailabilityRepository();
        var conflictService = new ConflictService(offerings, instructors, rooms, constraints, blocks ?? new(), availability);
        var first = TestDataFactory.Section(offering, timeBlock: timeBlock);
        var sections = new List<ScheduledSection> { first };
        if (twoSections)
        {
            var secondOffering = TestDataFactory.Offering("CSI 502", enrollment: enrollment);
            offerings.Items.Add(secondOffering);
            var second = TestDataFactory.Section(secondOffering, timeBlock: differentSlots ? "10:10-11:30" : timeBlock);
            sections.Add(second);
        }
        return (conflictService, new ScheduleDraft { Semester = TestDataFactory.Fall, Sections = sections });
    }
}
