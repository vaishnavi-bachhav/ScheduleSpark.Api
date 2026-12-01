using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using ScheduleSpark.Api.Infrastructure;
using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Repositories;

namespace ScheduleSpark.Api.Tests.Integration;

public sealed class SchedulingApiTests
{
    [Fact(DisplayName = "IT-03 GenerateSchedule_UsesSeededResources")]
    public async Task GenerateSchedule_UsesSeededResources()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        CourseOffering offering;
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            offering = new CourseOffering { CourseCode = "IT 680", CourseTitle = "Integration Scheduling", Semester = "Spring 2032", Credits = 3, PredictedEnrollment = 18 };
            await services.GetRequiredService<IOfferingRepository>().AddAsync(offering);
            var instructor = new Instructor { Name = "Test Instructor", Email = "it680@example.edu", QualifiedCourses = [offering.CourseCode], MaximumCourseLoad = 2 };
            await services.GetRequiredService<IInstructorRepository>().AddAsync(instructor);
            await services.GetRequiredService<IInstructorAvailabilityRepository>().SaveAsync(new InstructorSemesterAvailability
            {
                InstructorId = instructor.Id, Semester = offering.Semester, AvailableBlocks = ["Monday 15:00-16:20"]
            });
            var room = new Room { RoomNumber = "IT-680", Capacity = 30, RoomType = "Lecture", Equipment = [] };
            await services.GetRequiredService<IRoomRepository>().AddAsync(room);
            await services.GetRequiredService<IRoomSemesterAvailabilityRepository>().SaveAsync(new RoomSemesterAvailability
            {
                RoomId = room.Id, Semester = offering.Semester, AvailableBlocks = ["Monday 15:00-16:20"]
            });
        }

        using var response = await client.PostAsJsonAsync("/api/schedules/generate", new { semester = offering.Semester, offeringIds = new[] { offering.Id } }, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var section = Assert.Single(json.RootElement.GetProperty("sections").EnumerateArray());

        Assert.Equal(offering.CourseCode, section.GetProperty("courseCode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(section.GetProperty("instructorId").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(section.GetProperty("roomId").GetString()));
    }

    [Fact(DisplayName = "IT-04 ValidateDraft_ReturnsDetailedConflicts")]
    public async Task ValidateDraft_ReturnsDetailedConflicts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        CourseOffering offering;
        using (var scope = factory.Services.CreateScope())
        {
            offering = new CourseOffering { CourseCode = "IT 681", CourseTitle = "Conflict Testing", Semester = "Spring 2033", Credits = 3, PredictedEnrollment = 10 };
            await scope.ServiceProvider.GetRequiredService<IOfferingRepository>().AddAsync(offering);
        }
        var draft = new ScheduleDraft
        {
            Semester = offering.Semester,
            Sections = [new ScheduledSection { CourseOfferingId = offering.Id, CourseCode = offering.CourseCode, Day = "Monday", TimeBlock = "12:00-13:20" }]
        };

        using var response = await client.PostAsJsonAsync("/api/schedules/validate", new { draft }, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var errors = json.RootElement.GetProperty("errors").EnumerateArray().ToArray();
        var error = Assert.Single(errors, item =>
            item.GetProperty("code").GetString() == "INVALID_TIME_BLOCK" &&
            item.GetProperty("category").GetString() == "University schedule");

        Assert.False(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Equal(offering.CourseCode, error.GetProperty("courseCode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("suggestedAction").GetString()));
    }

    [Fact(DisplayName = "IT-08 SemesterSpecificData_IsIsolated")]
    public async Task SemesterSpecificData_IsIsolated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOfferingRepository>().AddAsync(new CourseOffering
            {
                CourseCode = "SPRING ONLY", CourseTitle = "Isolated", Semester = "Spring 2036", Credits = 3
            });
        }

        using var response = await client.GetAsync("/api/planning/workspace/Fall%202026", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.DoesNotContain(json.RootElement.GetProperty("offerings").EnumerateArray(), item => item.GetProperty("courseCode").GetString() == "SPRING ONLY");
    }

    [Fact(DisplayName = "IT-10 EditAssignment_RejectsInvalidUniversityBlock")]
    public async Task EditAssignment_RejectsInvalidUniversityBlock()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        var draft = new ScheduleDraft
        {
            Name = "Edit test", Semester = "Fall 2026",
            Sections = [new ScheduledSection { CourseCode = "CSI 501", Day = "Monday", TimeBlock = "09:20-10:10" }]
        };
        using var save = await client.PostAsJsonAsync("/api/schedules/drafts", draft, cancellationToken);
        save.EnsureSuccessStatusCode();
        var savedDraft = (await save.Content.ReadFromJsonAsync<ScheduleDraft>(cancellationToken))!;
        var edit = new EditScheduleSectionRequest("", "", "Monday", "12:00-13:00");

        using var response = await client.PutAsJsonAsync($"/api/schedules/drafts/{savedDraft.Id}/sections/CSI%20501", edit, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.False(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Contains(json.RootElement.GetProperty("errors").EnumerateArray(), error => error.GetProperty("code").GetString() == "INVALID_TIME_BLOCK");
    }

}
