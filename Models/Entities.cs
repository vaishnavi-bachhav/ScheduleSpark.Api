using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ScheduleSpark.Api.Models;

public abstract class MongoEntity
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();
}

public sealed class AcademicSemester : MongoEntity
{
    public string Name { get; set; } = "";
    public string Term { get; set; } = "";
    public int Year { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ApplicationUser : MongoEntity
{
    public string GoogleSubjectId { get; set; } = "";
    public string Email { get; set; } = "";
    public bool EmailVerified { get; set; }
    public string Name { get; set; } = "";
    public string ProfilePicture { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastLoginAt { get; set; } = DateTime.UtcNow;
}

public sealed class RoomSemesterAvailability : MongoEntity
{
    public string RoomId { get; set; } = "";
    public string Semester { get; set; } = "";
    public List<string> AvailableBlocks { get; set; } = [];
}

public sealed class CourseOffering : MongoEntity
{
    public string CatalogCourseId { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public string CourseTitle { get; set; } = "";
    public string Semester { get; set; } = "Fall 2026";
    public string ProgramLevel { get; set; } = "Graduate";

    public int Credits { get; set; }
    public int HistoricalEnrollment { get; set; }
    public int PredictedEnrollment { get; set; }
    public int NumberOfSections { get; set; } = 1;
    public List<string> RequiredEquipment { get; set; } = [];
    public string? CrossListedWith { get; set; }
    public string? CoLocationGroup { get; set; }
}

public sealed class CourseCatalogEntry : MongoEntity
{
    public string CourseCode { get; set; } = "";
    public string CourseTitle { get; set; } = "";
    public string ProgramLevel { get; set; } = "Graduate";
    public int Credits { get; set; }
    public List<string> RequiredEquipment { get; set; } = [];
}

public sealed class Instructor : MongoEntity
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string AcademicRank { get; set; } = "";
    public List<string> QualifiedCourses { get; set; } = [];
    public List<string> PreferredCourses { get; set; } = [];
    public List<string> PreferredTimeBlocks { get; set; } = [];
    public List<string> AvailableBlocks { get; set; } = [];
    public int MaximumCourseLoad { get; set; } = 2;
    public bool PrefersBackToBack { get; set; }
    [BsonIgnore]
    public List<string>? SemesterAvailableBlocks { get; set; }
    [BsonIgnore]
    public int? SemesterMaximumCourseLoad { get; set; }
    [BsonIgnore]
    public List<string>? SemesterPreferredCourses { get; set; }
    [BsonIgnore]
    public List<string>? SemesterPreferredDays { get; set; }
    [BsonIgnore]
    public List<string>? SemesterPreferredTimeBlocks { get; set; }
}

public sealed class InstructorSemesterAvailability : MongoEntity
{
    public string InstructorId { get; set; } = "";
    public string Semester { get; set; } = "";
    public List<string> AvailableBlocks { get; set; } = [];
    public int? MaximumCourseLoad { get; set; }
    public List<string> PreferredCourses { get; set; } = [];
    public List<string> PreferredDays { get; set; } = [];
    public List<string> PreferredTimeBlocks { get; set; } = [];
}

public sealed class Room : MongoEntity
{
    public string RoomNumber { get; set; } = "";
    public string Building { get; set; } = "";
    public int Capacity { get; set; }
    public string RoomType { get; set; } = "Lecture";
    public List<string> Equipment { get; set; } = [];
    public List<string> AvailableBlocks { get; set; } = [];
}

public sealed class SchedulingConstraint : MongoEntity
{
    public string Semester { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Type { get; set; } = "Required";
    public int Priority { get; set; } = 1;
    public bool Enabled { get; set; } = true;
    public string Source { get; set; } = "Department rule";
}

public sealed class ScheduleBlockConfiguration : MongoEntity
{
    public string Semester { get; set; } = "Fall 2026";
    public List<UniversityScheduleBlock> Blocks { get; set; } = [];
}

public sealed class UniversityScheduleBlock
{
    public string TimeBlock { get; set; } = "";
    public string Label { get; set; } = "";
    public string Category { get; set; } = "Normal";
    public List<string> CourseTypes { get; set; } = ["Lecture"];
    public bool Enabled { get; set; } = true;
    public List<string> AvailableDays { get; set; } = [];
    public List<string> ReservedDays { get; set; } = [];
    public string ReservationLabel { get; set; } = "";
}

public static class UniversityScheduleBlocks
{
    public static List<UniversityScheduleBlock> Defaults()
    {
        string[] mwf = ["Monday", "Wednesday", "Friday"];
        string[] tth = ["Tuesday", "Thursday"];
        string[] weekdays = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];
        static UniversityScheduleBlock Block(string time, string label, string[] days, string category = "Normal", string[]? reserved = null, string reservation = "") => new()
        {
            TimeBlock = time, Label = label, AvailableDays = [.. days], Category = category,
            ReservedDays = reserved is null ? [] : [.. reserved], ReservationLabel = reservation,
            Enabled = days.Length > 0, CourseTypes = days.Length > 0 ? ["Lecture"] : []
        };
        return [
            Block("07:30-08:50", "7:30–8:50 AM", tth),
            Block("08:00-09:20", "8:00–9:20 AM", mwf),
            Block("09:00-10:20", "9:00–10:20 AM", tth),
            Block("09:20-10:10", "9:20–10:10 AM · Not available", []),
            Block("10:10-11:30", "10:10–11:30 AM", mwf),
            Block("10:30-11:50", "10:30–11:50 AM", tth),
            Block("11:40-13:00", "11:40 AM–1:00 PM", mwf),
            Block("12:00-13:20", "12:00–1:20 PM", tth),
            Block("13:10-14:30", "1:10–2:30 PM", ["Friday"], reserved: ["Monday", "Wednesday"], reservation: "Reserved for meetings"),
            Block("13:30-14:50", "1:30–2:50 PM", tth),
            Block("15:00-16:20", "3:00–4:20 PM", weekdays),
            Block("16:30-17:50", "4:30–5:50 PM", weekdays),
            Block("18:00-19:20", "6:00–7:20 PM", weekdays, "Evening"),
            Block("19:30-20:50", "7:30–8:50 PM", weekdays, "Evening"),
            new() { TimeBlock = "ASYNC", Label = "Asynchronous", Category = "Asynchronous", AvailableDays = ["Asynchronous"] },
        ];
    }
}

public static class UniversityScheduleRules
{
    public const int MaximumParallelCoursesPerBlock = 4;
    public const int StandardMeetingDurationMinutes = 80;
    public const int ExtendedMeetingDurationMinutes = 170;

    public static bool IsAvailable(UniversityScheduleBlock block, string day) =>
        block.Enabled && block.CourseTypes.Contains("Lecture", StringComparer.OrdinalIgnoreCase)
        && (block.AvailableDays.Count == 0 && !block.ReservedDays.Contains(day, StringComparer.OrdinalIgnoreCase)
            || block.AvailableDays.Contains(day, StringComparer.OrdinalIgnoreCase))
        && !block.ReservedDays.Contains(day, StringComparer.OrdinalIgnoreCase);

    public static List<UniversityScheduleBlock>? GetMeetingBlocks(string startTimeBlock, string day, int durationMinutes, IEnumerable<UniversityScheduleBlock> blocks)
    {
        var available = blocks.Where(block => IsAvailable(block, day)).ToList();
        var start = available.FirstOrDefault(block => block.TimeBlock.Equals(startTimeBlock, StringComparison.OrdinalIgnoreCase));
        if (start is null) return null;
        if (durationMinutes == StandardMeetingDurationMinutes) return [start];
        if (durationMinutes != ExtendedMeetingDurationMinutes || !TryGetTimes(start.TimeBlock, out var startMinute, out var endMinute)
            || endMinute - startMinute != StandardMeetingDurationMinutes) return null;

        var next = available.FirstOrDefault(block => TryGetTimes(block.TimeBlock, out var nextStart, out var nextEnd)
            && nextStart == endMinute + 10 && nextEnd - nextStart == StandardMeetingDurationMinutes);
        return next is null ? null : [start, next];
    }

    private static bool TryGetTimes(string timeBlock, out int start, out int end)
    {
        start = end = 0;
        var parts = timeBlock.Split('-', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && TryGetMinute(parts[0], out start) && TryGetMinute(parts[1], out end);
    }

    private static bool TryGetMinute(string time, out int minute)
    {
        minute = 0;
        var parts = time.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var hour) || !int.TryParse(parts[1], out var minutes)
            || hour is < 0 or > 23 || minutes is < 0 or > 59) return false;
        minute = hour * 60 + minutes;
        return true;
    }
}

public sealed class ScheduledSection
{
    public string CourseOfferingId { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public int SectionNumber { get; set; } = 1;
    public string InstructorId { get; set; } = "";
    public string InstructorName { get; set; } = "";
    public string RoomId { get; set; } = "";
    public string RoomNumber { get; set; } = "";
    public string Day { get; set; } = "";
    public List<string> MeetingDays { get; set; } = [];
    public string TimeBlock { get; set; } = "";
    public int DurationMinutes { get; set; } = UniversityScheduleRules.StandardMeetingDurationMinutes;
}

public sealed class ScheduleDraft : MongoEntity
{
    public string Name { get; set; } = "";
    public string Semester { get; set; } = "Fall 2026";
    public List<ScheduledSection> Sections { get; set; } = [];
    public int RequiredViolationCount { get; set; }
    public double PreferenceScore { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastModifiedAtUtc { get; set; } = DateTime.UtcNow;
    public int VersionNumber { get; set; } = 1;
}

public sealed class ScheduleDraftVersion : MongoEntity
{
    public string DraftId { get; set; } = "";
    public int VersionNumber { get; set; }
    public DateTime ModifiedAtUtc { get; set; } = DateTime.UtcNow;
    public ScheduleDraft Snapshot { get; set; } = new();
}

public sealed class ConflictDetail
{
    public string Code { get; set; } = "";
    public string Severity { get; set; } = "Required";
    public string CourseCode { get; set; } = "";
    public List<string> AffectedCourseCodes { get; set; } = [];
    public string Category { get; set; } = "";
    public string Message { get; set; } = "";
    public string SuggestedAction { get; set; } = "Review the assignment and regenerate the draft.";
}
