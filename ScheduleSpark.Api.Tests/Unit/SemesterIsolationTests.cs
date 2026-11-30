using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;
using ScheduleSpark.Api.Tests.TestData;
using ScheduleSpark.Api.Tests.TestDoubles;

namespace ScheduleSpark.Api.Tests.Unit;

public sealed class SemesterIsolationTests
{
    [Fact]
    public async Task WorkspaceAvailability_IsScopedToRequestedSemester()
    {
        var instructors = new FakeInstructorRepository();
        instructors.Items.Add(TestDataFactory.InstructorFor());
        var availability = new FakeInstructorAvailabilityRepository();
        availability.Items.Add(new() { InstructorId = "instructor-1", Semester = TestDataFactory.Fall, AvailableBlocks = [$"Monday {TestDataFactory.Block}"] });
        availability.Items.Add(new() { InstructorId = "instructor-1", Semester = TestDataFactory.Spring, AvailableBlocks = [$"Tuesday {TestDataFactory.Block}"] });
        var service = new PlanningService(new FakeOfferingRepository(), instructors, new FakeRoomRepository(), new FakeLaboratoryRepository(),
            new FakeConstraintRepository(), new FakeScheduleBlockConfigurationRepository(), availability);

        var workspace = await service.GetWorkspaceAsync(TestDataFactory.Fall);
        var returnedInstructors = (List<Instructor>)workspace.GetType().GetProperty("Instructors")!.GetValue(workspace)!;

        Assert.Equal([$"Monday {TestDataFactory.Block}"], Assert.Single(returnedInstructors).SemesterAvailableBlocks);
    }
}
