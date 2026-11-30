using ScheduleSpark.Api.Models;

namespace ScheduleSpark.Api.Tests.TestData;

public static class TestDataFactory
{
    public const string Fall = "Fall 2026";
    public const string Spring = "Spring 2027";
    public const string Block = "09:20-10:10";

    public static CourseOffering Offering(string courseCode = "CSI 501", string semester = Fall, int enrollment = 20, bool lab = false) => new()
    {
        CourseCode = courseCode,
        CourseTitle = $"{courseCode} test course",
        Semester = semester,
        Credits = 3,
        HistoricalEnrollment = 15,
        PredictedEnrollment = enrollment,
        RequiresLab = lab,
        RequiredEquipment = lab ? ["GPU"] : []
    };

    public static Instructor InstructorFor(string courseCode = "CSI 501", int maximumLoad = 2) => new()
    {
        Id = "instructor-1",
        Name = "Ada Lovelace",
        Email = "ada@example.edu",
        QualifiedCourses = [courseCode],
        MaximumCourseLoad = maximumLoad,
        AvailableBlocks = [$"Monday {Block}"]
    };

    public static Room Room(string number = "ESB 110", int capacity = 40, string type = "Lecture") => new()
    {
        Id = "room-1",
        RoomNumber = number,
        Capacity = capacity,
        RoomType = type,
        Equipment = ["GPU"],
        AvailableBlocks = [$"Monday {Block}"]
    };

    public static ScheduledSection Section(CourseOffering offering, string day = "Monday", string timeBlock = Block, string instructorId = "instructor-1", string roomId = "room-1") => new()
    {
        CourseOfferingId = offering.Id,
        CourseCode = offering.CourseCode,
        InstructorId = instructorId,
        InstructorName = instructorId == "" ? "Instructor unassigned" : "Ada Lovelace",
        RoomId = roomId,
        RoomNumber = roomId == "" ? "Room unassigned" : "ESB 110",
        Day = day,
        TimeBlock = timeBlock,
        IsLab = offering.RequiresLab
    };

    public static SchedulingConstraint Rule(string name) => new() { Name = name, Enabled = true, Type = "Required" };
}
