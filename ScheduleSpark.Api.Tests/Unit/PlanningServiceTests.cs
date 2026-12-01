using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;
using ScheduleSpark.Api.Tests.TestData;
using ScheduleSpark.Api.Tests.TestDoubles;

namespace ScheduleSpark.Api.Tests.Unit;

public sealed class PlanningServiceTests
{
    [Fact(DisplayName = "UT-01 GetWorkspaceAsync_FiltersOfferingsBySemester")]
    public async Task GetWorkspaceAsync_FiltersOfferingsBySemester_AndReturnsResources()
    {
        var offerings = new FakeOfferingRepository();
        offerings.Items.AddRange([TestDataFactory.Offering("CSI 501", TestDataFactory.Fall), TestDataFactory.Offering("CSI 502", TestDataFactory.Spring)]);
        var instructors = new FakeInstructorRepository(); instructors.Items.Add(TestDataFactory.InstructorFor());
        var rooms = new FakeRoomRepository(); rooms.Items.Add(TestDataFactory.Room());
        var constraints = new FakeConstraintRepository(); constraints.Items.Add(TestDataFactory.Rule("Room capacity"));
        var service = Create(offerings, instructors, rooms, constraints);

        var workspace = await service.GetWorkspaceAsync(TestDataFactory.Fall);
        var view = workspace.GetType();

        Assert.Single((List<CourseOffering>)view.GetProperty("Offerings")!.GetValue(workspace)!);
        Assert.Single((List<Instructor>)view.GetProperty("Instructors")!.GetValue(workspace)!);
        Assert.Single((List<Room>)view.GetProperty("Rooms")!.GetValue(workspace)!);
        Assert.Single((List<SchedulingConstraint>)view.GetProperty("Constraints")!.GetValue(workspace)!);
    }

    [Theory(DisplayName = "UT-02 CreateOfferingAsync_RejectsMissingCourseCodeOrTitle")]
    [InlineData("", "Introduction to tests")]
    [InlineData("CSI 503", "")]
    public async Task CreateOfferingAsync_RejectsMissingRequiredCourseData(string code, string title)
    {
        var offerings = new FakeOfferingRepository();
        var service = Create(offerings);
        var request = new CreateOfferingRequest(code, title, TestDataFactory.Fall, 3, 10, 20, null, null);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateOfferingAsync(request));

        Assert.Empty(offerings.Items);
    }

    [Fact(DisplayName = "UT-03 CreateOfferingAsync_CreatesValidOffering")]
    public async Task CreateOfferingAsync_CreatesValidOffering()
    {
        var offerings = new FakeOfferingRepository();
        var catalog = new FakeCourseCatalogRepository();
        var service = Create(offerings, catalog: catalog);
        var request = new CreateOfferingRequest("CSI 504", "Testing systems", TestDataFactory.Fall, 4, 12, 24, null, null, ["GPU"]);

        var result = await service.CreateOfferingAsync(request);

        Assert.Single(offerings.Items);
        Assert.Equal(TestDataFactory.Fall, result.Semester);
        Assert.Equal(4, result.Credits);
        Assert.Equal(12, result.HistoricalEnrollment);
        Assert.Equal(24, result.PredictedEnrollment);
        Assert.Equal(["GPU"], result.RequiredEquipment);
        Assert.Single(catalog.Items);
    }

    [Fact]
    public async Task SaveInstructorAvailabilityAsync_EnforcesUniversityWeekdayBlocks()
    {
        var instructors = new FakeInstructorRepository();
        instructors.Items.Add(TestDataFactory.InstructorFor());
        var availability = new FakeInstructorAvailabilityRepository();
        var service = Create(instructors: instructors, instructorAvailability: availability);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveInstructorAvailabilityAsync("instructor-1", TestDataFactory.Fall,
            new SaveInstructorAvailabilityRequest(["Monday 07:30-08:50"])));
        var saved = await service.SaveInstructorAvailabilityAsync("instructor-1", TestDataFactory.Fall,
            new SaveInstructorAvailabilityRequest(["Tuesday 07:30-08:50", "Thursday 12:00-13:20"]));

        Assert.Equal(["Tuesday 07:30-08:50", "Thursday 12:00-13:20"], saved.AvailableBlocks);
    }

    [Fact]
    public async Task SaveRoomAvailabilityAsync_RejectsReservedMeetingTime()
    {
        var rooms = new FakeRoomRepository();
        rooms.Items.Add(TestDataFactory.Room());
        var service = new PlanningService(new FakeOfferingRepository(), new FakeInstructorRepository(), rooms,
            new FakeConstraintRepository(), new FakeScheduleBlockConfigurationRepository(), new FakeInstructorAvailabilityRepository(),
            new FakeRoomSemesterAvailabilityRepository());

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveRoomAvailabilityAsync("room-1", TestDataFactory.Fall,
            new SaveRoomAvailabilityRequest(["Wednesday 13:10-14:30"])));
    }

    private static PlanningService Create(FakeOfferingRepository? offerings = null, FakeInstructorRepository? instructors = null,
        FakeRoomRepository? rooms = null, FakeConstraintRepository? constraints = null, FakeInstructorAvailabilityRepository? instructorAvailability = null,
        FakeCourseCatalogRepository? catalog = null) => new(
            offerings ?? new(), instructors ?? new(), rooms ?? new(), constraints ?? new(),
            new FakeScheduleBlockConfigurationRepository(), instructorAvailability ?? new(), courseCatalog: catalog);
}
