using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Repositories;
using ScheduleSpark.Api.Services;

namespace ScheduleSpark.Api.Tests.TestDoubles;

public sealed class FakeConflictService(List<ConflictDetail>? details = null) : IConflictService
{
    public List<ConflictDetail> Details { get; } = details ?? [];
    public Task<List<string>> ValidateAsync(ScheduleDraft draft) => Task.FromResult(Details.Select(item => item.Message).ToList());
    public Task<List<ConflictDetail>> ValidateDetailedAsync(ScheduleDraft draft) => Task.FromResult(Details.ToList());
}

public sealed class FakeOfferingRepository : IOfferingRepository
{
    public List<CourseOffering> Items { get; } = [];
    public Task<List<CourseOffering>> GetBySemesterAsync(string semester) => Task.FromResult(Items.Where(x => x.Semester == semester).ToList());
    public Task<CourseOffering?> GetAsync(string id) => Task.FromResult(Items.FirstOrDefault(x => x.Id == id));
    public Task AddAsync(CourseOffering item) { Items.Add(item); return Task.CompletedTask; }
    public Task UpdateAsync(CourseOffering item) { Replace(Items, item, x => x.Id); return Task.CompletedTask; }
    public Task DeleteBySemesterAsync(string semester) { Items.RemoveAll(x => x.Semester == semester); return Task.CompletedTask; }
    private static void Replace<T>(List<T> list, T item, Func<T, string> id) { var index = list.FindIndex(x => id(x) == id(item)); if (index >= 0) list[index] = item; }
}

public sealed class FakeCourseCatalogRepository : ICourseCatalogRepository
{
    public List<CourseCatalogEntry> Items { get; } = [];
    public Task<List<CourseCatalogEntry>> GetAllAsync() => Task.FromResult(Items.ToList());
    public Task<CourseCatalogEntry?> GetByCourseCodeAsync(string courseCode) => Task.FromResult(Items.FirstOrDefault(x => x.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase)));
    public Task AddAsync(CourseCatalogEntry item) { Items.Add(item); return Task.CompletedTask; }
    public Task UpdateAsync(CourseCatalogEntry item) { var index = Items.FindIndex(x => x.Id == item.Id); if (index >= 0) Items[index] = item; return Task.CompletedTask; }
}

public sealed class FakeInstructorRepository : IInstructorRepository
{
    public List<Instructor> Items { get; } = [];
    public Task<List<Instructor>> GetAllAsync() => Task.FromResult(Items.ToList());
    public Task<Instructor?> GetAsync(string id) => Task.FromResult(Items.FirstOrDefault(x => x.Id == id));
    public Task AddAsync(Instructor item) { Items.Add(item); return Task.CompletedTask; }
    public Task UpdateAsync(Instructor item) { var index = Items.FindIndex(x => x.Id == item.Id); if (index >= 0) Items[index] = item; return Task.CompletedTask; }
    public Task DeleteAsync(string id) { Items.RemoveAll(x => x.Id == id); return Task.CompletedTask; }
}

public sealed class FakeRoomRepository : IRoomRepository
{
    public List<Room> Items { get; } = [];
    public Task<List<Room>> GetAllAsync() => Task.FromResult(Items.ToList());
    public Task<Room?> GetAsync(string id) => Task.FromResult(Items.FirstOrDefault(x => x.Id == id));
    public Task AddAsync(Room item) { Items.Add(item); return Task.CompletedTask; }
    public Task UpdateAsync(Room item) { var index = Items.FindIndex(x => x.Id == item.Id); if (index >= 0) Items[index] = item; return Task.CompletedTask; }
    public Task DeleteAsync(string id) { Items.RemoveAll(x => x.Id == id); return Task.CompletedTask; }
}

