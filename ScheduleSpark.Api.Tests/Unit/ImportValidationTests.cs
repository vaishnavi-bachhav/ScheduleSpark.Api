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
    public async Task PreviewAsync_NormalizesEightAmBlockForMonday()
    {
        var preview = await PreviewAvailability("Monday", "8:00–9:20 AM");

        Assert.True(preview.CanConfirm);
        Assert.Equal("Monday 08:00-09:20", Assert.Single(Assert.Single(preview.Batch.InstructorAvailability).AvailableBlocks));
    }

    [Fact]
    public async Task PreviewAsync_RejectsEightAmBlockForTuesday()
    {
        var preview = await PreviewAvailability("Tuesday", "8:00–9:20 AM");

        Assert.False(preview.CanConfirm);
        Assert.Empty(preview.Batch.InstructorAvailability);
        Assert.Contains(preview.Errors, item => item.Source == "InstructorAvailability" && item.Row == 2
            && item.Message.Contains("Ada Lovelace", StringComparison.Ordinal)
            && item.Message.Contains("08:00-09:20", StringComparison.Ordinal)
            && item.Message.Contains("Tuesday", StringComparison.Ordinal)
            && item.Message.Contains("Monday, Wednesday, Friday", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PreviewAsync_NormalizesOneThirtyPmBlockForTuesday()
    {
        var preview = await PreviewAvailability("Tuesday", "1:30–2:50 PM");

        Assert.True(preview.CanConfirm);
        Assert.Equal("Tuesday 13:30-14:50", Assert.Single(Assert.Single(preview.Batch.InstructorAvailability).AvailableBlocks));
    }

    [Fact]
    public async Task PreviewAsync_RejectsOneThirtyPmBlockForMonday()
    {
        var preview = await PreviewAvailability("Monday", "1:30–2:50 PM");

        Assert.False(preview.CanConfirm);
        Assert.Contains(preview.Errors, item => item.Message.Contains("13:30-14:50", StringComparison.Ordinal)
            && item.Message.Contains("Monday", StringComparison.Ordinal)
            && item.Message.Contains("Tuesday, Thursday", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PreviewAsync_NormalizesLateMorningBlockForWednesday()
    {
        var preview = await PreviewAvailability("Wednesday", "11:40 AM–1:00 PM");

        Assert.True(preview.CanConfirm);
        Assert.Equal("Wednesday 11:40-13:00", Assert.Single(Assert.Single(preview.Batch.InstructorAvailability).AvailableBlocks));
    }

    [Fact]
    public async Task PreviewAsync_RejectsLateMorningBlockForThursday()
    {
        var preview = await PreviewAvailability("Thursday", "11:40 AM–1:00 PM");

        Assert.False(preview.CanConfirm);
        Assert.Contains(preview.Errors, item => item.Message.Contains("11:40-13:00", StringComparison.Ordinal)
            && item.Message.Contains("Thursday", StringComparison.Ordinal)
            && item.Message.Contains("Monday, Wednesday, Friday", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PreviewAsync_RejectsDisabledBlockAndSuggestsValidAlternative()
    {
        var preview = await PreviewAvailability("Monday", "09:20-10:10");

        Assert.False(preview.CanConfirm);
        Assert.Contains(preview.Errors, item => item.Message.Contains("09:20-10:10", StringComparison.Ordinal)
            && item.Message.Contains("disabled", StringComparison.OrdinalIgnoreCase)
            && item.Message.Contains("suggested valid block for Monday: 10:10-11:30", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("8:00–9:20 AM", "Monday 08:00-09:20")]
    [InlineData("8:00-9:20 AM", "Monday 08:00-09:20")]
    [InlineData("8:00—9:20 AM", "Monday 08:00-09:20")]
    [InlineData("  8:00  –  9:20 AM  ", "Monday 08:00-09:20")]
    [InlineData("08:00-09:20", "Monday 08:00-09:20")]
    [InlineData("10:10–11:30 AM", "Monday 10:10-11:30")]
    [InlineData("1:30–2:50 PM", "Tuesday 13:30-14:50")]
    [InlineData("11:40 AM–1:00 PM", "Wednesday 11:40-13:00")]
    public async Task PreviewAsync_NormalizesDisplayLabels(string timeBlock, string expected)
    {
        var day = expected.Split(' ')[0];
        var preview = await PreviewAvailability(day, timeBlock);

        Assert.True(preview.CanConfirm);
        Assert.Equal(expected, Assert.Single(Assert.Single(preview.Batch.InstructorAvailability).AvailableBlocks));
    }

    [Fact]
    public async Task PreviewAsync_ReportsUsefulErrorForInvalidTimeFormat()
    {
        var preview = await PreviewAvailability("Monday", "eight to nine");
        var issue = Assert.Single(preview.Errors);

        Assert.False(preview.CanConfirm);
        Assert.Equal("InstructorAvailability", issue.Source);
        Assert.Equal(2, issue.Row);
        Assert.Contains("Ada Lovelace", issue.Message, StringComparison.Ordinal);
        Assert.Contains("unrecognized", issue.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Monday", issue.Message, StringComparison.Ordinal);
        Assert.Contains("Could not normalize", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfirmAsync_DoesNotSaveDisabledInstructorAvailability()
    {
        var instructors = CreateInstructorRepository();
        var availabilityRepository = new FakeInstructorAvailabilityRepository();
        var service = CreateService(instructors: instructors, instructorAvailability: availabilityRepository);
        var batch = new ScheduleImportBatch
        {
            Semester = TestDataFactory.Fall,
            InstructorAvailability =
            [
                new() { InstructorEmail = "ada@example.edu", InstructorId = "instructor-1", Semester = TestDataFactory.Fall, AvailableBlocks = ["Monday 09:20-10:10"] }
            ]
        };

        var summary = await service.ConfirmAsync(batch);

        Assert.NotEmpty(summary.Errors);
        Assert.Empty(availabilityRepository.Items);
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

    private static async Task<ScheduleImportPreview> PreviewAvailability(string day, string timeBlock)
    {
        var content = $"InstructorName,Day,TimeBlock\nAda Lovelace,{day},{timeBlock}";
        return await CreateService(instructors: CreateInstructorRepository()).PreviewAsync(TestDataFactory.Fall,
            [Csv("InstructorAvailability.csv", content)]);
    }

    private static FakeInstructorRepository CreateInstructorRepository()
    {
        var instructors = new FakeInstructorRepository();
        instructors.Items.Add(new Instructor { Id = "instructor-1", Name = "Ada Lovelace", Email = "ada@example.edu" });
        return instructors;
    }

    private static ScheduleImportService CreateService(
        FakeOfferingRepository? offerings = null,
        FakeInstructorRepository? instructors = null,
        FakeInstructorAvailabilityRepository? instructorAvailability = null) => new(
        offerings ?? new(), instructors ?? new(), new FakeRoomRepository(),
        new FakeConstraintRepository(), new FakeScheduleBlockConfigurationRepository(), instructorAvailability ?? new());
}
