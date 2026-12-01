using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Repositories;

namespace ScheduleSpark.Api.Services;

public interface IScheduleImportService
{
    Task<ScheduleImportPreview> PreviewAsync(string semester, IReadOnlyList<IFormFile> files);
    Task<ScheduleImportSummary> ConfirmAsync(ScheduleImportBatch batch);
}

public sealed class ScheduleImportService(
    IOfferingRepository offerings,
    IInstructorRepository instructors,
    IRoomRepository rooms,
    IConstraintRepository constraints,
    IScheduleBlockConfigurationRepository blockConfigurations,
    IInstructorAvailabilityRepository instructorAvailability,
    IRoomSemesterAvailabilityRepository? roomSemesterAvailability = null,
    ICourseCatalogRepository? courseCatalog = null) : IScheduleImportService
{
    private sealed record ImportTable(string Name, List<string> Headers, List<Dictionary<string, string>> Rows);
    private sealed record CourseReference(int Row, string InstructorEmail, string RoomNumber);
    private sealed record AvailabilityRow(int Row, string Email, string Name, string Semester, string Day, string TimeBlock);

    public async Task<ScheduleImportPreview> PreviewAsync(string semester, IReadOnlyList<IFormFile> files)
    {
        var warnings = new List<ScheduleImportIssue>();
        var errors = new List<ScheduleImportIssue>();
        var batch = new ScheduleImportBatch { Semester = semester };
        if (files.Count == 0)
        {
            errors.Add(new("Error", "File", 0, "Choose at least one CSV or Excel workbook."));
            return new(batch, warnings, errors, false);
        }

        var tables = new List<ImportTable>();
        var hasReadableWorkbook = false;
        foreach (var file in files)
        {
            if (file.Length > 20 * 1024 * 1024)
            {
                errors.Add(new("Error", file.FileName, 0, "Files must be 20 MB or smaller."));
                continue;
            }
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (extension == ".csv")
            {
                using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, true);
                tables.Add(ClassifyCsv(Path.GetFileNameWithoutExtension(file.FileName), await reader.ReadToEndAsync()));
            }
            else if (extension == ".xlsx")
            {
                try
                {
                    tables.AddRange(await ReadWorkbookAsync(file));
                    hasReadableWorkbook = true;
                }
                catch (InvalidDataException)
                {
                    errors.Add(new("Error", file.FileName, 0, "This file is not a valid .xlsx workbook. It may be damaged, incomplete, or a CSV/.xls file renamed to .xlsx. Re-save it as an Excel Workbook (.xlsx), or upload it as .csv."));
                }
                catch (System.Xml.XmlException)
                {
                    errors.Add(new("Error", file.FileName, 0, "The workbook contents are damaged or invalid. Open it in Excel and save a fresh copy as an Excel Workbook (.xlsx)."));
                }
            }
            else errors.Add(new("Error", file.FileName, 0, "Only .csv and .xlsx files are supported. Save older .xls workbooks as .xlsx first."));
        }

        if (tables.Count == 0)
        {
            if (errors.Count == 0) errors.Add(new("Error", "File", 0, "No supported data sheets were found."));
            return new(batch, warnings, errors, false);
        }

        if (hasReadableWorkbook)
        {
            var requiredSheets = new[] { "Courses", "Instructors", "InstructorAvailability", "Constraints" };
            foreach (var missingSheet in requiredSheets.Where(name => !tables.Any(table => table.Name == name)))
                errors.Add(new("Error", "Workbook", 0, $"Required sheet '{missingSheet}' is missing."));
        }
        if (tables.Any(table => table.Name == "UniversityBlocks"))
            errors.Add(new("Error", "UniversityBlocks", 0, "University block imports are no longer supported. Remove this sheet and manage blocks in Schedule Settings."));

        var existingCourses = await offerings.GetBySemesterAsync(semester);
        var existingInstructors = await instructors.GetAllAsync();
        var existingRooms = await rooms.GetAllAsync();
        if (roomSemesterAvailability is not null)
        {
            var savedRoomAvailability = await roomSemesterAvailability.GetBySemesterAsync(semester);
            foreach (var room in existingRooms) room.AvailableBlocks = savedRoomAvailability.FirstOrDefault(item => item.RoomId == room.Id)?.AvailableBlocks ?? [];
        }
        var existingConstraints = await constraints.GetForSemesterAsync(semester);
        var blockConfiguration = await blockConfigurations.GetOrCreateAsync(semester);
        var existingCourseByCode = existingCourses.GroupBy(x => Normalize(x.CourseCode)).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        var uploadedCourseCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var instructorByEmail = existingInstructors.Where(x => !string.IsNullOrWhiteSpace(x.Email)).GroupBy(x => NormalizeEmail(x.Email)).ToDictionary(x => x.Key, x => x.ToList(), StringComparer.OrdinalIgnoreCase);
        var roomByNumber = existingRooms.GroupBy(x => Normalize(x.RoomNumber)).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        var uploadedInstructorEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var uploadedRoomNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var instructorEmailCounts = tables.Where(x => x.Name == "Instructors")
            .SelectMany(table => table.Rows.Select(row => NormalizeEmail(Get(row, "InstructorEmail", "Email"))))
            .Where(email => email.Length > 0)
            .GroupBy(email => email, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        var schemaValid = true;
        var courseReferences = new List<CourseReference>();

        foreach (var table in tables.Where(x => x.Name == "Courses"))
        {
            if (!HasColumns(table, errors, "CourseCode", "CourseTitle", "Credits", "PredictedEnrollment")) schemaValid = false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rowNumber = 1;
            foreach (var row in table.Rows)
            {
                rowNumber++;
                var code = Get(row, "CourseCode", "Code");
                var title = Get(row, "CourseTitle", "Title", "CourseName");
                if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title)) { errors.Add(new("Error", table.Name, rowNumber, "Course code and course title are required.")); continue; }
                if (!seen.Add(Normalize(code)) || !uploadedCourseCodes.Add(Normalize(code))) { errors.Add(new("Error", table.Name, rowNumber, $"Course code {code} appears more than once in this upload.")); continue; }
                if (!TryInt(Get(row, "Credits"), out var credits) || credits <= 0 || !TryInt(Get(row, "PredictedEnrollment", "Enrollment"), out var predicted) || predicted < 0)
                { errors.Add(new("Error", table.Name, rowNumber, "Credits must be a positive whole number and predicted enrollment must be zero or greater.")); continue; }
                var sectionsText = Get(row, "NumberOfSections", "Sections");
                if (!string.IsNullOrWhiteSpace(sectionsText) && (!TryInt(sectionsText, out var sections) || sections < 1)) { errors.Add(new("Error", table.Name, rowNumber, "Number of sections must be a positive whole number.")); continue; }
                var historicalText = Get(row, "HistoricalEnrollment");
                if (!string.IsNullOrWhiteSpace(historicalText) && (!TryInt(historicalText, out var historical) || historical < 0)) { errors.Add(new("Error", table.Name, rowNumber, "Historical enrollment must be a whole number greater than or equal to zero.")); continue; }
                var course = new CourseOffering
                {
                    CourseCode = code.Trim(), CourseTitle = title.Trim(), Semester = semester, Credits = credits,
                    HistoricalEnrollment = int.TryParse(historicalText, out var parsedHistorical) ? parsedHistorical : 0,
                    NumberOfSections = string.IsNullOrWhiteSpace(sectionsText) ? 1 : int.Parse(sectionsText, CultureInfo.InvariantCulture),
                    PredictedEnrollment = predicted,
                    RequiredEquipment = SplitList(Get(row, "RequiredEquipment", "Equipment")),
                    CrossListedWith = NullIfEmpty(Get(row, "CrossListedWith")), CoLocationGroup = NullIfEmpty(Get(row, "CoLocationGroup")),
                };
                if (existingCourseByCode.TryGetValue(Normalize(code), out var currentCourse)) course.Id = currentCourse.Id;
                batch.Courses.Add(course);
                courseReferences.Add(new(rowNumber, NormalizeEmail(Get(row, "InstructorEmail", "InstructorEmailAddress")), Get(row, "RoomNumber", "Room")));
            }
        }

        foreach (var table in tables.Where(x => x.Name == "Instructors"))
        {
            if (!HasColumns(table, errors, "InstructorEmail", "InstructorName")) schemaValid = false;
            var rowNumber = 1;
            foreach (var row in table.Rows)
            {
                rowNumber++;
                var name = Get(row, "InstructorName", "Name");
                var email = NormalizeEmail(Get(row, "InstructorEmail", "Email"));
                if (string.IsNullOrWhiteSpace(email)) { errors.Add(new("Error", table.Name, rowNumber, "InstructorEmail is required because it uniquely identifies the instructor.", "InstructorEmail")); continue; }
                if (!Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.CultureInvariant)) { errors.Add(new("Error", table.Name, rowNumber, $"Invalid instructor email '{email}'.", "InstructorEmail")); continue; }
                if (string.IsNullOrWhiteSpace(name)) { errors.Add(new("Error", table.Name, rowNumber, "Instructor name is required.")); continue; }
                if (instructorEmailCounts.GetValueOrDefault(email) > 1) { errors.Add(new("Error", table.Name, rowNumber, $"Instructor email {email} appears more than once in this upload.", "InstructorEmail")); continue; }
                if (!uploadedInstructorEmails.Add(email)) { errors.Add(new("Error", table.Name, rowNumber, $"Instructor email {email} appears more than once in this upload.", "InstructorEmail")); continue; }
                if (instructorByEmail.TryGetValue(email, out var matches) && matches.Count > 1) { errors.Add(new("Error", table.Name, rowNumber, "This email address is associated with multiple instructor records.", "InstructorEmail")); continue; }
                if (matches is { Count: 1 } && existingInstructors.Any(x => Normalize(x.Name) == Normalize(name) && x.Id != matches[0].Id)) { errors.Add(new("Error", table.Name, rowNumber, "This email address is already used by another instructor.", "InstructorEmail")); continue; }
                var maxText = Get(row, "MaximumCourseLoad", "MaxLoad");
                if (!string.IsNullOrWhiteSpace(maxText) && (!TryInt(maxText, out var maxLoad) || maxLoad < 0)) { errors.Add(new("Error", table.Name, rowNumber, "Maximum course load must be a whole number greater than or equal to zero.")); continue; }
                if (!TryBool(Get(row, "PrefersBackToBack"), out var backToBack)) { errors.Add(new("Error", table.Name, rowNumber, "PrefersBackToBack must be true/false, yes/no, or 1/0.")); continue; }
                var instructor = new Instructor
                {
                    Email = email, Name = name.Trim(), AcademicRank = Get(row, "AcademicRank", "Rank").Trim(), QualifiedCourses = SplitList(Get(row, "QualifiedCourses")),
                    PreferredCourses = SplitList(Get(row, "PreferredCourses")), PreferredTimeBlocks = SplitList(Get(row, "PreferredTimeBlocks", "PreferredBlocks")),
                    MaximumCourseLoad = string.IsNullOrWhiteSpace(maxText) ? 2 : int.Parse(maxText, CultureInfo.InvariantCulture),
                    PrefersBackToBack = backToBack
                };
                if (matches is { Count: 1 } existingMatches) instructor.Id = existingMatches[0].Id;
                batch.Instructors.Add(instructor);
                instructorByEmail[email] = [instructor];
            }
        }

        foreach (var table in tables.Where(x => x.Name == "Rooms"))
        {
            if (!HasColumns(table, errors, "RoomNumber", "Capacity", "RoomType")) schemaValid = false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rowNumber = 1;
            foreach (var row in table.Rows)
            {
                rowNumber++;
                var number = Get(row, "RoomNumber", "Room");
                var type = Get(row, "RoomType", "Type");
                if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(type)) { errors.Add(new("Error", table.Name, rowNumber, "Room number and room type are required.")); continue; }
                if (!seen.Add(Normalize(number)) || !uploadedRoomNumbers.Add(Normalize(number))) { errors.Add(new("Error", table.Name, rowNumber, $"Room {number} appears more than once in this upload.")); continue; }
                if (!TryInt(Get(row, "Capacity"), out var capacity) || capacity <= 0) { errors.Add(new("Error", table.Name, rowNumber, "Room capacity must be a positive whole number.")); continue; }
                var room = new Room { RoomNumber = number.Trim(), Building = Get(row, "Building").Trim(), Capacity = capacity, RoomType = type.Trim(), Equipment = SplitList(Get(row, "Equipment")) };
                if (roomByNumber.TryGetValue(Normalize(number), out var existing)) { room.Id = existing.Id; room.AvailableBlocks = existing.AvailableBlocks; }
                batch.Rooms.Add(room);
                roomByNumber[Normalize(number)] = room;
            }
        }

        var constraintKeys = existingConstraints.GroupBy(x => Normalize(x.Name)).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var uploadedConstraintKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables.Where(x => x.Name == "Constraints"))
        {
            if (!HasColumns(table, errors, "Name")) schemaValid = false;
            var rowNumber = 1;
            foreach (var row in table.Rows)
            {
                rowNumber++;
                var name = Get(row, "ConstraintName", "Name").Trim();
                if (string.IsNullOrWhiteSpace(name) || !uploadedConstraintKeys.Add(Normalize(name)))
                { errors.Add(new("Error", table.Name, rowNumber, "Constraint name is required and must be unique in this workbook.")); continue; }
                var priorityText = Get(row, "Priority");
                if (!string.IsNullOrWhiteSpace(priorityText) && (!TryInt(priorityText, out var priority) || priority < 1))
                { errors.Add(new("Error", table.Name, rowNumber, "Priority must be a positive whole number.")); continue; }
                if (!TryBool(Get(row, "Enabled"), out var enabled))
                { errors.Add(new("Error", table.Name, rowNumber, "Enabled must be true/false, yes/no, or 1/0.")); continue; }
                var constraint = new SchedulingConstraint { Semester = semester, Name = name, Description = Get(row, "Description").Trim(), Type = NullIfEmpty(Get(row, "Type", "ConstraintType")) ?? "Required", Priority = string.IsNullOrWhiteSpace(priorityText) ? 1 : int.Parse(priorityText, CultureInfo.InvariantCulture), Enabled = enabled, Source = NullIfEmpty(Get(row, "Source")) ?? "Department rule" };
                if (constraintKeys.TryGetValue(Normalize(name), out var existingConstraint)) constraint.Id = existingConstraint.Id;
                batch.Constraints.Add(constraint);
            }
        }

        foreach (var reference in courseReferences)
        {
            if (!string.IsNullOrWhiteSpace(reference.InstructorEmail) && !instructorByEmail.ContainsKey(reference.InstructorEmail))
                warnings.Add(new("Warning", "CourseOfferings", reference.Row, $"Instructor email '{reference.InstructorEmail}' is not present in the workspace or this upload.", "InstructorEmail"));
            if (!string.IsNullOrWhiteSpace(reference.RoomNumber) && !roomByNumber.ContainsKey(Normalize(reference.RoomNumber)))
                warnings.Add(new("Warning", "Courses", reference.Row, $"Room '{reference.RoomNumber}' is not present in the workspace or this upload."));
        }

        var instructorAvailabilityRows = new List<AvailabilityRow>();
        foreach (var table in tables.Where(x => x.Name == "InstructorAvailability"))
        {
            var hasAvailabilityEmail = HasAnyColumns(table, "InstructorEmail", "Email");
            var hasAvailabilityName = HasAnyColumns(table, "InstructorName", "Name");
            if (!hasAvailabilityEmail && !hasAvailabilityName)
            {
                errors.Add(new("Error", table.Name, 1, "Provide either InstructorEmail or InstructorName.", "InstructorEmail or InstructorName"));
                schemaValid = false;
            }
            if (!HasColumns(table, errors, "Day", "TimeBlock")) schemaValid = false;
            var rowNumber = 1;
            foreach (var row in table.Rows)
            {
                rowNumber++;
                instructorAvailabilityRows.Add(new(
                    rowNumber,
                    NormalizeEmail(Get(row, "InstructorEmail", "Email", "EmailAddress")),
                    Get(row, "InstructorName", "Name", "FullName", "Instructor"),
                    Get(row, "Semester", "Term"),
                    Get(row, "Day", "Days", "MeetingDay"),
                    Get(row, "TimeBlock", "Block", "Time", "ClassTime")));
            }
        }
        var availabilityByInstructor = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var resolvedInstructors = new Dictionary<string, Instructor>(StringComparer.OrdinalIgnoreCase);
        var allInstructors = existingInstructors.ToList();
        foreach (var imported in batch.Instructors)
        {
            var existingIndex = allInstructors.FindIndex(item => item.Id == imported.Id);
            if (existingIndex >= 0) allInstructors[existingIndex] = imported;
            else allInstructors.Add(imported);
        }
        var instructorByName = allInstructors.GroupBy(item => Normalize(item.Name)).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);
        foreach (var item in instructorAvailabilityRows)
        {
            var rowSemester = string.IsNullOrWhiteSpace(item.Semester) ? semester : item.Semester.Trim();
            if (!string.Equals(rowSemester, semester.Trim(), StringComparison.OrdinalIgnoreCase)) { errors.Add(new("Error", "InstructorAvailability", item.Row, $"Semester must match the selected semester ({semester}).", "Semester")); continue; }
            Instructor? instructor = null;
            if (!string.IsNullOrWhiteSpace(item.Email) && instructorByEmail.TryGetValue(item.Email, out var instructorsForEmail))
            {
                if (instructorsForEmail.Count != 1) { errors.Add(new("Error", "InstructorAvailability", item.Row, $"Instructor email '{item.Email}' is associated with multiple instructor records.", "InstructorEmail")); continue; }
                instructor = instructorsForEmail[0];
            }
            if (instructor is null && !string.IsNullOrWhiteSpace(item.Name) && instructorByName.TryGetValue(Normalize(item.Name), out var instructorsForName))
            {
                if (instructorsForName.Count != 1) { errors.Add(new("Error", "InstructorAvailability", item.Row, $"Instructor name '{item.Name}' matches multiple records. Use InstructorEmail instead.", "InstructorName")); continue; }
                instructor = instructorsForName[0];
            }
            if (instructor is null)
            {
                var identifier = !string.IsNullOrWhiteSpace(item.Email) ? item.Email : item.Name;
                warnings.Add(new("Warning", "InstructorAvailability", item.Row, $"Unknown instructor '{identifier}'. This availability row was skipped.", "InstructorEmail or InstructorName")); continue;
            }
            if (!TryNormalizeBlock(item.Day, item.TimeBlock, blockConfiguration.Blocks, out var normalized, out var error))
            {
                errors.Add(new("Error", "InstructorAvailability", item.Row,
                    FormatInstructorAvailabilityError(instructor, item, normalized, error, blockConfiguration.Blocks), "TimeBlock"));
                continue;
            }
            if (!availabilityByInstructor.TryGetValue(instructor.Id, out var selected)) availabilityByInstructor[instructor.Id] = selected = new(StringComparer.OrdinalIgnoreCase);
            resolvedInstructors[instructor.Id] = instructor;
            selected.Add(normalized);
        }
        foreach (var (instructorId, selected) in availabilityByInstructor)
            batch.InstructorAvailability.Add(new ScheduleImportAvailability { InstructorEmail = NormalizeEmail(resolvedInstructors[instructorId].Email), InstructorId = instructorId, Semester = semester, AvailableBlocks = selected.ToList() });

        foreach (var table in tables.Where(x => x.Name == "RoomAvailability"))
        {
            if (!HasColumns(table, errors, "RoomNumber", "Day", "TimeBlock")) schemaValid = false;
            var rowNumber = 1;
            foreach (var row in table.Rows)
            {
                rowNumber++;
                var number = Get(row, "RoomNumber", "Room");
                if (string.IsNullOrWhiteSpace(number) || !roomByNumber.TryGetValue(Normalize(number), out var room))
                {
                    var knownRoomNumbers = string.Join(", ", roomByNumber.Values.Select(item => item.RoomNumber).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase));
                    var detail = string.IsNullOrWhiteSpace(number) ? "Room number is required." : $"Unknown room '{number}'.";
                    if (!string.IsNullOrWhiteSpace(knownRoomNumbers)) detail += $" Known room numbers: {knownRoomNumbers}. Check that Rooms and RoomAvailability use the same value.";
                    warnings.Add(new("Warning", "RoomAvailability", rowNumber, detail, "RoomNumber")); continue;
                }
                if (!TryNormalizeBlock(Get(row, "Day"), Get(row, "TimeBlock", "Block", "Time"), blockConfiguration.Blocks, out var normalized, out var error) || normalized.StartsWith("Asynchronous ", StringComparison.OrdinalIgnoreCase))
                { errors.Add(new("Error", "RoomAvailability", rowNumber, error.Length > 0 ? error : "Rooms cannot have asynchronous availability.")); continue; }
                if (!batch.Rooms.Contains(room))
                {
                    if (existingRooms.Any(x => x.Id == room.Id)) batch.Rooms.Add(room);
                }
                if (!room.AvailableBlocks.Contains(normalized, StringComparer.OrdinalIgnoreCase)) room.AvailableBlocks.Add(normalized);
            }
        }

        if (!tables.Any(x => x.Name is "Courses" or "Instructors" or "Rooms" or "InstructorAvailability" or "RoomAvailability" or "Constraints"))
            errors.Add(new("Error", "File", 0, "No recognized scheduling sheets were found."));
        var hasValidRecords = batch.Courses.Count + batch.Instructors.Count + batch.Rooms.Count + batch.InstructorAvailability.Count + batch.Constraints.Count > 0;
        return new(batch, warnings, errors, schemaValid && hasValidRecords && errors.Count == 0);
    }

    public async Task<ScheduleImportSummary> ConfirmAsync(ScheduleImportBatch batch)
    {
        var warnings = new List<ScheduleImportIssue>();
        var errors = new List<ScheduleImportIssue>();
        if (string.IsNullOrWhiteSpace(batch.Semester))
            return new(0, 0, 0, 0, warnings, [new("Error", "Import", 0, "Semester is required.")]);

        var existingCourses = await offerings.GetBySemesterAsync(batch.Semester);
        var knownCodes = existingCourses.GroupBy(x => Normalize(x.CourseCode)).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        var importCourseCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var course in batch.Courses)
            if (string.IsNullOrWhiteSpace(course.CourseCode) || string.IsNullOrWhiteSpace(course.CourseTitle) || course.NumberOfSections < 1 || !importCourseCodes.Add(Normalize(course.CourseCode)))
                errors.Add(new("Error", "Courses", 0, $"Course {course.CourseCode} is incomplete or duplicated in this import."));

        var existingInstructors = await instructors.GetAllAsync();
        var existingEmailGroups = existingInstructors.Where(x => !string.IsNullOrWhiteSpace(x.Email)).GroupBy(x => NormalizeEmail(x.Email), StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.ToList(), StringComparer.OrdinalIgnoreCase);
        var emailSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var instructor in batch.Instructors)
        {
            var email = NormalizeEmail(instructor.Email);
            if (string.IsNullOrWhiteSpace(instructor.Name) || !Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.CultureInvariant) || !emailSet.Add(email))
                errors.Add(new("Error", "Instructors", 0, "Each instructor needs a valid, unique email address and a name."));
            if (existingEmailGroups.TryGetValue(email, out var matches) && matches.Count > 1)
                errors.Add(new("Error", "Instructors", 0, $"Email {email} is associated with multiple instructor records."));
            if (matches is { Count: 1 } && existingInstructors.Any(x => Normalize(x.Name) == Normalize(instructor.Name) && x.Id != matches[0].Id))
                errors.Add(new("Error", "Instructors", 0, $"Email {email} is already used by another instructor."));
            instructor.Email = email;
        }
        var knownInstructorIds = existingInstructors.Select(item => item.Id).Concat(batch.Instructors.Select(item => item.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var availability in batch.InstructorAvailability)
            if (!emailSet.Contains(NormalizeEmail(availability.InstructorEmail)) && !existingEmailGroups.ContainsKey(NormalizeEmail(availability.InstructorEmail)) && (string.IsNullOrWhiteSpace(availability.InstructorId) || !knownInstructorIds.Contains(availability.InstructorId)))
                errors.Add(new("Error", "InstructorAvailability", 0, $"Instructor email {availability.InstructorEmail} was not found."));

        var existingRoomsForValidation = await rooms.GetAllAsync();
        var uploadedRoomNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var room in batch.Rooms)
            if (string.IsNullOrWhiteSpace(room.RoomNumber) || room.Capacity <= 0 || string.IsNullOrWhiteSpace(room.RoomType) || !uploadedRoomNumbers.Add(Normalize(room.RoomNumber)))
                errors.Add(new("Error", "Rooms", 0, $"Room {room.RoomNumber} is incomplete or duplicated."));

        var availableBlocks = (await blockConfigurations.GetOrCreateAsync(batch.Semester)).Blocks;
        foreach (var availability in batch.InstructorAvailability)
            if (availability.AvailableBlocks.Count == 0 || availability.AvailableBlocks.Any(selection => !IsApprovedAvailability(selection, availableBlocks)))
                errors.Add(new("Error", "InstructorAvailability", 0, "Instructor availability contains an empty or disabled block."));
        var existingConstraints = await constraints.GetForSemesterAsync(batch.Semester);
        var constraintNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var constraint in batch.Constraints)
        {
            constraint.Semester = batch.Semester;
            if (string.IsNullOrWhiteSpace(constraint.Name) || constraint.Priority < 1 || !constraintNames.Add(Normalize(constraint.Name)))
                errors.Add(new("Error", "Constraints", 0, "Constraint names must be present and unique, and priority must be positive."));
            else if (existingConstraints.FirstOrDefault(item => Normalize(item.Name) == Normalize(constraint.Name)) is { } existingConstraint)
                constraint.Id = existingConstraint.Id;
        }
        if (errors.Count > 0) return new(0, 0, 0, 0, warnings, errors);

        var coursesImported = 0;
        foreach (var course in batch.Courses)
        {
            course.Semester = batch.Semester;
            if (courseCatalog is not null)
            {
                var catalogEntry = await courseCatalog.GetByCourseCodeAsync(course.CourseCode);
                if (catalogEntry is null)
                {
                    catalogEntry = new CourseCatalogEntry { CourseCode = course.CourseCode, CourseTitle = course.CourseTitle, ProgramLevel = course.ProgramLevel, Credits = course.Credits, RequiredEquipment = [.. course.RequiredEquipment] };
                    await courseCatalog.AddAsync(catalogEntry);
                }
                course.CatalogCourseId = catalogEntry.Id;
            }
            if (knownCodes.TryGetValue(Normalize(course.CourseCode), out var existingCourse)) { course.Id = existingCourse.Id; await offerings.UpdateAsync(course); }
            else { await offerings.AddAsync(course); knownCodes[Normalize(course.CourseCode)] = course; }
            coursesImported++;
        }

        var knownInstructors = existingEmailGroups.Where(x => x.Value.Count == 1).ToDictionary(x => x.Key, x => x.Value[0], StringComparer.OrdinalIgnoreCase);
        var instructorsImported = 0;
        foreach (var instructor in batch.Instructors)
        {
            if (knownInstructors.TryGetValue(instructor.Email, out var current)) { instructor.Id = current.Id; await instructors.UpdateAsync(instructor); }
            else { await instructors.AddAsync(instructor); knownInstructors[instructor.Email] = instructor; }
            instructorsImported++;
        }

        var existingRooms = await rooms.GetAllAsync();
        var knownRooms = existingRooms.GroupBy(x => Normalize(x.RoomNumber)).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        var roomsImported = 0;
        foreach (var room in batch.Rooms)
        {
            if (string.IsNullOrWhiteSpace(room.RoomNumber) || room.Capacity <= 0 || string.IsNullOrWhiteSpace(room.RoomType)) { errors.Add(new("Error", "Rooms", 0, $"Room {room.RoomNumber} is incomplete and was not imported.")); continue; }
            if (knownRooms.TryGetValue(Normalize(room.RoomNumber), out var current)) { room.Id = current.Id; var sharedRoom = new Room { Id = room.Id, RoomNumber = room.RoomNumber, Building = room.Building, Capacity = room.Capacity, RoomType = room.RoomType, Equipment = [.. room.Equipment], AvailableBlocks = [] }; await rooms.UpdateAsync(sharedRoom); }
            else { room.Id = string.IsNullOrWhiteSpace(room.Id) ? MongoDB.Bson.ObjectId.GenerateNewId().ToString() : room.Id; var sharedRoom = new Room { Id = room.Id, RoomNumber = room.RoomNumber, Building = room.Building, Capacity = room.Capacity, RoomType = room.RoomType, Equipment = [.. room.Equipment], AvailableBlocks = [] }; await rooms.AddAsync(sharedRoom); knownRooms[Normalize(room.RoomNumber)] = sharedRoom; }
            if (roomSemesterAvailability is not null)
                await roomSemesterAvailability.SaveAsync(new RoomSemesterAvailability { RoomId = room.Id, Semester = batch.Semester, AvailableBlocks = [.. room.AvailableBlocks] });
            roomsImported++;
        }

        var availabilitySaved = 0;
        foreach (var availability in batch.InstructorAvailability)
        {
            var email = NormalizeEmail(availability.InstructorEmail);
            Instructor? instructor = null;
            if (!string.IsNullOrWhiteSpace(email)) knownInstructors.TryGetValue(email, out instructor);
            instructor ??= existingInstructors.Concat(batch.Instructors).FirstOrDefault(item => item.Id == availability.InstructorId);
            if (instructor is null) continue;
            await instructorAvailability.SaveAsync(new InstructorSemesterAvailability { InstructorId = instructor.Id, Semester = batch.Semester, AvailableBlocks = availability.AvailableBlocks });
            availabilitySaved++;
        }
        foreach (var constraint in batch.Constraints)
        {
            var existing = existingConstraints.FirstOrDefault(item => item.Id == constraint.Id || Normalize(item.Name) == Normalize(constraint.Name));
            if (existing is null) { await constraints.AddAsync(constraint); existingConstraints.Add(constraint); }
            else { constraint.Id = existing.Id; await constraints.UpdateAsync(constraint); }
        }
        return new(coursesImported, instructorsImported, roomsImported, availabilitySaved, warnings, errors, batch.Constraints.Count);
    }

    private static bool IsApprovedAvailability(string value, List<UniversityScheduleBlock> blocks)
    {
        if (!SchedulingAvailability.TryParse(value, out var day, out var time)) return false;
        var block = blocks.FirstOrDefault(x => x.Enabled && x.TimeBlock.Equals(time, StringComparison.OrdinalIgnoreCase));
        if (block is null || block.CourseTypes.Count == 0) return false;
        var async = block.Category.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase);
        return async == day.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase)
            && (async || UniversityScheduleRules.IsAvailable(block, day));
    }

    private static bool TryNormalizeBlock(string day, string timeBlock, List<UniversityScheduleBlock> blocks, out string normalized, out string error)
    {
        normalized = "";
        error = "";
        var suppliedTime = timeBlock.Trim();
        var approved = blocks.FirstOrDefault(block =>
            block.TimeBlock.Equals(suppliedTime, StringComparison.OrdinalIgnoreCase) ||
            block.Label.Equals(suppliedTime, StringComparison.OrdinalIgnoreCase));
        if (approved is null)
        {
            if (!TryNormalizeTimeBlock(suppliedTime, out var normalizedTime))
            {
                error = $"Could not normalize time block '{suppliedTime}'. Use a time range such as 08:00-09:20 or 8:00–9:20 AM.";
                return false;
            }

            normalized = normalizedTime;
            approved = blocks.FirstOrDefault(block => block.TimeBlock.Equals(normalizedTime, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            normalized = approved.TimeBlock;
        }

        if (approved is null)
        {
            error = "The normalized block is not present in the approved university schedule.";
            return false;
        }

        var normalizedTimeBlock = approved.TimeBlock;
        normalized = normalizedTimeBlock;
        if (!approved.Enabled || approved.CourseTypes.Count == 0)
        {
            error = "The normalized block is disabled.";
            return false;
        }
        var isAsync = approved.Category.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase);
        if (isAsync != day.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase)) { error = "Use the Asynchronous day only with the asynchronous block."; return false; }
        if (!isAsync && !new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }.Contains(day, StringComparer.OrdinalIgnoreCase))
        { error = $"'{day}' is not an approved scheduling day."; return false; }
        if (!isAsync && (!approved.AvailableDays.Contains(day, StringComparer.OrdinalIgnoreCase) || !UniversityScheduleRules.IsAvailable(approved, day)))
        { error = $"The normalized block is not available on {day} under the university schedule."; return false; }
        var canonicalDay = isAsync ? "Asynchronous" : new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }.First(x => x.Equals(day, StringComparison.OrdinalIgnoreCase));
        normalized = $"{canonicalDay} {approved.TimeBlock}";
        return true;
    }

    private static string FormatInstructorAvailabilityError(Instructor instructor, AvailabilityRow row, string normalized, string reason, List<UniversityScheduleBlock> blocks)
    {
        var normalizedBlock = string.IsNullOrWhiteSpace(normalized)
            ? $"unrecognized ('{row.TimeBlock.Trim()}')"
            : normalized.Split(' ', 2).Last();
        var matchingBlock = blocks.FirstOrDefault(block => block.TimeBlock.Equals(normalizedBlock, StringComparison.OrdinalIgnoreCase));
        var allowedDays = matchingBlock?.AvailableDays.Count > 0
            ? string.Join(", ", matchingBlock.AvailableDays)
            : "none";
        var message = $"Instructor '{instructor.Name}' requested normalized block '{normalizedBlock}' on {row.Day}. {reason} Allowed days for this block: {allowedDays}.";
        if (normalizedBlock == "09:20-10:10" && matchingBlock is { Enabled: false })
            message += $" The block is disabled; {GetDisabledBlockSuggestion(row.Day, normalizedBlock, blocks)}";
        return message;
    }

    private static string GetDisabledBlockSuggestion(string day, string disabledTimeBlock, List<UniversityScheduleBlock> blocks)
    {
        if (disabledTimeBlock != "09:20-10:10") return "Choose an enabled block that is available on the selected day.";
        var suggestion = blocks
            .Where(block => block.Enabled && block.CourseTypes.Count > 0
                && block.AvailableDays.Contains(day, StringComparer.OrdinalIgnoreCase)
                && UniversityScheduleRules.IsAvailable(block, day)
                && TryGetBlockStartMinutes(block.TimeBlock, out _))
            .OrderBy(block => Math.Abs(GetBlockStartMinutes(block.TimeBlock) - (9 * 60 + 20)))
            .FirstOrDefault();
        return suggestion is null
            ? "Choose another enabled block available on the selected day."
            : $"Suggested valid block for {day}: {suggestion.TimeBlock}.";
    }

    private static bool TryNormalizeTimeBlock(string value, out string normalized)
    {
        normalized = "";
        var match = Regex.Match(value ?? "", @"^\s*(?<startHour>\d{1,2}):(?<startMinute>\d{2})\s*(?<startMeridiem>AM|PM)?\s*[-–—]\s*(?<endHour>\d{1,2}):(?<endMinute>\d{2})\s*(?<endMeridiem>AM|PM)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return false;

        var startMeridiem = match.Groups["startMeridiem"].Value;
        var endMeridiem = match.Groups["endMeridiem"].Value;
        if (string.IsNullOrEmpty(startMeridiem)) startMeridiem = endMeridiem;
        if (string.IsNullOrEmpty(endMeridiem)) endMeridiem = startMeridiem;

        if (!TryConvertClock(match.Groups["startHour"].Value, match.Groups["startMinute"].Value, startMeridiem, out var startMinutes)
            || !TryConvertClock(match.Groups["endHour"].Value, match.Groups["endMinute"].Value, endMeridiem, out var endMinutes)
            || endMinutes <= startMinutes)
            return false;

        normalized = $"{startMinutes / 60:D2}:{startMinutes % 60:D2}-{endMinutes / 60:D2}:{endMinutes % 60:D2}";
        return true;
    }

    private static bool TryConvertClock(string hourText, string minuteText, string meridiem, out int minutes)
    {
        minutes = 0;
        if (!int.TryParse(hourText, NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
            || !int.TryParse(minuteText, NumberStyles.None, CultureInfo.InvariantCulture, out var minute)
            || minute > 59)
            return false;

        if (string.IsNullOrEmpty(meridiem))
        {
            if (hour > 23) return false;
        }
        else
        {
            if (hour is < 1 or > 12) return false;
            if (meridiem.Equals("AM", StringComparison.OrdinalIgnoreCase)) hour %= 12;
            else hour = hour % 12 + 12;
        }

        minutes = hour * 60 + minute;
        return true;
    }

    private static bool TryGetBlockStartMinutes(string timeBlock, out int minutes)
    {
        minutes = 0;
        var separator = timeBlock.IndexOf('-');
        if (separator < 0) return false;
        var time = timeBlock[..separator].Split(':');
        return time.Length == 2
            && int.TryParse(time[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
            && int.TryParse(time[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minute)
            && (minutes = hour * 60 + minute) >= 0;
    }

    private static int GetBlockStartMinutes(string timeBlock)
    {
        TryGetBlockStartMinutes(timeBlock, out var minutes);
        return minutes;
    }

    private static bool HasColumns(ImportTable table, List<ScheduleImportIssue> errors, params string[] required)
    {
        var headers = table.Headers.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = required.Where(column => !HeaderAliases(column).Select(Normalize).Any(headers.Contains)).ToList();
        if (missing.Count == 0) return true;
        errors.Add(new("Error", table.Name, 1, $"Missing required column(s): {string.Join(", ", missing)}.", string.Join(", ", missing)));
        return false;
    }

    private static bool HasAnyColumns(ImportTable table, params string[] possibleColumns)
    {
        var headers = table.Headers.Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return possibleColumns.SelectMany(HeaderAliases).Select(Normalize).Any(headers.Contains);
    }

    private static IEnumerable<string> HeaderAliases(string header)
    {
        var normalized = Normalize(header);
        return normalized switch
        {
            "coursecode" or "course" or "code" => ["coursecode", "course", "code", "coursenumber", "catalognumber"],
            "coursetitle" or "title" or "coursename" => ["coursetitle", "title", "coursename"],
            "instructoremail" or "email" => ["instructoremail", "email", "emailaddress", "instructoremailaddress"],
            "instructorname" or "name" => ["instructorname", "name", "fullname", "instructor", "constraintname", "constraint"],
            "constraintname" => ["constraintname", "name", "constraint"],
            "roomnumber" or "room" => ["roomnumber", "room", "roomid", "classroom", "facility"],
            "semester" or "term" => ["semester", "term", "academicterm"],
            "timeblock" or "time" or "block" => ["timeblock", "time", "block", "classtime"],
            "day" or "days" => ["day", "days", "meetingday", "meetingdays"],
            "maximumcourseload" or "maxload" => ["maximumcourseload", "maxload", "maximumload", "courseload"],
            "label" or "blocklabel" => ["label", "blocklabel", "displayname"],
            "roomtype" or "type" => ["roomtype", "type", "facilitytype"],
            "credits" or "credithours" => ["credits", "credithours"],
            "predictedenrollment" or "enrollment" => ["predictedenrollment", "enrollment", "predictedstudents"],
            _ => [normalized]
        };
    }

    private static string Get(Dictionary<string, string> row, params string[] headers)
    {
        foreach (var header in headers)
            foreach (var alias in HeaderAliases(header))
                if (row.TryGetValue(Normalize(alias), out var value)) return value.Trim();
        return "";
    }

    private static string Normalize(string value) => Regex.Replace(value ?? "", "[^A-Za-z0-9]", "").ToLowerInvariant();
    private static string NormalizeEmail(string value) => (value ?? "").Trim().ToLowerInvariant();
    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static List<string> SplitList(string value) => value.Split([';', '|', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    private static bool TryInt(string value, out int number) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    private static bool TryBool(string value, out bool result)
    {
        result = false;
        if (string.IsNullOrWhiteSpace(value)) return true;
        var normalized = value.Trim().ToLowerInvariant();
        if (normalized is "true" or "yes" or "1" or "y") { result = true; return true; }
        if (normalized is "false" or "no" or "0" or "n") return true;
        return false;
    }

    private static ImportTable ClassifyCsv(string fileName, string content)
    {
        var matrix = ParseCsv(content);
        if (matrix.Count == 0) return new(ClassifyName(fileName), [], []);
        var tableName = ClassifyName(fileName);
        if (tableName == "Unknown") tableName = ClassifyHeaders(matrix[0]);
        return MakeTable(tableName, matrix);
    }

    private static string ClassifyName(string name)
    {
        var normalized = Normalize(name);
        if (normalized.Contains("universityblock")) return "UniversityBlocks";
        if (normalized.Contains("constraint")) return "Constraints";
        if (normalized.Contains("instructoravailability")) return "InstructorAvailability";
        if (normalized.Contains("roomavailability")) return "RoomAvailability";
        if (normalized.Contains("instructor")) return "Instructors";
        if (normalized.Contains("room")) return "Rooms";
        if (normalized.Contains("course")) return "Courses";
        return "Unknown";
    }

    private static string ClassifyHeaders(List<string> headers)
    {
        var normalized = headers.Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hasTime = normalized.Contains("timeblock") || normalized.Contains("time") || normalized.Contains("block");
        if (normalized.Contains("constraintname") || (normalized.Contains("description") && normalized.Contains("priority") && normalized.Contains("enabled"))) return "Constraints";
        if (normalized.Contains("category") && normalized.Contains("label") && (normalized.Contains("timeblock") || normalized.Contains("block"))) return "UniversityBlocks";
        var hasDay = normalized.Contains("day") || normalized.Contains("days") || normalized.Contains("meetingday") || normalized.Contains("meetingdays");
        var hasInstructor = new[] { "instructoremail", "email", "emailaddress", "instructoremailaddress", "instructorname", "fullname", "name", "instructor" }.Any(normalized.Contains);
        var hasRoom = new[] { "roomnumber", "room", "roomid", "classroom", "facility" }.Any(normalized.Contains);
        if (hasInstructor && hasDay && hasTime) return "InstructorAvailability";
        if (hasRoom && hasDay && hasTime) return "RoomAvailability";
        if (new[] { "coursecode", "course", "code", "coursenumber", "catalognumber" }.Any(normalized.Contains)) return "Courses";
        if (hasRoom && normalized.Contains("capacity")) return "Rooms";
        if ((normalized.Contains("instructoremail") || normalized.Contains("email") || normalized.Contains("emailaddress")) && (normalized.Contains("instructorname") || normalized.Contains("name") || normalized.Contains("fullname") || normalized.Contains("instructor"))) return "Instructors";
        if ((normalized.Contains("name") || normalized.Contains("fullname") || normalized.Contains("instructor")) && (normalized.Contains("qualifiedcourses") || normalized.Contains("maximumcourseload"))) return "Instructors";
        return "Unknown";
    }

    private static ImportTable MakeTable(string name, List<List<string>> matrix)
    {
        if (matrix.Count == 0) return new(name, [], []);
        var headers = matrix[0].Select(Normalize).ToList();
        var rows = new List<Dictionary<string, string>>();
        foreach (var cells in matrix.Skip(1))
        {
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Count; i++) row[headers[i]] = i < cells.Count ? cells[i].Trim() : "";
            rows.Add(row);
        }
        return new(name, headers, rows);
    }

    private static List<List<string>> ParseCsv(string csv)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < csv.Length; i++)
        {
            var character = csv[i];
            if (character == '"')
            {
                if (quoted && i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (character == ',' && !quoted) { row.Add(cell.ToString()); cell.Clear(); }
            else if ((character == '\n' || character == '\r') && !quoted)
            {
                if (character == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Any(value => !string.IsNullOrWhiteSpace(value))) rows.Add(row);
                row = [];
            }
            else cell.Append(character);
        }
        row.Add(cell.ToString());
        if (row.Any(value => !string.IsNullOrWhiteSpace(value))) rows.Add(row);
        return rows;
    }

    private static async Task<List<ImportTable>> ReadWorkbookAsync(IFormFile file)
    {
        await using var stream = file.OpenReadStream();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        XNamespace spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
        var workbookEntry = archive.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("The Excel file is missing its workbook definition.");
        var relationshipsEntry = archive.GetEntry("xl/_rels/workbook.xml.rels") ?? throw new InvalidDataException("The Excel file is missing its sheet relationships.");
        var workbook = XDocument.Load(workbookEntry.Open());
        var workbookRelationships = XDocument.Load(relationshipsEntry.Open());
        var relationTargets = workbookRelationships.Root!.Elements(packageRelationships + "Relationship")
            .ToDictionary(element => (string)element.Attribute("Id")!, element => (string)element.Attribute("Target")!, StringComparer.OrdinalIgnoreCase);
        var sharedStrings = new List<string>();
        if (archive.GetEntry("xl/sharedStrings.xml") is { } sharedEntry)
        {
            var sharedDoc = XDocument.Load(sharedEntry.Open());
            sharedStrings = sharedDoc.Root!.Elements(spreadsheet + "si").Select(item => string.Concat(item.Descendants(spreadsheet + "t").Select(text => text.Value))).ToList();
        }
        var tables = new List<ImportTable>();
        foreach (var sheet in workbook.Root!.Element(spreadsheet + "sheets")!.Elements(spreadsheet + "sheet"))
        {
            var name = (string)sheet.Attribute("name")!;
            var relationId = (string)sheet.Attribute(relationships + "id")!;
            if (!relationTargets.TryGetValue(relationId, out var target)) continue;
            var path = target.StartsWith('/') ? target.TrimStart('/') : $"xl/{target}";
            path = path.Replace("xl/../", "", StringComparison.Ordinal);
            var entry = archive.GetEntry(path);
            if (entry is null) continue;
            var document = XDocument.Load(entry.Open());
            var matrix = new List<List<string>>();
            foreach (var row in document.Descendants(spreadsheet + "row"))
            {
                var cells = new SortedDictionary<int, string>();
                foreach (var cell in row.Elements(spreadsheet + "c"))
                {
                    var reference = (string?)cell.Attribute("r") ?? "A1";
                    var column = ColumnIndex(reference);
                    var type = (string?)cell.Attribute("t");
                    var value = type == "inlineStr"
                        ? string.Concat(cell.Descendants(spreadsheet + "t").Select(text => text.Value))
                        : cell.Element(spreadsheet + "v")?.Value ?? "";
                    if (type == "s" && int.TryParse(value, out var sharedIndex) && sharedIndex >= 0 && sharedIndex < sharedStrings.Count) value = sharedStrings[sharedIndex];
                    cells[column] = value;
                }
                if (cells.Count == 0) continue;
                var values = Enumerable.Repeat("", cells.Keys.Max() + 1).ToList();
                foreach (var (column, value) in cells) values[column] = value;
                matrix.Add(values);
            }
            var tableName = ClassifyName(name);
            if (tableName == "Unknown" && matrix.Count > 0) tableName = ClassifyHeaders(matrix[0]);
            if (tableName != "Unknown") tables.Add(MakeTable(tableName, matrix));
        }
        return tables;
    }

    private static int ColumnIndex(string reference)
    {
        var value = 0;
        foreach (var character in reference.TakeWhile(char.IsLetter)) value = value * 26 + char.ToUpperInvariant(character) - 'A' + 1;
        return Math.Max(0, value - 1);
    }
}
