using MongoDB.Driver;
using ScheduleSpark.Api.Infrastructure;
using ScheduleSpark.Api.Models;

namespace ScheduleSpark.Api.Repositories;

public interface IOfferingRepository { Task<List<CourseOffering>> GetBySemesterAsync(string semester); Task<CourseOffering?> GetAsync(string id); Task AddAsync(CourseOffering item); Task UpdateAsync(CourseOffering item); Task DeleteBySemesterAsync(string semester); }
public interface ICourseCatalogRepository { Task<List<CourseCatalogEntry>> GetAllAsync(); Task<CourseCatalogEntry?> GetByCourseCodeAsync(string courseCode); Task AddAsync(CourseCatalogEntry item); Task UpdateAsync(CourseCatalogEntry item); }
public interface IInstructorRepository { Task<List<Instructor>> GetAllAsync(); Task<Instructor?> GetAsync(string id); Task AddAsync(Instructor item); Task UpdateAsync(Instructor item); Task DeleteAsync(string id); }
public interface IRoomRepository { Task<List<Room>> GetAllAsync(); Task<Room?> GetAsync(string id); Task AddAsync(Room item); Task UpdateAsync(Room item); Task DeleteAsync(string id); }
public interface IConstraintRepository { Task<List<SchedulingConstraint>> GetAllAsync(); Task<List<SchedulingConstraint>> GetEnabledAsync(); Task<List<SchedulingConstraint>> GetForSemesterAsync(string semester); Task<List<SchedulingConstraint>> GetEnabledForSemesterAsync(string semester); Task AddAsync(SchedulingConstraint item); Task UpdateAsync(SchedulingConstraint item); Task DeleteAsync(string id); Task DeleteBySemesterAsync(string semester); }
public interface IScheduleBlockConfigurationRepository { Task<ScheduleBlockConfiguration> GetOrCreateAsync(string semester); Task UpdateAsync(ScheduleBlockConfiguration configuration); Task DeleteBySemesterAsync(string semester); }
public interface IInstructorAvailabilityRepository { Task<List<InstructorSemesterAvailability>> GetBySemesterAsync(string semester); Task<InstructorSemesterAvailability?> GetAsync(string instructorId, string semester); Task SaveAsync(InstructorSemesterAvailability availability); Task DeleteBySemesterAsync(string semester); }
public interface IRoomSemesterAvailabilityRepository { Task<List<RoomSemesterAvailability>> GetBySemesterAsync(string semester); Task<RoomSemesterAvailability?> GetAsync(string roomId, string semester); Task SaveAsync(RoomSemesterAvailability availability); Task DeleteBySemesterAsync(string semester); }
public interface ISemesterRepository { Task<List<AcademicSemester>> GetAllAsync(); Task<AcademicSemester?> GetAsync(string name); Task AddAsync(AcademicSemester semester); Task DeleteAsync(string name); }
public interface IDraftRepository { Task<List<ScheduleDraft>> GetAllAsync(); Task<ScheduleDraft?> GetAsync(string id); Task AddAsync(ScheduleDraft draft); Task UpdateAsync(ScheduleDraft draft); Task DeleteAsync(string id); Task DeleteBySemesterAsync(string semester); }
public interface IDraftVersionRepository { Task<List<ScheduleDraftVersion>> GetByDraftIdAsync(string draftId); Task<ScheduleDraftVersion?> GetAsync(string draftId, int versionNumber); Task AddAsync(ScheduleDraftVersion version); Task DeleteByDraftIdAsync(string draftId); }

