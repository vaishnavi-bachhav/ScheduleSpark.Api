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

    [Theory]
    [InlineData("Monday", "09:00-10:20")]
    [InlineData("Tuesday", "08:00-09:20")]
    [InlineData("Monday", "13:10-14:30")]
    [InlineData("Monday", "07:30-08:50")]
    [InlineData("Friday", "13:10-14:30")]
    public async Task ValidateAsync_RejectsWeekdayPatternOutsideUniversityRules(string day, string timeBlock)
    {
        var (service, draft) = CreateScenario(timeBlock: timeBlock);
        draft.Sections[0].Day = day;

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INVALID_TIME_BLOCK");
    }

    [Fact]
    public async Task ValidateAsync_RejectsUnlistedFridayEarlyAfternoonBlock()
    {
        var (service, draft) = CreateScenario(timeBlock: "13:10-14:30");
        draft.Sections[0].Day = "Friday";

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INVALID_TIME_BLOCK" && item.Category == "Unapproved time block");
    }

    [Theory]
    [InlineData("Tuesday", "07:30-08:50")]
    [InlineData("Thursday", "12:00-13:20")]
    public async Task ValidateAsync_AllowsUniversityBlocksOnAssignedDays(string day, string timeBlock)
    {
        var (service, draft) = CreateScenario(timeBlock: timeBlock);
        draft.Sections[0].Day = day;

        var details = await service.ValidateDetailedAsync(draft);

        Assert.DoesNotContain(details, item => item.Code == "INVALID_TIME_BLOCK");
    }

    [Fact]
    public async Task ValidateAsync_RequiresInstructorAndRoomAvailabilityForBothExtendedBlocks()
    {
        var (service, draft) = CreateScenario(timeBlock: "15:00-16:20");
        draft.Sections[0].DurationMinutes = UniversityScheduleRules.ExtendedMeetingDurationMinutes;

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INSTRUCTOR_UNAVAILABLE");
        Assert.Contains(details, item => item.Code == "ROOM_UNAVAILABLE");
    }

    [Fact]
    public async Task ValidateAsync_ReportsOverlapWithSecondBlockOfExtendedMeeting()
    {
        var (service, draft) = CreateScenario(twoSections: true, timeBlock: "15:00-16:20");
        draft.Sections[0].DurationMinutes = UniversityScheduleRules.ExtendedMeetingDurationMinutes;
        draft.Sections[1].TimeBlock = "16:30-17:50";

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INSTRUCTOR_OVERLAP");
        Assert.Contains(details, item => item.Code == "ROOM_OVERLAP");
    }

    [Fact]
    public async Task ValidateAsync_RejectsExtendedMeetingAcrossNonconsecutiveBlocks()
    {
        var (service, draft) = CreateScenario(timeBlock: "08:00-09:20");
        draft.Sections[0].DurationMinutes = UniversityScheduleRules.ExtendedMeetingDurationMinutes;

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "INVALID_TIME_BLOCK" && item.Category == "Meeting duration");
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public async Task ValidateAsync_EnforcesFourParallelCoursesPerDayAndBlock(int courseCount, bool expectLimitConflict)
    {
        var (service, draft) = CreateParallelScenario(courseCount);

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Equal(expectLimitConflict, details.Any(item => item.Code == "PARALLEL_COURSE_LIMIT"));
    }

    [Fact]
    public async Task ValidateAsync_AppliesParallelLimitToSecondBlockOfExtendedMeeting()
    {
        var (service, draft) = CreateParallelScenario(5);
        draft.Sections[0].DurationMinutes = UniversityScheduleRules.ExtendedMeetingDurationMinutes;
        draft.Sections[0].TimeBlock = "15:00-16:20";
        foreach (var section in draft.Sections.Skip(1)) section.TimeBlock = "16:30-17:50";

        var details = await service.ValidateDetailedAsync(draft);

        Assert.Contains(details, item => item.Code == "PARALLEL_COURSE_LIMIT" && item.Message.Contains("16:30-17:50", StringComparison.Ordinal));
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
    public async Task ValidateAsync_ReportsMissingRequiredEquipment()
    {
        var offering = TestDataFactory.Offering(); offering.RequiredEquipment = ["GPU"];
        var room = TestDataFactory.Room(); room.Equipment = [];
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
        Instructor? instructor = null, Room? room = null, int maximumLoad = 2,
        bool differentSlots = false, FakeScheduleBlockConfigurationRepository? blocks = null, CourseOffering? suppliedOffering = null)
    {
        var offering = suppliedOffering ?? TestDataFactory.Offering(enrollment: enrollment);
        var offerings = new FakeOfferingRepository(); if (includeOffering) offerings.Items.Add(offering);
        var instructors = new FakeInstructorRepository(); instructors.Items.Add(instructor ?? TestDataFactory.InstructorFor(maximumLoad: maximumLoad));
        var rooms = new FakeRoomRepository(); rooms.Items.Add(room ?? TestDataFactory.Room(capacity: capacity));
        var constraints = new FakeConstraintRepository();
        constraints.Items.AddRange(new[] { "Room capacity", "Avoid instructor time conflicts", "Avoid room conflicts", "Instructor availability", "Room availability", "Instructor qualification", "Required room equipment", "Instructor maximum load" }.Select(TestDataFactory.Rule));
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

    private static (ConflictService Service, ScheduleDraft Draft) CreateParallelScenario(int courseCount)
    {
        var offerings = new FakeOfferingRepository();
        var sections = new List<ScheduledSection>();
        for (var index = 0; index < courseCount; index++)
        {
            var offering = TestDataFactory.Offering($"CSI {600 + index}");
            offerings.Items.Add(offering);
            var section = TestDataFactory.Section(offering);
            section.InstructorId = $"instructor-{index}";
            section.RoomId = $"room-{index}";
            sections.Add(section);
        }
        var rules = new FakeConstraintRepository();
        rules.Items.AddRange([TestDataFactory.Rule("Avoid instructor time conflicts"), TestDataFactory.Rule("Avoid room conflicts")]);
        var service = new ConflictService(offerings, new FakeInstructorRepository(), new FakeRoomRepository(), rules,
            new FakeScheduleBlockConfigurationRepository(), new FakeInstructorAvailabilityRepository());
        return (service, new ScheduleDraft { Semester = TestDataFactory.Fall, Sections = sections });
    }
}