public sealed class FakeLaboratoryRepository : ILaboratoryRepository
{
    public List<Laboratory> Items { get; } = [];
    public Task<List<Laboratory>> GetAllAsync() => Task.FromResult(Items.ToList());
    public Task<List<Laboratory>> GetBySemesterAsync(string semester) => Task.FromResult(Items.Where(x => x.Semester == semester).ToList());
    public Task AddAsync(Laboratory item) { Items.Add(item); return Task.CompletedTask; }
    public Task UpdateAsync(Laboratory item) { var index = Items.FindIndex(x => x.Id == item.Id); if (index >= 0) Items[index] = item; return Task.CompletedTask; }
    public Task DeleteBySemesterAsync(string semester) { Items.RemoveAll(x => x.Semester == semester); return Task.CompletedTask; }
}

public sealed class FakeConstraintRepository : IConstraintRepository
{
    public List<SchedulingConstraint> Items { get; } = [];
    public Task<List<SchedulingConstraint>> GetAllAsync() => Task.FromResult(Items.Where(x => x.Semester == "").ToList());
    public Task<List<SchedulingConstraint>> GetEnabledAsync() => Task.FromResult(Items.Where(x => x.Semester == "" && x.Enabled).ToList());
    public Task<List<SchedulingConstraint>> GetForSemesterAsync(string semester) => Task.FromResult(Items.Where(x => x.Semester == semester || x.Semester == "").ToList());
    public Task<List<SchedulingConstraint>> GetEnabledForSemesterAsync(string semester) => Task.FromResult(Items.Where(x => (x.Semester == semester || x.Semester == "") && x.Enabled).ToList());
    public Task AddAsync(SchedulingConstraint item) { Items.Add(item); return Task.CompletedTask; }
    public Task UpdateAsync(SchedulingConstraint item) { var index = Items.FindIndex(x => x.Id == item.Id); if (index >= 0) Items[index] = item; return Task.CompletedTask; }
    public Task DeleteAsync(string id) { Items.RemoveAll(x => x.Id == id); return Task.CompletedTask; }
    public Task DeleteBySemesterAsync(string semester) { Items.RemoveAll(x => x.Semester == semester); return Task.CompletedTask; }
}

public sealed class FakeScheduleBlockConfigurationRepository : IScheduleBlockConfigurationRepository
{
    public Dictionary<string, ScheduleBlockConfiguration> Items { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Task<ScheduleBlockConfiguration> GetOrCreateAsync(string semester)
    {
        if (!Items.TryGetValue(semester, out var value)) Items[semester] = value = new ScheduleBlockConfiguration { Semester = semester, Blocks = UniversityScheduleBlocks.Defaults() };
        return Task.FromResult(value);
    }
    public Task UpdateAsync(ScheduleBlockConfiguration configuration) { Items[configuration.Semester] = configuration; return Task.CompletedTask; }
    public Task DeleteBySemesterAsync(string semester) { Items.Remove(semester); return Task.CompletedTask; }
}

public sealed class FakeInstructorAvailabilityRepository : IInstructorAvailabilityRepository
{
    public List<InstructorSemesterAvailability> Items { get; } = [];
    public Task<List<InstructorSemesterAvailability>> GetBySemesterAsync(string semester) => Task.FromResult(Items.Where(x => x.Semester == semester).ToList());
    public Task<InstructorSemesterAvailability?> GetAsync(string instructorId, string semester) => Task.FromResult(Items.FirstOrDefault(x => x.InstructorId == instructorId && x.Semester == semester));
    public Task SaveAsync(InstructorSemesterAvailability item) { var index = Items.FindIndex(x => x.InstructorId == item.InstructorId && x.Semester == item.Semester); if (index < 0) Items.Add(item); else Items[index] = item; return Task.CompletedTask; }
    public Task DeleteBySemesterAsync(string semester) { Items.RemoveAll(x => x.Semester == semester); return Task.CompletedTask; }
}

public sealed class FakeRoomSemesterAvailabilityRepository : IRoomSemesterAvailabilityRepository
{
    public List<RoomSemesterAvailability> Items { get; } = [];
    public Task<List<RoomSemesterAvailability>> GetBySemesterAsync(string semester) => Task.FromResult(Items.Where(x => x.Semester == semester).ToList());
    public Task<RoomSemesterAvailability?> GetAsync(string roomId, string semester) => Task.FromResult(Items.FirstOrDefault(x => x.RoomId == roomId && x.Semester == semester));
    public Task SaveAsync(RoomSemesterAvailability item) { var index = Items.FindIndex(x => x.RoomId == item.RoomId && x.Semester == item.Semester); if (index < 0) Items.Add(item); else Items[index] = item; return Task.CompletedTask; }
    public Task DeleteBySemesterAsync(string semester) { Items.RemoveAll(x => x.Semester == semester); return Task.CompletedTask; }
}

public sealed class FakeDraftRepository : IDraftRepository
{
    public List<ScheduleDraft> Items { get; } = [];
    public Task<List<ScheduleDraft>> GetAllAsync() => Task.FromResult(Items.Select(Clone).ToList());
    public Task<ScheduleDraft?> GetAsync(string id) => Task.FromResult(Items.FirstOrDefault(x => x.Id == id) is { } item ? Clone(item) : null);
    public Task AddAsync(ScheduleDraft draft) { Items.Add(Clone(draft)); return Task.CompletedTask; }
    public Task UpdateAsync(ScheduleDraft draft) { var index = Items.FindIndex(x => x.Id == draft.Id); if (index >= 0) Items[index] = Clone(draft); return Task.CompletedTask; }
    public Task DeleteAsync(string id) { Items.RemoveAll(x => x.Id == id); return Task.CompletedTask; }
    public Task DeleteBySemesterAsync(string semester) { Items.RemoveAll(x => x.Semester == semester); return Task.CompletedTask; }

