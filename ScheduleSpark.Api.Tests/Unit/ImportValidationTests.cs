using System.Text;
using Microsoft.AspNetCore.Http;
using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;
using ScheduleSpark.Api.Tests.TestData;
using ScheduleSpark.Api.Tests.TestDoubles;

namespace ScheduleSpark.Api.Tests.Unit;

public sealed class ImportValidationTests
{
    [Fact]
    public async Task PreviewAsync_RejectsMissingRequiredColumns()
    {
        var preview = await CreateService().PreviewAsync(TestDataFactory.Fall, [Csv("Courses.csv", "CourseCode,CourseTitle\nCSI 501,Test")]);

        Assert.False(preview.CanConfirm);
        Assert.Contains(preview.Errors, item => item.Message.Contains("Missing required column", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PreviewAsync_AcceptsSupportedCourseColumnAliases()
    {
        var preview = await CreateService().PreviewAsync(TestDataFactory.Fall,
            [Csv("Courses.csv", $"Code,Title,Term,Credits,Enrollment\nCSI 501,Testing,{TestDataFactory.Fall},3,20")]);

        Assert.True(preview.CanConfirm);
        var course = Assert.Single(preview.Batch.Courses);
        Assert.Equal("CSI 501", course.CourseCode);
        Assert.Equal("Testing", course.CourseTitle);
        Assert.Equal(20, course.PredictedEnrollment);
    }

    [Fact]
    public async Task PreviewAsync_RejectsDuplicateInstructorEmails()
    {
        var csv = "InstructorEmail,InstructorName\nada@example.edu,Ada One\nada@example.edu,Ada Two";

        var preview = await CreateService().PreviewAsync(TestDataFactory.Fall, [Csv("Instructors.csv", csv)]);

        Assert.False(preview.CanConfirm);
        Assert.Contains(preview.Errors, item => item.Message.Contains("appears more than once", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ConfirmAsync_InsertsNewAndUpdatesMatchingCourse()
    {
        var repository = new FakeOfferingRepository();
        var existing = TestDataFactory.Offering("CSI 501"); repository.Items.Add(existing);
        var service = CreateService(repository);
        var batch = new ScheduleImportBatch
        {
            Semester = TestDataFactory.Fall,
            Courses = [
                new() { CourseCode = "CSI 501", CourseTitle = "Updated title", Semester = TestDataFactory.Fall, Credits = 4, NumberOfSections = 1 },
                new() { CourseCode = "CSI 502", CourseTitle = "New course", Semester = TestDataFactory.Fall, Credits = 3, NumberOfSections = 1 }
            ]
        };

        var summary = await service.ConfirmAsync(batch);

        Assert.Empty(summary.Errors);
        Assert.Equal(2, repository.Items.Count);
        Assert.Equal("Updated title", repository.Items.Single(x => x.Id == existing.Id).CourseTitle);
        Assert.Contains(repository.Items, x => x.CourseCode == "CSI 502");
    }

    private static IFormFile Csv(string name, string content)
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        return new FormFile(stream, 0, stream.Length, "files", name) { Headers = new HeaderDictionary(), ContentType = "text/csv" };
    }

    private static ScheduleImportService CreateService(FakeOfferingRepository? offerings = null) => new(
        offerings ?? new(), new FakeInstructorRepository(), new FakeRoomRepository(), new FakeLaboratoryRepository(),
        new FakeConstraintRepository(), new FakeScheduleBlockConfigurationRepository(), new FakeInstructorAvailabilityRepository());
}
