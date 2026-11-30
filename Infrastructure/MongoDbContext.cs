using Microsoft.Extensions.Options;
using MongoDB.Driver;
using ScheduleSpark.Api.Models;

namespace ScheduleSpark.Api.Infrastructure;

public sealed class MongoDbContext
{
    private readonly IMongoDatabase _database;
    public MongoDbContext(IMongoClient client, IOptions<MongoDbSettings> options)
        => _database = client.GetDatabase(options.Value.DatabaseName);

    public IMongoCollection<CourseOffering> Offerings => _database.GetCollection<CourseOffering>("offerings");
    public IMongoCollection<Instructor> Instructors => _database.GetCollection<Instructor>("instructors");
    public IMongoCollection<Room> Rooms => _database.GetCollection<Room>("rooms");
    public IMongoCollection<Laboratory> Laboratories => _database.GetCollection<Laboratory>("laboratories");
    public IMongoCollection<SchedulingConstraint> Constraints => _database.GetCollection<SchedulingConstraint>("constraints");
    public IMongoCollection<ScheduleBlockConfiguration> ScheduleBlockConfigurations => _database.GetCollection<ScheduleBlockConfiguration>("scheduleBlockConfigurations");
    public IMongoCollection<InstructorSemesterAvailability> InstructorSemesterAvailabilities => _database.GetCollection<InstructorSemesterAvailability>("instructorSemesterAvailabilities");
    public IMongoCollection<ScheduleDraft> Drafts => _database.GetCollection<ScheduleDraft>("drafts");
    public IMongoCollection<ScheduleDraftVersion> DraftVersions => _database.GetCollection<ScheduleDraftVersion>("draftVersions");
    public IMongoCollection<AcademicSemester> Semesters => _database.GetCollection<AcademicSemester>("semesters");
    public IMongoCollection<RoomSemesterAvailability> RoomSemesterAvailabilities => _database.GetCollection<RoomSemesterAvailability>("roomSemesterAvailabilities");
    public IMongoCollection<CourseCatalogEntry> CourseCatalog => _database.GetCollection<CourseCatalogEntry>("courseCatalog");
    public IMongoCollection<ApplicationUser> Users => _database.GetCollection<ApplicationUser>("users");
}
