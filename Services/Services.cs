using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Repositories;

namespace ScheduleSpark.Api.Services;

public interface IPlanningService { Task<object> GetWorkspaceAsync(string semester); Task<CourseOffering> CreateOfferingAsync(CreateOfferingRequest request); Task<ScheduleBlockConfiguration> SaveScheduleBlocksAsync(string semester, SaveScheduleBlocksRequest request); Task<InstructorSemesterAvailability> SaveInstructorAvailabilityAsync(string instructorId, string semester, SaveInstructorAvailabilityRequest request); Task<RoomSemesterAvailability> SaveRoomAvailabilityAsync(string roomId, string semester, SaveRoomAvailabilityRequest request); }
public interface ISchedulingService { Task<ScheduleDraft> GenerateDraftAsync(GenerateDraftRequest request); }
public interface IConflictService { Task<List<string>> ValidateAsync(ScheduleDraft draft); Task<List<ConflictDetail>> ValidateDetailedAsync(ScheduleDraft draft); }
public interface IDraftService { Task<List<ScheduleDraft>> GetAllAsync(); Task<ScheduleDraft?> GetAsync(string id); Task<ScheduleDraft> SaveAsync(ScheduleDraft draft); Task<bool> DeleteAsync(string id); Task<ScheduleDraft?> DuplicateAsync(string id); Task<List<ScheduleDraftVersion>?> GetVersionsAsync(string id); Task<ScheduleDraft?> RestoreVersionAsync(string id, int versionNumber); }
public interface IScheduleEditService { Task<(ScheduleDraft? Draft, List<ConflictDetail> Conflicts)> EditSectionAsync(string draftId, string courseCode, EditScheduleSectionRequest request); }
public interface ISemesterManagementService { Task<List<AcademicSemester>> GetAllAsync(); Task<AcademicSemester> CreateAsync(CreateSemesterRequest request); Task DeleteAsync(string name, DeleteSemesterRequest request); }

public sealed class SemesterManagementService(ISemesterRepository semesters, IOfferingRepository offerings, IInstructorAvailabilityRepository instructorAvailability, IRoomSemesterAvailabilityRepository roomAvailability, IScheduleBlockConfigurationRepository blockConfigurations, IConstraintRepository constraints, IDraftRepository drafts, IDraftVersionRepository versions) : ISemesterManagementService
{
    private static readonly string[] Terms = ["Spring", "Summer", "Fall", "Winter"];
    public Task<List<AcademicSemester>> GetAllAsync() => semesters.GetAllAsync();