public sealed class OfferingRepository(MongoDbContext db) : IOfferingRepository
{
    public Task<List<CourseOffering>> GetBySemesterAsync(string semester) => db.Offerings.Find(x => x.Semester == semester).ToListAsync();
    public async Task<CourseOffering?> GetAsync(string id) => await db.Offerings.Find(x => x.Id == id).FirstOrDefaultAsync();
    public Task AddAsync(CourseOffering item) => db.Offerings.InsertOneAsync(item);
    public Task UpdateAsync(CourseOffering item) => db.Offerings.ReplaceOneAsync(x => x.Id == item.Id, item);
    public Task DeleteBySemesterAsync(string semester) => db.Offerings.DeleteManyAsync(x => x.Semester == semester);
}
public sealed class CourseCatalogRepository(MongoDbContext db) : ICourseCatalogRepository
{
    public Task<List<CourseCatalogEntry>> GetAllAsync() => db.CourseCatalog.Find(_ => true).SortBy(x => x.CourseCode).ToListAsync();
    public async Task<CourseCatalogEntry?> GetByCourseCodeAsync(string courseCode) => await db.CourseCatalog.Find(x => x.CourseCode.ToLower() == courseCode.ToLower()).FirstOrDefaultAsync();
    public Task AddAsync(CourseCatalogEntry item) => db.CourseCatalog.InsertOneAsync(item);
    public Task UpdateAsync(CourseCatalogEntry item) => db.CourseCatalog.ReplaceOneAsync(x => x.Id == item.Id, item);
}
public sealed class InstructorRepository(MongoDbContext db) : IInstructorRepository
{
    public Task<List<Instructor>> GetAllAsync() => db.Instructors.Find(_ => true).ToListAsync();
    public async Task<Instructor?> GetAsync(string id) => await db.Instructors.Find(x => x.Id == id).FirstOrDefaultAsync();
    public Task AddAsync(Instructor item) => db.Instructors.InsertOneAsync(item);
    public Task UpdateAsync(Instructor item) => db.Instructors.ReplaceOneAsync(x => x.Id == item.Id, item);
    public Task DeleteAsync(string id) => db.Instructors.DeleteOneAsync(x => x.Id == id);
}
public sealed class RoomRepository(MongoDbContext db) : IRoomRepository
{
    public Task<List<Room>> GetAllAsync() => db.Rooms.Find(_ => true).ToListAsync();
    public async Task<Room?> GetAsync(string id) => await db.Rooms.Find(x => x.Id == id).FirstOrDefaultAsync();
    public Task AddAsync(Room item) => db.Rooms.InsertOneAsync(item);
    public Task UpdateAsync(Room item) => db.Rooms.ReplaceOneAsync(x => x.Id == item.Id, item);
    public Task DeleteAsync(string id) => db.Rooms.DeleteOneAsync(x => x.Id == id);
}
public sealed class ConstraintRepository(MongoDbContext db) : IConstraintRepository
{
    public Task<List<SchedulingConstraint>> GetAllAsync() => db.Constraints.Find(x => x.Semester == "").SortBy(x => x.Priority).ToListAsync();
    public Task<List<SchedulingConstraint>> GetEnabledAsync() => db.Constraints.Find(x => x.Enabled && x.Semester == "").SortBy(x => x.Priority).ToListAsync();
    public async Task<List<SchedulingConstraint>> GetForSemesterAsync(string semester)
    {
        var scoped = await db.Constraints.Find(x => x.Semester == semester).SortBy(x => x.Priority).ToListAsync();
        return scoped.Count > 0 ? scoped : await GetAllAsync();
    }
    public async Task<List<SchedulingConstraint>> GetEnabledForSemesterAsync(string semester) => (await GetForSemesterAsync(semester)).Where(item => item.Enabled).OrderBy(item => item.Priority).ToList();
    public Task AddAsync(SchedulingConstraint item) => db.Constraints.InsertOneAsync(item);
    public Task UpdateAsync(SchedulingConstraint item) => db.Constraints.ReplaceOneAsync(x => x.Id == item.Id, item);
    public Task DeleteAsync(string id) => db.Constraints.DeleteOneAsync(x => x.Id == id);
    public Task DeleteBySemesterAsync(string semester) => db.Constraints.DeleteManyAsync(x => x.Semester == semester);
}
public sealed class ScheduleBlockConfigurationRepository(MongoDbContext db) : IScheduleBlockConfigurationRepository
{
    public async Task<ScheduleBlockConfiguration> GetOrCreateAsync(string semester)
    {
        var existing = await db.ScheduleBlockConfigurations.Find(x => x.Semester == semester).FirstOrDefaultAsync();
        if (existing is not null)
        {
            var stored = existing.Blocks ?? [];
            var defaults = UniversityScheduleBlocks.Defaults();
            existing.Blocks = defaults.Select(rule =>
            {
                var prior = stored.FirstOrDefault(block => block.TimeBlock.Equals(rule.TimeBlock, StringComparison.OrdinalIgnoreCase));
                if (prior is null) return rule;
                rule.Enabled = rule.Enabled && prior.Enabled;
                rule.CourseTypes = rule.Enabled
                    ? prior.CourseTypes.Where(type => rule.CourseTypes.Contains(type, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    : [];
                return rule;
            }).ToList();
            if (!System.Text.Json.JsonSerializer.Serialize(stored).Equals(System.Text.Json.JsonSerializer.Serialize(existing.Blocks), StringComparison.Ordinal))
                await db.ScheduleBlockConfigurations.ReplaceOneAsync(x => x.Semester == semester, existing);
            return existing;
        }
        var configuration = new ScheduleBlockConfiguration { Semester = semester, Blocks = UniversityScheduleBlocks.Defaults() };
        await db.ScheduleBlockConfigurations.InsertOneAsync(configuration);
        return configuration;
    }
    public Task UpdateAsync(ScheduleBlockConfiguration configuration) => db.ScheduleBlockConfigurations.ReplaceOneAsync(x => x.Semester == configuration.Semester, configuration, new ReplaceOptions { IsUpsert = true });
    public Task DeleteBySemesterAsync(string semester) => db.ScheduleBlockConfigurations.DeleteManyAsync(x => x.Semester == semester);
}

public sealed class InstructorAvailabilityRepository(MongoDbContext db)
    : IInstructorAvailabilityRepository
{
    public Task<List<InstructorSemesterAvailability>> GetBySemesterAsync(
        string semester) =>
        db.InstructorSemesterAvailabilities
            .Find(x => x.Semester == semester)
            .ToListAsync();

    public async Task<InstructorSemesterAvailability?> GetAsync(
        string instructorId, string semester) =>
        await db.InstructorSemesterAvailabilities
            .Find(x => x.InstructorId == instructorId &&
                       x.Semester == semester)
            .FirstOrDefaultAsync();

    public Task SaveAsync(InstructorSemesterAvailability availability)
    {
        var filter = Builders<InstructorSemesterAvailability>.Filter.And(
            Builders<InstructorSemesterAvailability>.Filter.Eq(
                x => x.InstructorId, availability.InstructorId),
            Builders<InstructorSemesterAvailability>.Filter.Eq(
                x => x.Semester, availability.Semester)
        );

        var update = Builders<InstructorSemesterAvailability>.Update
            .Set(x => x.InstructorId, availability.InstructorId)
            .Set(x => x.Semester, availability.Semester)
            .Set(x => x.AvailableBlocks, availability.AvailableBlocks)
            .Set(x => x.MaximumCourseLoad, availability.MaximumCourseLoad)
            .Set(x => x.PreferredCourses, availability.PreferredCourses)
            .Set(x => x.PreferredDays, availability.PreferredDays)
            .Set(x => x.PreferredTimeBlocks, availability.PreferredTimeBlocks);

        return db.InstructorSemesterAvailabilities.UpdateOneAsync(
            filter,
            update,
            new UpdateOptions { IsUpsert = true }
        );
    }

    public Task DeleteBySemesterAsync(string semester) =>
        db.InstructorSemesterAvailabilities.DeleteManyAsync(
            x => x.Semester == semester);
}

public sealed class RoomSemesterAvailabilityRepository(MongoDbContext db) : IRoomSemesterAvailabilityRepository
{
    public Task<List<RoomSemesterAvailability>> GetBySemesterAsync(string semester) => db.RoomSemesterAvailabilities.Find(x => x.Semester == semester).ToListAsync();
    public async Task<RoomSemesterAvailability?> GetAsync(string roomId, string semester) => await db.RoomSemesterAvailabilities.Find(x => x.RoomId == roomId && x.Semester == semester).FirstOrDefaultAsync();
    
public Task SaveAsync(RoomSemesterAvailability availability)
{
    var filter = Builders<RoomSemesterAvailability>.Filter.And(
        Builders<RoomSemesterAvailability>.Filter.Eq(
            x => x.RoomId, availability.RoomId),
        Builders<RoomSemesterAvailability>.Filter.Eq(
            x => x.Semester, availability.Semester)
    );

    var update = Builders<RoomSemesterAvailability>.Update
        .Set(x => x.AvailableBlocks, availability.AvailableBlocks);

    return db.RoomSemesterAvailabilities.UpdateOneAsync(
        filter,
        update,
        new UpdateOptions { IsUpsert = true }
    );
}
    public Task DeleteBySemesterAsync(string semester) => db.RoomSemesterAvailabilities.DeleteManyAsync(x => x.Semester == semester);
}
public sealed class SemesterRepository(MongoDbContext db) : ISemesterRepository
{
    public Task<List<AcademicSemester>> GetAllAsync() => db.Semesters.Find(_ => true).SortBy(x => x.Year).ToListAsync();
    public async Task<AcademicSemester?> GetAsync(string name) => await db.Semesters.Find(x => x.Name == name).FirstOrDefaultAsync();
    public Task AddAsync(AcademicSemester semester) => db.Semesters.InsertOneAsync(semester);
    public Task DeleteAsync(string name) => db.Semesters.DeleteOneAsync(x => x.Name == name);
}
public sealed class DraftRepository(MongoDbContext db) : IDraftRepository
{
    public Task<List<ScheduleDraft>> GetAllAsync() => db.Drafts.Find(_ => true).SortByDescending(x => x.CreatedAtUtc).ToListAsync();
    public async Task<ScheduleDraft?> GetAsync(string id) => await db.Drafts.Find(x => x.Id == id).FirstOrDefaultAsync();
    public Task AddAsync(ScheduleDraft draft) => db.Drafts.InsertOneAsync(draft);
    public Task UpdateAsync(ScheduleDraft draft) => db.Drafts.ReplaceOneAsync(x => x.Id == draft.Id, draft);
    public Task DeleteAsync(string id) => db.Drafts.DeleteOneAsync(x => x.Id == id);
    public Task DeleteBySemesterAsync(string semester) => db.Drafts.DeleteManyAsync(x => x.Semester == semester);
}
public sealed class DraftVersionRepository(MongoDbContext db) : IDraftVersionRepository
{
    public Task<List<ScheduleDraftVersion>> GetByDraftIdAsync(string draftId) => db.DraftVersions.Find(x => x.DraftId == draftId).SortByDescending(x => x.VersionNumber).ToListAsync();
    public async Task<ScheduleDraftVersion?> GetAsync(string draftId, int versionNumber) => await db.DraftVersions.Find(x => x.DraftId == draftId && x.VersionNumber == versionNumber).FirstOrDefaultAsync();
    public Task AddAsync(ScheduleDraftVersion version) => db.DraftVersions.InsertOneAsync(version);
    public Task DeleteByDraftIdAsync(string draftId) => db.DraftVersions.DeleteManyAsync(x => x.DraftId == draftId);
}
