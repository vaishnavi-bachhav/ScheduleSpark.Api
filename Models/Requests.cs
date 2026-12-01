namespace ScheduleSpark.Api.Models;

public sealed record CreateOfferingRequest(string CourseCode, string CourseTitle, string Semester, int Credits, int HistoricalEnrollment, int PredictedEnrollment, string? CrossListedWith, string? CoLocationGroup, List<string>? RequiredEquipment = null, int NumberOfSections = 1);
public sealed record GenerateDraftRequest(string Semester, List<string> OfferingIds);
public sealed record ValidateDraftRequest(ScheduleDraft Draft);
public sealed record EditScheduleSectionRequest(string InstructorId, string RoomId, string Day, string TimeBlock, int? SectionNumber = null, List<string>? MeetingDays = null, int DurationMinutes = UniversityScheduleRules.StandardMeetingDurationMinutes);
public sealed record SaveScheduleBlocksRequest(List<UniversityScheduleBlock> Blocks);
public sealed record SaveInstructorAvailabilityRequest(List<string> AvailableBlocks, int? MaximumCourseLoad = null, List<string>? PreferredCourses = null, List<string>? PreferredDays = null, List<string>? PreferredTimeBlocks = null);
public sealed record CreateInstructorRequest(string Name, string Email, string? AcademicRank = null, List<string>? QualifiedCourses = null, int MaximumCourseLoad = 2);
public sealed record UpdateInstructorRequest(string Name, string Email, string? AcademicRank = null, List<string>? QualifiedCourses = null);
public sealed record CreateSemesterRequest(string Name, string Term, int Year, DateTime? StartDate, DateTime? EndDate, string? CopyFromSemester, bool CopyCourseOfferings, bool CopyInstructorAvailability, bool CopyRoomAvailability, bool CopyUniversityBlocks, bool CopyConstraints);
public sealed record DeleteSemesterRequest(string ConfirmationName);
public sealed record SaveRoomAvailabilityRequest(List<string> AvailableBlocks);

public sealed class ScheduleImportBatch
{
    public string Semester { get; set; } = "";
    public List<CourseOffering> Courses { get; set; } = [];
    public List<Instructor> Instructors { get; set; } = [];
    public List<Room> Rooms { get; set; } = [];
    public List<SchedulingConstraint> Constraints { get; set; } = [];
    public List<ScheduleImportAvailability> InstructorAvailability { get; set; } = [];
}

public sealed class ScheduleImportAvailability
{
    public string InstructorEmail { get; set; } = "";
    public string InstructorId { get; set; } = "";
    public string Semester { get; set; } = "";
    public List<string> AvailableBlocks { get; set; } = [];
}

public sealed record ScheduleImportIssue(string Severity, string Source, int Row, string Message, string Field = "");
public sealed record ScheduleImportPreview(ScheduleImportBatch Batch, List<ScheduleImportIssue> Warnings, List<ScheduleImportIssue> Errors, bool CanConfirm);
public sealed record ScheduleImportSummary(int CoursesImported, int InstructorsImported, int RoomsImported, int AvailabilityRecordsSaved, List<ScheduleImportIssue> Warnings, List<ScheduleImportIssue> Errors, int ConstraintsImported = 0);