    public async Task<AcademicSemester> CreateAsync(CreateSemesterRequest request)
    {
        var term = Terms.FirstOrDefault(item => item.Equals(request.Term?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (term is null || request.Year is < 2000 or > 2100 || request.Name?.Trim() != $"{term} {request.Year}")
            throw new ArgumentException("Use a semester name in the format Spring 2027, with a supported term and year.");
        if (request.StartDate.HasValue && request.EndDate.HasValue && request.StartDate > request.EndDate)
            throw new ArgumentException("Semester end date must be on or after the start date.");
        if (await semesters.GetAsync(request.Name.Trim()) is not null)
            throw new ArgumentException($"Semester '{request.Name.Trim()}' already exists.");

        var sourceName = request.CopyFromSemester?.Trim();
        AcademicSemester? source = null;
        if (!string.IsNullOrWhiteSpace(sourceName))
        {
            source = await semesters.GetAsync(sourceName);
            if (source is null) throw new ArgumentException($"Source semester '{sourceName}' does not exist.");
        }

        var semester = new AcademicSemester { Name = request.Name.Trim(), Term = term, Year = request.Year, StartDate = request.StartDate, EndDate = request.EndDate };
        await semesters.AddAsync(semester);
        var name = semester.Name;
        if (source is not null && request.CopyCourseOfferings)
        {
            foreach (var item in await offerings.GetBySemesterAsync(source.Name))
                await offerings.AddAsync(new CourseOffering { CourseCode = item.CourseCode, CourseTitle = item.CourseTitle, Semester = name, ProgramLevel = item.ProgramLevel, Credits = item.Credits, HistoricalEnrollment = item.HistoricalEnrollment, PredictedEnrollment = item.PredictedEnrollment, NumberOfSections = item.NumberOfSections, RequiredEquipment = [.. item.RequiredEquipment], CrossListedWith = item.CrossListedWith, CoLocationGroup = item.CoLocationGroup });
        }
        if (source is not null && request.CopyInstructorAvailability)
        {
            foreach (var item in await instructorAvailability.GetBySemesterAsync(source.Name))
                await instructorAvailability.SaveAsync(new InstructorSemesterAvailability { InstructorId = item.InstructorId, Semester = name, AvailableBlocks = [.. item.AvailableBlocks], MaximumCourseLoad = item.MaximumCourseLoad, PreferredCourses = [.. item.PreferredCourses], PreferredDays = [.. item.PreferredDays], PreferredTimeBlocks = [.. item.PreferredTimeBlocks] });
        }
        if (source is not null && request.CopyRoomAvailability)
        {
            foreach (var item in await roomAvailability.GetBySemesterAsync(source.Name))
                await roomAvailability.SaveAsync(new RoomSemesterAvailability { RoomId = item.RoomId, Semester = name, AvailableBlocks = [.. item.AvailableBlocks] });
        }
        var targetBlocks = await blockConfigurations.GetOrCreateAsync(name);
        if (source is not null && request.CopyUniversityBlocks)
        {
            var sourceBlocks = await blockConfigurations.GetOrCreateAsync(source.Name);
            targetBlocks.Blocks = sourceBlocks.Blocks.Select(block => new UniversityScheduleBlock { TimeBlock = block.TimeBlock, Label = block.Label, Category = block.Category, CourseTypes = [.. block.CourseTypes], Enabled = block.Enabled, AvailableDays = [.. block.AvailableDays], ReservedDays = [.. block.ReservedDays], ReservationLabel = block.ReservationLabel }).ToList();
            await blockConfigurations.UpdateAsync(targetBlocks);
        }
        var constraintsToCopy = source is not null && request.CopyConstraints
            ? await constraints.GetForSemesterAsync(source.Name)
            : await constraints.GetAllAsync();
        foreach (var item in constraintsToCopy)
            await constraints.AddAsync(new SchedulingConstraint { Semester = name, Name = item.Name, Description = item.Description, Type = item.Type, Priority = item.Priority, Enabled = item.Enabled, Source = item.Source });
        return semester;
    }

    public async Task DeleteAsync(string name, DeleteSemesterRequest request)
    {
        var semester = await semesters.GetAsync(name);
        if (semester is null) throw new KeyNotFoundException("Semester not found.");
        if (!string.Equals(request.ConfirmationName?.Trim(), semester.Name, StringComparison.Ordinal))
            throw new ArgumentException("Type the exact semester name to confirm deletion.");
        var semesterDrafts = (await drafts.GetAllAsync()).Where(draft => draft.Semester == semester.Name).ToList();
        foreach (var draft in semesterDrafts) await versions.DeleteByDraftIdAsync(draft.Id);
        await drafts.DeleteBySemesterAsync(semester.Name);
        await offerings.DeleteBySemesterAsync(semester.Name);
        await instructorAvailability.DeleteBySemesterAsync(semester.Name);
        await roomAvailability.DeleteBySemesterAsync(semester.Name);
        await blockConfigurations.DeleteBySemesterAsync(semester.Name);
        await constraints.DeleteBySemesterAsync(semester.Name);
        await semesters.DeleteAsync(semester.Name);
    }
}

public sealed class PlanningService(IOfferingRepository offerings, IInstructorRepository instructors, IRoomRepository rooms, IConstraintRepository constraints, IScheduleBlockConfigurationRepository blockConfigurations, IInstructorAvailabilityRepository instructorAvailability, IRoomSemesterAvailabilityRepository? roomSemesterAvailability = null, ICourseCatalogRepository? courseCatalog = null) : IPlanningService
{
    public async Task<object> GetWorkspaceAsync(string semester)
    {
        var instructorList = await instructors.GetAllAsync();
        var semesterAvailability = await instructorAvailability.GetBySemesterAsync(semester);
        var scheduleBlocks = (await blockConfigurations.GetOrCreateAsync(semester)).Blocks;
        foreach (var instructor in instructorList)
        {
            var saved = semesterAvailability.FirstOrDefault(x => x.InstructorId == instructor.Id);
            var source = saved?.AvailableBlocks ?? [];
            instructor.SemesterAvailableBlocks = NormalizeAvailability(source, scheduleBlocks);
            instructor.SemesterMaximumCourseLoad = saved?.MaximumCourseLoad ?? instructor.MaximumCourseLoad;
            instructor.SemesterPreferredCourses = saved?.PreferredCourses ?? [];
            instructor.SemesterPreferredDays = saved?.PreferredDays ?? [];
            instructor.SemesterPreferredTimeBlocks = saved?.PreferredTimeBlocks ?? instructor.PreferredTimeBlocks;
        }
        var roomList = await rooms.GetAllAsync();
        if (roomSemesterAvailability is not null)
        {
            var semesterRooms = await roomSemesterAvailability.GetBySemesterAsync(semester);
            foreach (var room in roomList)
                room.AvailableBlocks = NormalizeAvailability(semesterRooms.FirstOrDefault(item => item.RoomId == room.Id)?.AvailableBlocks ?? [], scheduleBlocks);
        }
        return new
        {
            Semester = semester,
            Offerings = await offerings.GetBySemesterAsync(semester),
            Instructors = instructorList,
            Rooms = roomList,
            Constraints = await constraints.GetForSemesterAsync(semester),
            ScheduleBlocks = scheduleBlocks
        };
    }

    public async Task<RoomSemesterAvailability> SaveRoomAvailabilityAsync(string roomId, string semester, SaveRoomAvailabilityRequest request)
    {
        if (await rooms.GetAsync(roomId) is null) throw new KeyNotFoundException("Room not found.");
        if (roomSemesterAvailability is null) throw new InvalidOperationException("Semester-specific room availability is not configured.");
        var configuration = await blockConfigurations.GetOrCreateAsync(semester);
        var selected = request.AvailableBlocks ?? [];
        var normalized = new List<string>();
        foreach (var selection in selected)
        {
            if (!SchedulingAvailability.TryParse(selection, out var day, out var timeBlock) || !new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }.Contains(day, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an approved weekday and scheduling block.");
            var canonicalTime = SchedulingAvailability.CanonicalTimeBlock(timeBlock);
            var approved = configuration.Blocks.FirstOrDefault(block => block.Enabled && block.TimeBlock.Equals(canonicalTime, StringComparison.OrdinalIgnoreCase) && block.CourseTypes.Count > 0 && !block.Category.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase));
            if (approved is null) throw new ArgumentException($"The selected block '{selection}' is disabled or not approved for {semester}.");
            if (!UniversityScheduleRules.IsAvailable(approved, day)) throw new ArgumentException($"{approved.Label} is not available on {day} under the university schedule.");
            var canonicalDay = CanonicalDay(day);
            normalized.Add($"{canonicalDay} {approved.TimeBlock}");
        }
        if (normalized.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Count)
            throw new ArgumentException("Each day and block can only be selected once.");
        var availability = await roomSemesterAvailability.GetAsync(roomId, semester) ?? new RoomSemesterAvailability { RoomId = roomId, Semester = semester };
        availability.AvailableBlocks = normalized;
        await roomSemesterAvailability.SaveAsync(availability);
        return availability;
    }

    private static List<string> NormalizeAvailability(IEnumerable<string> blocks, List<UniversityScheduleBlock> approvedBlocks)
    {
        var normalized = new List<string>();
        foreach (var selection in blocks)
        {
            if (!SchedulingAvailability.TryParse(selection, out var day, out var timeBlock)) continue;
            var canonicalTime = SchedulingAvailability.CanonicalTimeBlock(timeBlock);
            var approved = approvedBlocks.FirstOrDefault(block => block.Enabled && block.TimeBlock.Equals(canonicalTime, StringComparison.OrdinalIgnoreCase) && block.CourseTypes.Count > 0);
            if (approved is null) continue;
            var asynchronous = approved.Category.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase);
            if (asynchronous != day.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase)) continue;
            if (!asynchronous && !UniversityScheduleRules.IsAvailable(approved, day)) continue;
            normalized.Add($"{(asynchronous ? "Asynchronous" : CanonicalDay(day))} {approved.TimeBlock}");
        }
        return normalized.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string CanonicalDay(string day) => new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }.FirstOrDefault(item => item.Equals(day, StringComparison.OrdinalIgnoreCase)) ?? day;