    private static ScheduleDraft Clone(ScheduleDraft source) => new()
    {
        Id = source.Id, Name = source.Name, Semester = source.Semester, RequiredViolationCount = source.RequiredViolationCount,
        PreferenceScore = source.PreferenceScore, Status = source.Status, CreatedAtUtc = source.CreatedAtUtc,
        LastModifiedAtUtc = source.LastModifiedAtUtc, VersionNumber = source.VersionNumber,
        Sections = source.Sections.Select(section => new ScheduledSection
        {
            CourseOfferingId = section.CourseOfferingId, CourseCode = section.CourseCode, SectionNumber = section.SectionNumber,
            InstructorId = section.InstructorId, InstructorName = section.InstructorName, RoomId = section.RoomId, RoomNumber = section.RoomNumber,
            Day = section.Day, TimeBlock = section.TimeBlock, IsLab = section.IsLab
        }).ToList()
    };
}

public sealed class FakeDraftVersionRepository : IDraftVersionRepository
{
    public List<ScheduleDraftVersion> Items { get; } = [];
    public Task<List<ScheduleDraftVersion>> GetByDraftIdAsync(string draftId) => Task.FromResult(Items.Where(x => x.DraftId == draftId).ToList());
    public Task<ScheduleDraftVersion?> GetAsync(string draftId, int versionNumber) => Task.FromResult(Items.FirstOrDefault(x => x.DraftId == draftId && x.VersionNumber == versionNumber));
    public Task AddAsync(ScheduleDraftVersion version) { Items.Add(version); return Task.CompletedTask; }
    public Task DeleteByDraftIdAsync(string draftId) { Items.RemoveAll(x => x.DraftId == draftId); return Task.CompletedTask; }
}

public sealed class FakeSemesterRepository : ISemesterRepository
{
    public List<AcademicSemester> Items { get; } = [];
    public Task<List<AcademicSemester>> GetAllAsync() => Task.FromResult(Items.ToList());
    public Task<AcademicSemester?> GetAsync(string name) => Task.FromResult(Items.FirstOrDefault(x => x.Name == name));
    public Task AddAsync(AcademicSemester item) { Items.Add(item); return Task.CompletedTask; }
    public Task DeleteAsync(string name) { Items.RemoveAll(x => x.Name == name); return Task.CompletedTask; }
}