    public async Task<InstructorSemesterAvailability> SaveInstructorAvailabilityAsync(string instructorId, string semester, SaveInstructorAvailabilityRequest request)
    {
        if (await instructors.GetAsync(instructorId) is null) throw new KeyNotFoundException("Instructor not found.");
        var selected = request.AvailableBlocks ?? [];
        if (request.MaximumCourseLoad is < 0) throw new ArgumentException("Maximum course load must be zero or greater.");
        var configuration = await blockConfigurations.GetOrCreateAsync(semester);
        var validDays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Asynchronous" };
        var normalized = new List<string>();
        foreach (var selection in selected)
        {
            if (!SchedulingAvailability.TryParse(selection, out var day, out var timeBlock) || !validDays.Contains(day, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an approved day and scheduling block.");
            var canonicalTime = SchedulingAvailability.CanonicalTimeBlock(timeBlock);
            var approved = configuration.Blocks.FirstOrDefault(block => block.Enabled && block.TimeBlock.Equals(canonicalTime, StringComparison.OrdinalIgnoreCase) && block.CourseTypes.Count > 0);
            if (approved is null) throw new ArgumentException($"The selected block '{selection}' is disabled or not approved for {semester}.");
            var isAsyncBlock = approved.Category.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase);
            if (isAsyncBlock != day.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Asynchronous blocks must use the Asynchronous day, and physical blocks must use a weekday.");
            if (!isAsyncBlock && !UniversityScheduleRules.IsAvailable(approved, day)) throw new ArgumentException($"{approved.Label} is not available on {day} under the university schedule.");
            var canonicalDay = isAsyncBlock ? "Asynchronous" : CanonicalDay(day);
            normalized.Add($"{canonicalDay} {approved.TimeBlock}");
        }
        if (normalized.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Count)
            throw new ArgumentException("Each day and block can only be selected once.");
        var availability = await instructorAvailability.GetAsync(instructorId, semester) ?? new InstructorSemesterAvailability { InstructorId = instructorId, Semester = semester };
        availability.AvailableBlocks = normalized;
        if (request.MaximumCourseLoad.HasValue) availability.MaximumCourseLoad = request.MaximumCourseLoad.Value;
        if (request.PreferredCourses is not null) availability.PreferredCourses = request.PreferredCourses.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (request.PreferredDays is not null)
        {
            var validPreferredDays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" };
            if (request.PreferredDays.Any(day => !validPreferredDays.Contains(day, StringComparer.OrdinalIgnoreCase))) throw new ArgumentException("Preferred days must be weekdays.");
            availability.PreferredDays = request.PreferredDays.Select(CanonicalDay).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        if (request.PreferredTimeBlocks is not null)
        {
            availability.PreferredTimeBlocks = request.PreferredTimeBlocks.Select(selection =>
            {
                if (!SchedulingAvailability.TryParse(selection, out var day, out var timeBlock) || !validDays.Contains(day, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Preferred time blocks must use an approved weekday and block.");
                var canonicalTime = SchedulingAvailability.CanonicalTimeBlock(timeBlock);
                var approved = configuration.Blocks.FirstOrDefault(block => block.Enabled && block.TimeBlock.Equals(canonicalTime, StringComparison.OrdinalIgnoreCase) && block.CourseTypes.Count > 0 && !block.Category.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase));
                if (approved is null) throw new ArgumentException($"Preferred block '{selection}' is not enabled for {semester}.");
                if (!UniversityScheduleRules.IsAvailable(approved, day)) throw new ArgumentException($"Preferred block '{selection}' is not available under the university schedule.");
                return $"{CanonicalDay(day)} {approved.TimeBlock}";
            }).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        await instructorAvailability.SaveAsync(availability);
        return availability;
    }

    public async Task<ScheduleBlockConfiguration> SaveScheduleBlocksAsync(string semester, SaveScheduleBlocksRequest request)
    {
        var defaults = UniversityScheduleBlocks.Defaults();
        var submitted = request.Blocks ?? [];
        if (submitted.GroupBy(x => x.TimeBlock, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new ArgumentException("Each approved scheduling block can only be configured once.");
        var configured = new List<UniversityScheduleBlock>();
        foreach (var block in defaults)
        {
            var selected = submitted.FirstOrDefault(x => x.TimeBlock == block.TimeBlock);
            if (selected is null) { configured.Add(block); continue; }
            var enabled = block.Enabled && selected.Enabled;
            var courseTypes = enabled ? (selected.CourseTypes ?? []).Where(type => type == "Lecture").Distinct().ToList() : [];
            if (enabled && courseTypes.Count == 0)
                throw new ArgumentException($"Choose Lecture for {block.Label}.");
            configured.Add(new UniversityScheduleBlock
            {
                TimeBlock = block.TimeBlock,
                Label = block.Label,
                Category = block.Category,
                CourseTypes = courseTypes,
                Enabled = enabled,
                AvailableDays = block.AvailableDays,
                ReservedDays = block.ReservedDays,
                ReservationLabel = block.ReservationLabel
            });
        }
        if (submitted.Any(x => !defaults.Any(block => block.TimeBlock == x.TimeBlock)))
            throw new ArgumentException("Only approved university scheduling blocks can be configured.");
        var configuration = await blockConfigurations.GetOrCreateAsync(semester);
        configuration.Blocks = configured;
        await blockConfigurations.UpdateAsync(configuration);
        return configuration;
    }

    public async Task<CourseOffering> CreateOfferingAsync(CreateOfferingRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.CourseCode) || string.IsNullOrWhiteSpace(r.CourseTitle)) throw new ArgumentException("Course code and title are required.");
        var item = new CourseOffering { CourseCode = r.CourseCode, CourseTitle = r.CourseTitle, Semester = r.Semester, Credits = r.Credits, HistoricalEnrollment = r.HistoricalEnrollment, PredictedEnrollment = r.PredictedEnrollment, NumberOfSections = Math.Max(1, r.NumberOfSections), RequiredEquipment = r.RequiredEquipment ?? [], CrossListedWith = r.CrossListedWith, CoLocationGroup = r.CoLocationGroup };
        if (courseCatalog is not null)
        {
            var master = await courseCatalog.GetByCourseCodeAsync(item.CourseCode);
            if (master is null)
            {
                master = new CourseCatalogEntry { CourseCode = item.CourseCode, CourseTitle = item.CourseTitle, ProgramLevel = item.ProgramLevel, Credits = item.Credits, RequiredEquipment = [.. item.RequiredEquipment] };
                await courseCatalog.AddAsync(master);
            }
            item.CatalogCourseId = master.Id;
        }
        await offerings.AddAsync(item); return item;
    }
}

public sealed class SchedulingService(IOfferingRepository offerings, IInstructorRepository instructors, IRoomRepository rooms, IConstraintRepository constraints, IConflictService conflicts, IDraftRepository drafts, IScheduleBlockConfigurationRepository blockConfigurations, IInstructorAvailabilityRepository instructorAvailability, IRoomSemesterAvailabilityRepository? roomSemesterAvailability = null) : ISchedulingService
{
    public async Task<ScheduleDraft> GenerateDraftAsync(GenerateDraftRequest request)
    {
        var all = await offerings.GetBySemesterAsync(request.Semester);
        var selected = request.OfferingIds.Count == 0 ? all : all.Where(x => request.OfferingIds.Contains(x.Id)).ToList();
        var selectedSections = selected.SelectMany(course => Enumerable.Range(1, Math.Max(1, course.NumberOfSections)).Select(sectionNumber => (Course: course, SectionNumber: sectionNumber))).ToList();
        var ins = await instructors.GetAllAsync(); var rms = await rooms.GetAllAsync();
        if (roomSemesterAvailability is not null)
        {
            var semesterRooms = await roomSemesterAvailability.GetBySemesterAsync(request.Semester);
            foreach (var room in rms) room.AvailableBlocks = semesterRooms.FirstOrDefault(item => item.RoomId == room.Id)?.AvailableBlocks ?? [];
        }
        var enabledConstraints = await constraints.GetEnabledForSemesterAsync(request.Semester);
        var approvedBlocks = (await blockConfigurations.GetOrCreateAsync(request.Semester)).Blocks;
        var semesterInstructorAvailability = await instructorAvailability.GetBySemesterAsync(request.Semester);
        var semesterSettings = semesterInstructorAvailability.ToDictionary(item => item.InstructorId, StringComparer.OrdinalIgnoreCase);
        var hasInstructorAvailability = semesterInstructorAvailability.Any(item => item.AvailableBlocks.Count > 0)
            || (roomSemesterAvailability is null && ins.Any(item => item.AvailableBlocks.Count > 0));
        if (!hasInstructorAvailability)
            throw new InvalidOperationException($"Configure instructor availability for {request.Semester} before generating a schedule.");
        var equipmentRuleEnabled = enabledConstraints.Any(x => NormalizeRuleName(x.Name) == NormalizeRuleName("Required room equipment"));
        var draft = new ScheduleDraft { Name = $"{request.Semester} Draft {DateTime.UtcNow:yyyyMMddHHmm}", Semester = request.Semester };
        var instructorLoads = ins.ToDictionary(x => x.Id, _ => 0);
        var assignedInstructors = new HashSet<(string InstructorId, string Slot)>();
        var occupiedRooms = new HashSet<(string RoomId, string Slot)>();
        var parallelCoursesBySlot = new Dictionary<(string Day, string TimeBlock), int>();
        foreach (var (course, sectionNumber) in selectedSections)
        {
            var instructorCandidates = ins
                .Where(x => x.QualifiedCourses.Contains(course.CourseCode, StringComparer.OrdinalIgnoreCase)
                    && instructorLoads[x.Id] < (semesterSettings.GetValueOrDefault(x.Id)?.MaximumCourseLoad ?? x.MaximumCourseLoad))
                .OrderByDescending(x => (semesterSettings.GetValueOrDefault(x.Id)?.PreferredCourses ?? (roomSemesterAvailability is null ? x.PreferredCourses : [])).Contains(course.CourseCode, StringComparer.OrdinalIgnoreCase))
                .ToList();
            const string requiredRoomType = "Lecture";
            var roomCandidates = rms
                .Where(x => x.Capacity >= course.PredictedEnrollment
                    && x.RoomType.Equals(requiredRoomType, StringComparison.OrdinalIgnoreCase)
                    && (!equipmentRuleEnabled || HasRequiredEquipment(x, course)))
                .ToList();

            (Instructor Instructor, Room? Room, string Day, string TimeBlock)? assignment = null;
            foreach (var instructor in instructorCandidates)
            {
                var availableBlocks = roomSemesterAvailability is null
                    ? semesterInstructorAvailability.FirstOrDefault(item => item.InstructorId == instructor.Id)?.AvailableBlocks ?? instructor.AvailableBlocks
                    : semesterInstructorAvailability.FirstOrDefault(item => item.InstructorId == instructor.Id)?.AvailableBlocks ?? [];
                var instructorSettings = semesterSettings.GetValueOrDefault(instructor.Id);
                var preferredTimeBlocks = instructorSettings?.PreferredTimeBlocks ?? (roomSemesterAvailability is null ? instructor.PreferredTimeBlocks : []);
                var preferredDays = instructorSettings?.PreferredDays ?? [];
                foreach (var instructorBlock in availableBlocks
                    .OrderByDescending(block => SchedulingAvailability.TryParse(block, out var day, out var timeBlock)
                        && (preferredDays.Contains(day, StringComparer.OrdinalIgnoreCase) || preferredTimeBlocks.Any(preferred => SchedulingAvailability.Matches(preferred, day, timeBlock)))))
                {
                    if (!SchedulingAvailability.TryParse(instructorBlock, out var day, out var timeBlock)) continue;
                    timeBlock = SchedulingAvailability.CanonicalTimeBlock(timeBlock);
                    const string courseType = "Lecture";
                    var approvedBlock = approvedBlocks.FirstOrDefault(block => block.Enabled && block.TimeBlock == timeBlock && block.CourseTypes.Contains(courseType));
                    if (approvedBlock is null || (!timeBlock.Equals("ASYNC", StringComparison.OrdinalIgnoreCase) && !UniversityScheduleRules.IsAvailable(approvedBlock, day))) continue;
                    var slot = SchedulingAvailability.SlotKey(day, timeBlock);
                    var isAsynchronous = timeBlock.Equals("ASYNC", StringComparison.OrdinalIgnoreCase);
                    if (!isAsynchronous && assignedInstructors.Contains((instructor.Id, slot))) continue;
                    if (!isAsynchronous && parallelCoursesBySlot.GetValueOrDefault((day, timeBlock)) >= UniversityScheduleRules.MaximumParallelCoursesPerBlock) continue;

                    if (isAsynchronous)
                    {
                        assignment = (instructor, null, "Asynchronous", timeBlock);
                        break;
                    }

                    foreach (var room in roomCandidates)
                    {
                        if (!room.AvailableBlocks.Any(block => SchedulingAvailability.Matches(block, day, timeBlock))) continue;
                        if (occupiedRooms.Contains((room.Id, slot))) continue;
                        assignment = (instructor, room, day, timeBlock);
                        break;
                    }
                    if (assignment is not null) break;
                }
                if (assignment is not null) break;
            }

            var chosen = assignment;
            if (chosen is not null)
            {
                instructorLoads[chosen.Value.Instructor.Id]++;
                var slot = SchedulingAvailability.SlotKey(chosen.Value.Day, chosen.Value.TimeBlock);
                if (!chosen.Value.TimeBlock.Equals("ASYNC", StringComparison.OrdinalIgnoreCase))
                {
                    assignedInstructors.Add((chosen.Value.Instructor.Id, slot));
                    parallelCoursesBySlot[(chosen.Value.Day, chosen.Value.TimeBlock)] = parallelCoursesBySlot.GetValueOrDefault((chosen.Value.Day, chosen.Value.TimeBlock)) + 1;
                    if (chosen.Value.Room is not null) occupiedRooms.Add((chosen.Value.Room.Id, slot));
                }
            }
            draft.Sections.Add(new ScheduledSection
            {
                CourseOfferingId = course.Id,
                CourseCode = course.CourseCode,
                SectionNumber = sectionNumber,
                InstructorId = chosen?.Instructor.Id ?? "",
                InstructorName = chosen?.Instructor.Name ?? "Instructor unassigned",
                RoomId = chosen?.Room?.Id ?? "",
                RoomNumber = chosen?.Room?.RoomNumber ?? (chosen?.TimeBlock == "ASYNC" ? "Online / asynchronous" : "Room unassigned"),
                Day = chosen?.Day ?? "",
                TimeBlock = chosen?.TimeBlock ?? "",
                DurationMinutes = UniversityScheduleRules.StandardMeetingDurationMinutes,
            });
        }
        var validationErrors = await conflicts.ValidateDetailedAsync(draft);

        draft.RequiredViolationCount = ScheduleValidation.RequiredViolationCount(validationErrors);
        draft.Status = !ScheduleValidation.HasRequiredViolations(validationErrors)
            ? "Valid"
            : "Needs Review";

        await drafts.AddAsync(draft);

        return draft;
    }

    private static string NormalizeRuleName(string name) => string.Concat(name.Where(char.IsLetterOrDigit));

    private static bool HasRequiredEquipment(Room room, CourseOffering course) =>
        (course.RequiredEquipment ?? []).All(required => (room.Equipment ?? []).Contains(required, StringComparer.OrdinalIgnoreCase));
}

public sealed class ConflictService(IOfferingRepository offerings, IInstructorRepository instructors, IRoomRepository rooms, IConstraintRepository constraints, IScheduleBlockConfigurationRepository blockConfigurations, IInstructorAvailabilityRepository instructorAvailability, IRoomSemesterAvailabilityRepository? roomSemesterAvailability = null) : IConflictService
{
    public async Task<List<string>> ValidateAsync(ScheduleDraft draft)
    {
        var details = await ValidateDetailedAsync(draft);
        return details.Select(x => x.Message).ToList();
    }

    public async Task<List<ConflictDetail>> ValidateDetailedAsync(ScheduleDraft draft)
    {
        var conflicts = new List<ConflictDetail>();
        var courses = await Task.WhenAll(draft.Sections.Select(x => offerings.GetAsync(x.CourseOfferingId)));
        var instructorsList = await instructors.GetAllAsync();
        var roomsList = await rooms.GetAllAsync();
        if (roomSemesterAvailability is not null)
        {
            var semesterRooms = await roomSemesterAvailability.GetBySemesterAsync(draft.Semester);
            foreach (var room in roomsList) room.AvailableBlocks = semesterRooms.FirstOrDefault(item => item.RoomId == room.Id)?.AvailableBlocks ?? [];
        }
        var enabledRules = await constraints.GetEnabledForSemesterAsync(draft.Semester);
        var approvedBlocks = (await blockConfigurations.GetOrCreateAsync(draft.Semester)).Blocks;
        var semesterInstructorAvailability = await instructorAvailability.GetBySemesterAsync(draft.Semester);
        static string NormalizeRuleName(string name) => string.Concat(name.Where(char.IsLetterOrDigit));
        var enabledRuleNames = enabledRules.Select(x => NormalizeRuleName(x.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool RuleEnabled(params string[] names) => names.Any(name => enabledRuleNames.Contains(NormalizeRuleName(name)));
        static bool HasRequiredEquipment(Room room, CourseOffering course) =>
            (course.RequiredEquipment ?? []).All(required => (room.Equipment ?? []).Contains(required, StringComparer.OrdinalIgnoreCase));
        var courseById = courses.Where(x => x is not null).DistinctBy(x => x!.Id).ToDictionary(x => x!.Id, x => x!);
        foreach (var section in draft.Sections)
        {
            courseById.TryGetValue(section.CourseOfferingId, out var course);
            var isAsynchronous = section.TimeBlock.Equals("ASYNC", StringComparison.OrdinalIgnoreCase);
            const string courseType = "Lecture";
            var approvedBlock = approvedBlocks.FirstOrDefault(block => block.Enabled && block.TimeBlock == section.TimeBlock && block.CourseTypes.Contains(courseType));
            if (approvedBlock is null || (isAsynchronous != section.Day.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase)))
                conflicts.Add(new ConflictDetail { Code = "INVALID_TIME_BLOCK", CourseCode = section.CourseCode, Category = "Unapproved time block", Message = $"{section.CourseCode}: {section.TimeBlock} is not an enabled university block for {courseType.ToLowerInvariant()} courses in {draft.Semester}.", SuggestedAction = "Choose an enabled university scheduling block for this course type." });
            var meetingDays = section.MeetingDays is { Count: > 0 } ? section.MeetingDays : [section.Day];
            if (approvedBlock is not null && !isAsynchronous && meetingDays.Any(day => !UniversityScheduleRules.IsAvailable(approvedBlock, day)))
                conflicts.Add(new ConflictDetail { Code = "INVALID_TIME_BLOCK", CourseCode = section.CourseCode, Category = "University schedule", Message = $"{section.CourseCode}: {section.TimeBlock} is not available on every selected meeting day ({string.Join(", ", meetingDays)}).", SuggestedAction = "Choose a time block allowed by the university for all meeting days." });
            var occupiedBlocks = approvedBlock is null || isAsynchronous ? [] : UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, meetingDays.FirstOrDefault() ?? section.Day, section.DurationMinutes, approvedBlocks);
            if (isAsynchronous && section.DurationMinutes != UniversityScheduleRules.StandardMeetingDurationMinutes
                || !isAsynchronous && (section.DurationMinutes is not (UniversityScheduleRules.StandardMeetingDurationMinutes or UniversityScheduleRules.ExtendedMeetingDurationMinutes) || occupiedBlocks is null
                    || meetingDays.Any(day => UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, day, section.DurationMinutes, approvedBlocks) is null)))
                conflicts.Add(new ConflictDetail { Code = "INVALID_TIME_BLOCK", CourseCode = section.CourseCode, Category = "Meeting duration", Message = $"{section.CourseCode}: a {section.DurationMinutes}-minute meeting cannot fit consecutively from {section.TimeBlock} on every selected day.", SuggestedAction = "Choose a start time with two consecutive university blocks, or select the 1 hour 20 minute duration." });
            var instructor = instructorsList.FirstOrDefault(x => x.Id == section.InstructorId);
            List<string> availableBlocks = [];
            if (instructor is not null)
            {
                var instructorSemesterAvailability = semesterInstructorAvailability.FirstOrDefault(item => item.InstructorId == instructor.Id);
                availableBlocks = roomSemesterAvailability is null ? instructorSemesterAvailability?.AvailableBlocks ?? instructor.AvailableBlocks : instructorSemesterAvailability?.AvailableBlocks ?? [];
            }
            var room = roomsList.FirstOrDefault(x => x.Id == section.RoomId);
            if (course is null) conflicts.Add(new ConflictDetail { Code = "COURSE_NOT_FOUND", CourseCode = section.CourseCode, Category = "Course data", Message = $"{section.CourseCode}: offering not found.", SuggestedAction = "Return to the Planning Workspace and select a valid offering." });
            if (instructor is null) conflicts.Add(new ConflictDetail { Code = "INSTRUCTOR_UNASSIGNED", CourseCode = section.CourseCode, Category = "Instructor assignment", Message = $"{section.CourseCode}: instructor is not assigned.", SuggestedAction = "Assign a qualified instructor who is available for this time block." });
            else if (course is not null && RuleEnabled("Instructor qualification") && !instructor.QualifiedCourses.Contains(course.CourseCode, StringComparer.OrdinalIgnoreCase)) conflicts.Add(new ConflictDetail { Code = "INSTRUCTOR_UNQUALIFIED", CourseCode = section.CourseCode, Category = "Instructor qualification", Message = $"{section.CourseCode}: {instructor.Name} is not qualified to teach this course.", SuggestedAction = "Assign an instructor qualified for this course." });
            else if (RuleEnabled("Instructor availability") && meetingDays.Any(day => (UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, day, section.DurationMinutes, approvedBlocks) ?? []).Any(required => !availableBlocks.Any(block => SchedulingAvailability.Matches(block, day, required.TimeBlock))))) conflicts.Add(new ConflictDetail { Code = "INSTRUCTOR_UNAVAILABLE", CourseCode = section.CourseCode, Category = "Instructor availability", Message = $"{section.CourseCode}: {instructor.Name} is not available for the full meeting on every selected day ({string.Join(", ", meetingDays)}).", SuggestedAction = "Choose days and a time when the instructor is available for every occupied block." });
            if (room is null && !isAsynchronous) conflicts.Add(new ConflictDetail { Code = "ROOM_UNASSIGNED", CourseCode = section.CourseCode, Category = "Room assignment", Message = $"{section.CourseCode}: room is not assigned.", SuggestedAction = "Assign an available room with sufficient capacity and the required room type." });
            else if (!isAsynchronous && room is not null && course is not null && RuleEnabled("Room capacity") && room.Capacity < course.PredictedEnrollment) conflicts.Add(new ConflictDetail { Code = "ROOM_CAPACITY", CourseCode = section.CourseCode, Category = "Room capacity", Message = $"{section.CourseCode}: predicted enrollment is {course.PredictedEnrollment}, but {room.RoomNumber} has capacity {room.Capacity}.", SuggestedAction = "Assign a larger room or revise the predicted enrollment." });
            if (!isAsynchronous && room is not null && course is not null)
            {
                if (RuleEnabled("Room availability") && meetingDays.Any(day => (UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, day, section.DurationMinutes, approvedBlocks) ?? []).Any(required => !room.AvailableBlocks.Any(block => SchedulingAvailability.Matches(block, day, required.TimeBlock))))) conflicts.Add(new ConflictDetail { Code = "ROOM_UNAVAILABLE", CourseCode = section.CourseCode, Category = "Room availability", Message = $"{section.CourseCode}: {room.RoomNumber} is not available for the full meeting on every selected day ({string.Join(", ", meetingDays)}).", SuggestedAction = "Choose a time when the room is available for every occupied block." });
                if (RuleEnabled("Required room equipment"))
                {
                    var missingEquipment = (course.RequiredEquipment ?? [])
                        .Where(required => !(room.Equipment ?? []).Contains(required, StringComparer.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    if (missingEquipment.Count > 0) conflicts.Add(new ConflictDetail { Code = "ROOM_EQUIPMENT_MISSING", CourseCode = section.CourseCode, Category = "Room equipment", Message = $"{section.CourseCode} cannot use {room.RoomNumber} because it is missing required equipment: {string.Join(", ", missingEquipment)}.", SuggestedAction = "Assign a room with the required equipment or update the course requirements." });
                }
            }
            else if (!isAsynchronous && room is null && course is not null && RuleEnabled("Required room equipment"))
            {
                const string expectedRoomType = "Lecture";
                var potentialRooms = roomsList.Where(candidate => candidate.Capacity >= course.PredictedEnrollment && candidate.RoomType.Equals(expectedRoomType, StringComparison.OrdinalIgnoreCase)).ToList();
                if (potentialRooms.Count > 0 && !potentialRooms.Any(candidate => HasRequiredEquipment(candidate, course)))
                {
                    var missingEquipment = (course.RequiredEquipment ?? []).Where(required => potentialRooms.All(candidate => !(candidate.Equipment ?? []).Contains(required, StringComparer.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    if (missingEquipment.Count > 0) conflicts.Add(new ConflictDetail { Code = "ROOM_EQUIPMENT_MISSING", CourseCode = section.CourseCode, Category = "Room equipment", Message = $"{section.CourseCode} has no suitable room with the required equipment: {string.Join(", ", missingEquipment)}.", SuggestedAction = "Add a room with the required equipment or update the course requirements." });
                }
            }
            var instructorSemesterSettings = instructor is null ? null : semesterInstructorAvailability.FirstOrDefault(item => item.InstructorId == instructor.Id);
            var preferredCourses = instructorSemesterSettings?.PreferredCourses ?? (roomSemesterAvailability is null ? instructor?.PreferredCourses ?? [] : []);
            var preferredTimeBlocks = instructorSemesterSettings?.PreferredTimeBlocks ?? (roomSemesterAvailability is null ? instructor?.PreferredTimeBlocks ?? [] : []);
            if (RuleEnabled("Preferred time blocks") && instructor is not null && course is not null && (preferredCourses.Count > 0 || preferredTimeBlocks.Count > 0))
            {
                var prefersCourse = preferredCourses.Contains(course.CourseCode, StringComparer.OrdinalIgnoreCase);
                var prefersTime = meetingDays.All(day => (UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, day, section.DurationMinutes, approvedBlocks) ?? []).All(required => preferredTimeBlocks.Any(block => SchedulingAvailability.Matches(block, day, required.TimeBlock))));
                var prefersDay = instructorSemesterSettings?.PreferredDays.Count > 0 && meetingDays.All(day => instructorSemesterSettings.PreferredDays.Contains(day, StringComparer.OrdinalIgnoreCase));
                var preferenceNotes = new List<string>();
                if (preferredCourses.Count > 0 && !prefersCourse) preferenceNotes.Add($"{instructor.Name} does not list {course.CourseCode} as a preferred course");
                if (preferredTimeBlocks.Count > 0 && !prefersTime || instructorSemesterSettings?.PreferredDays.Count > 0 && !prefersDay) preferenceNotes.Add($"{string.Join(", ", meetingDays)} {section.TimeBlock} is not a preferred teaching pattern for {instructor.Name}");
                if (preferenceNotes.Count > 0)
                    conflicts.Add(new ConflictDetail
                    {
                        Code = "INSTRUCTOR_PREFERENCE",
                        Severity = "Preference",
                        CourseCode = section.CourseCode,
                        Category = "Instructor preference",
                        Message = $"Preference warning: {string.Join("; ", preferenceNotes)}.",
                        SuggestedAction = "The scheduler may save this assignment, or choose a preferred course or time block."
                    });
            }
        }
        foreach (var group in draft.Sections.Where(x => x.InstructorId != "" && !x.TimeBlock.Equals("ASYNC", StringComparison.OrdinalIgnoreCase))
            .SelectMany(section => (section.MeetingDays is { Count: > 0 } ? section.MeetingDays : [section.Day])
                .SelectMany(day => (UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, day, section.DurationMinutes, approvedBlocks) ?? []).Select(block => new { Section = section, Day = day, block.TimeBlock })))
            .GroupBy(x => new { x.Section.InstructorId, x.Day, x.TimeBlock }))
        {
            var courseCodes = group.Select(x => x.Section.CourseCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (group.Count() > 1 && RuleEnabled("Avoid instructor time conflicts")) conflicts.Add(new ConflictDetail { Code = "INSTRUCTOR_OVERLAP", CourseCode = string.Join(", ", courseCodes), AffectedCourseCodes = courseCodes, Category = "Instructor overlap", Message = $"Instructor {group.Key.InstructorId} is assigned to multiple courses on {group.Key.Day} at {group.Key.TimeBlock}.", SuggestedAction = "Move one course to another available time block or instructor." });
        }
        foreach (var group in draft.Sections.Where(x => x.RoomId != "" && !x.TimeBlock.Equals("ASYNC", StringComparison.OrdinalIgnoreCase))
            .SelectMany(section => (section.MeetingDays is { Count: > 0 } ? section.MeetingDays : [section.Day])
                .SelectMany(day => (UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, day, section.DurationMinutes, approvedBlocks) ?? []).Select(block => new { Section = section, Day = day, block.TimeBlock })))
            .GroupBy(x => new { x.Section.RoomId, x.Day, x.TimeBlock }))
        {
            var courseCodes = group.Select(x => x.Section.CourseCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (group.Count() > 1 && RuleEnabled("Avoid room conflicts")) conflicts.Add(new ConflictDetail { Code = "ROOM_OVERLAP", CourseCode = string.Join(", ", courseCodes), AffectedCourseCodes = courseCodes, Category = "Room overlap", Message = $"Room {group.Key.RoomId} is assigned to multiple courses on {group.Key.Day} at {group.Key.TimeBlock}.", SuggestedAction = "Assign a different room or move one course to another time block." });
        }
        foreach (var group in draft.Sections.Where(section => !section.TimeBlock.Equals("ASYNC", StringComparison.OrdinalIgnoreCase))
            .SelectMany(section => (section.MeetingDays is { Count: > 0 } ? section.MeetingDays : [section.Day])
                .SelectMany(day => (UniversityScheduleRules.GetMeetingBlocks(section.TimeBlock, day, section.DurationMinutes, approvedBlocks) ?? []).Select(block => new { Section = section, Day = day, block.TimeBlock })))
            .GroupBy(item => new { item.Day, item.TimeBlock }))
        {
            var parallelCourses = group.Select(item => $"{item.Section.CourseOfferingId}|{item.Section.CourseCode}|{item.Section.SectionNumber}").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (parallelCourses.Count > UniversityScheduleRules.MaximumParallelCoursesPerBlock)
            {
                var courseCodes = group.Select(item => item.Section.CourseCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                conflicts.Add(new ConflictDetail { Code = "PARALLEL_COURSE_LIMIT", CourseCode = string.Join(", ", courseCodes), AffectedCourseCodes = courseCodes, Category = "Parallel course limit", Message = $"{parallelCourses.Count} courses are scheduled on {group.Key.Day} at {group.Key.TimeBlock}; the limit is {UniversityScheduleRules.MaximumParallelCoursesPerBlock} concurrent courses per block.", SuggestedAction = "Move a course to another available block. Each course needs its own room and instructor." });
            }
        }
        foreach (var group in draft.Sections.Where(x => x.InstructorId != "").GroupBy(x => x.InstructorId))
        {
            var instructor = instructorsList.FirstOrDefault(x => x.Id == group.Key);
            var maximumLoad = semesterInstructorAvailability.FirstOrDefault(item => item.InstructorId == group.Key)?.MaximumCourseLoad ?? instructor?.MaximumCourseLoad;
            if (instructor is not null && maximumLoad.HasValue && RuleEnabled("Instructor maximum load") && group.Count() > maximumLoad.Value) conflicts.Add(new ConflictDetail { Code = "INSTRUCTOR_MAX_LOAD", CourseCode = string.Join(", ", group.Select(x => x.CourseCode)), Category = "Instructor workload", Message = $"{instructor.Name} is assigned {group.Count()} courses, exceeding the maximum load of {maximumLoad.Value}.", SuggestedAction = "Reassign courses to instructors with available load." });
        }
        return conflicts;
    }
}

public static class ScheduleValidation
{
    public static bool HasRequiredViolations(IEnumerable<ConflictDetail> details) =>
        details.Any(item => !item.Severity.Equals("Preference", StringComparison.OrdinalIgnoreCase));

    public static int RequiredViolationCount(IEnumerable<ConflictDetail> details) =>
        details.Count(item => !item.Severity.Equals("Preference", StringComparison.OrdinalIgnoreCase));

    public static bool IsValid(IEnumerable<ConflictDetail> details) => !HasRequiredViolations(details);
}

internal static class SchedulingAvailability
{
    public static bool TryParse(string block, out string day, out string timeBlock)
    {
        day = "";
        timeBlock = "";
        if (string.IsNullOrWhiteSpace(block)) return false;
        var splitAt = block.IndexOf(' ');
        if (splitAt <= 0 || splitAt == block.Length - 1) return false;
        day = block[..splitAt].Trim();
        timeBlock = block[(splitAt + 1)..].Trim();
        return day.Length > 0 && timeBlock.Length > 0;
    }

    public static string CanonicalTimeBlock(string timeBlock) => timeBlock.Trim() switch
    {
        "09:00-10:15" => "09:20-10:10",
        "10:30-11:45" => "10:10-11:30",
        "13:00-14:15" => "13:30-14:50",
        "15:00-16:15" => "15:00-16:20",
        _ => timeBlock.Trim()
    };

    public static string SlotKey(string day, string timeBlock) => $"{day.Trim()}|{CanonicalTimeBlock(timeBlock)}".ToUpperInvariant();

    public static bool Matches(string block, string day, string timeBlock) =>
        TryParse(block, out var availableDay, out var availableTime)
        && SlotKey(availableDay, availableTime) == SlotKey(day, timeBlock);
}

public sealed class DraftService(IDraftRepository drafts, IDraftVersionRepository versions) : IDraftService
{
    public Task<List<ScheduleDraft>> GetAllAsync() => drafts.GetAllAsync();
    public Task<ScheduleDraft?> GetAsync(string id) => drafts.GetAsync(id);

    public async Task<bool> DeleteAsync(string id)
    {
        if (await drafts.GetAsync(id) is null) return false;
        await drafts.DeleteAsync(id);
        await versions.DeleteByDraftIdAsync(id);
        return true;
    }

    public async Task<ScheduleDraft?> DuplicateAsync(string id)
    {
        var source = await drafts.GetAsync(id);
        if (source is null) return null;

        var now = DateTime.UtcNow;
        var duplicate = CopyDraft(source);
        duplicate.Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString();
        duplicate.Name = $"{(string.IsNullOrWhiteSpace(source.Name) ? "Untitled schedule draft" : source.Name)} copy";
        duplicate.CreatedAtUtc = now;
        duplicate.LastModifiedAtUtc = now;
        duplicate.VersionNumber = 1;
        await drafts.AddAsync(duplicate);
        return duplicate;
    }

    public async Task<List<ScheduleDraftVersion>?> GetVersionsAsync(string id)
    {
        var current = await drafts.GetAsync(id);
        if (current is null) return null;
        var history = await versions.GetByDraftIdAsync(id);
        history.Add(new ScheduleDraftVersion
        {
            DraftId = id,
            VersionNumber = Math.Max(1, current.VersionNumber),
            ModifiedAtUtc = current.LastModifiedAtUtc,
            Snapshot = CopyDraft(current)
        });
        return history.OrderByDescending(item => item.VersionNumber).ToList();
    }

    public async Task<ScheduleDraft?> RestoreVersionAsync(string id, int versionNumber)
    {
        var snapshot = await versions.GetAsync(id, versionNumber);
        if (snapshot is null) return null;
        var restored = CopyDraft(snapshot.Snapshot);
        restored.Id = id;
        return await SaveAsync(restored);
    }

    public async Task<ScheduleDraft> SaveAsync(ScheduleDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Name)) draft.Name = $"{draft.Semester} Draft";
        var now = DateTime.UtcNow;
        var existing = await drafts.GetAsync(draft.Id);
        if (existing is null)
        {
            draft.VersionNumber = Math.Max(1, draft.VersionNumber);
            draft.CreatedAtUtc = draft.CreatedAtUtc == default ? now : draft.CreatedAtUtc;
            draft.LastModifiedAtUtc = now;
            await drafts.AddAsync(draft);
            return draft;
        }

        if (!HasChanges(existing, draft)) return existing;

        var currentVersion = Math.Max(1, existing.VersionNumber);
        await versions.AddAsync(new ScheduleDraftVersion
        {
            DraftId = existing.Id,
            VersionNumber = currentVersion,
            ModifiedAtUtc = existing.LastModifiedAtUtc,
            Snapshot = CopyDraft(existing)
        });
        draft.VersionNumber = currentVersion + 1;
        draft.CreatedAtUtc = existing.CreatedAtUtc;
        draft.LastModifiedAtUtc = now;
        await drafts.UpdateAsync(draft);
        return draft;
    }

    private static bool HasChanges(ScheduleDraft before, ScheduleDraft after)
    {
        if (before.Name != after.Name || before.Semester != after.Semester || before.Status != after.Status
            || before.RequiredViolationCount != after.RequiredViolationCount || before.PreferenceScore != after.PreferenceScore
            || before.Sections.Count != after.Sections.Count) return true;

        for (var i = 0; i < before.Sections.Count; i++)
        {
            var left = before.Sections[i];
            var right = after.Sections[i];
            if (left.CourseOfferingId != right.CourseOfferingId || left.CourseCode != right.CourseCode || left.SectionNumber != right.SectionNumber
                || left.InstructorId != right.InstructorId || left.InstructorName != right.InstructorName
                || left.RoomId != right.RoomId || left.RoomNumber != right.RoomNumber || left.Day != right.Day
                || !left.MeetingDays.SequenceEqual(right.MeetingDays, StringComparer.OrdinalIgnoreCase)
                || left.TimeBlock != right.TimeBlock || left.DurationMinutes != right.DurationMinutes) return true;
        }
        return false;
    }

    private static ScheduleDraft CopyDraft(ScheduleDraft source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Semester = source.Semester,
        Sections = source.Sections.Select(section => new ScheduledSection
        {
            CourseOfferingId = section.CourseOfferingId,
            CourseCode = section.CourseCode,
            SectionNumber = section.SectionNumber,
            InstructorId = section.InstructorId,
            InstructorName = section.InstructorName,
            RoomId = section.RoomId,
            RoomNumber = section.RoomNumber,
            Day = section.Day,
            MeetingDays = [.. section.MeetingDays],
            TimeBlock = section.TimeBlock,
            DurationMinutes = section.DurationMinutes,
        }).ToList(),
        RequiredViolationCount = source.RequiredViolationCount,
        PreferenceScore = source.PreferenceScore,
        Status = source.Status,
        CreatedAtUtc = source.CreatedAtUtc,
        LastModifiedAtUtc = source.LastModifiedAtUtc,
        VersionNumber = source.VersionNumber
    };
}

public sealed class ScheduleEditService(IDraftService drafts, IConflictService conflicts, IInstructorRepository instructors,
    IRoomRepository rooms, IScheduleBlockConfigurationRepository blockConfigurations) : IScheduleEditService
{
    public async Task<(ScheduleDraft? Draft, List<ConflictDetail> Conflicts)> EditSectionAsync(string draftId, string courseCode, EditScheduleSectionRequest request)
    {
        var draft = await drafts.GetAsync(draftId);
        if (draft is null) return (null, []);

        var section = draft.Sections.FirstOrDefault(x => x.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase) && (!request.SectionNumber.HasValue || x.SectionNumber == request.SectionNumber.Value));
        if (section is null) return (draft, [new ConflictDetail { Code = "COURSE_NOT_IN_DRAFT", CourseCode = courseCode, Category = "Schedule edit", Message = $"{courseCode} is not present in this draft.", SuggestedAction = "Open a draft containing the selected course." }]);

        var requestedDays = request.MeetingDays?.Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [request.Day];
        var validDays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Asynchronous" };
        if (requestedDays.Count == 0 || requestedDays.Any(day => !validDays.Contains(day, StringComparer.OrdinalIgnoreCase))
            || requestedDays.Contains("Asynchronous", StringComparer.OrdinalIgnoreCase) && requestedDays.Count != 1)
            return (draft, [new ConflictDetail { Code = "INVALID_MEETING_DAYS", CourseCode = courseCode, Category = "Schedule edit", Message = "Choose one or more weekdays, or choose asynchronous delivery by itself.", SuggestedAction = "Select a valid recurring meeting pattern." }]);

        requestedDays = requestedDays
            .Select(day => validDays.First(validDay => validDay.Equals(day, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(day => Array.IndexOf(validDays, day))
            .ToList();
        var assignmentDay = requestedDays[0];

        const string courseType = "Lecture";
        var approvedBlocks = (await blockConfigurations.GetOrCreateAsync(draft.Semester)).Blocks;
        var approvedBlock = approvedBlocks.FirstOrDefault(block => block.Enabled && block.TimeBlock == request.TimeBlock && block.CourseTypes.Contains(courseType));
        var isAsynchronous = approvedBlock?.Category.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase) == true;
        if (approvedBlock is null || (isAsynchronous != assignmentDay.Equals("Asynchronous", StringComparison.OrdinalIgnoreCase)))
            return (draft, [new ConflictDetail { Code = "INVALID_TIME_BLOCK", CourseCode = courseCode, Category = "Unapproved time block", Message = $"{request.TimeBlock} is not an enabled university block for {courseType.ToLowerInvariant()} courses in {draft.Semester}.", SuggestedAction = "Choose an enabled university scheduling block for this course type." }]);
        if (!isAsynchronous && requestedDays.Any(day => !UniversityScheduleRules.IsAvailable(approvedBlock, day)))
            return (draft, [new ConflictDetail { Code = "INVALID_TIME_BLOCK", CourseCode = courseCode, Category = "University schedule", Message = $"{request.TimeBlock} is not available on every selected meeting day ({string.Join(", ", requestedDays)}).", SuggestedAction = "Choose a time block allowed by the university for all meeting days." }]);
        if (!isAsynchronous && requestedDays.Any(day => UniversityScheduleRules.GetMeetingBlocks(request.TimeBlock, day, request.DurationMinutes, approvedBlocks) is null))
            return (draft, [new ConflictDetail { Code = "INVALID_TIME_BLOCK", CourseCode = courseCode, Category = "Meeting duration", Message = $"A {request.DurationMinutes}-minute meeting cannot fit consecutively from {request.TimeBlock} on every selected day.", SuggestedAction = "Choose a start time with two consecutive university blocks, or select the 1 hour 20 minute duration." }]);
        if (isAsynchronous && request.DurationMinutes != UniversityScheduleRules.StandardMeetingDurationMinutes)
            return (draft, [new ConflictDetail { Code = "INVALID_TIME_BLOCK", CourseCode = courseCode, Category = "Meeting duration", Message = "Asynchronous courses do not have a scheduled meeting duration.", SuggestedAction = "Select the standard duration for asynchronous assignments." }]);

        var instructor = await instructors.GetAsync(request.InstructorId);
        var room = await rooms.GetAsync(request.RoomId);

        section.InstructorId = request.InstructorId;
        section.InstructorName = instructor?.Name ?? "Instructor unassigned";

        section.RoomId = request.RoomId;
        section.RoomNumber = room?.RoomNumber ?? "Room unassigned";

        section.Day = assignmentDay;
        section.MeetingDays = requestedDays;
        section.TimeBlock = request.TimeBlock;
        section.DurationMinutes = request.DurationMinutes;

        var details = await conflicts.ValidateDetailedAsync(draft);
        draft.RequiredViolationCount = ScheduleValidation.RequiredViolationCount(details);
        draft.Status = ScheduleValidation.HasRequiredViolations(details) ? "Needs Review" : "Valid";
        var savedDraft = await drafts.SaveAsync(draft);
        return (savedDraft, details);
    }
}
