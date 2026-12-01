using MongoDB.Driver;
using ScheduleSpark.Api.Models;

namespace ScheduleSpark.Api.Infrastructure;

public sealed class DatabaseSeeder(MongoDbContext db)
{
    public async Task SeedAsync()
    {
        await db.Users.Indexes.CreateOneAsync(new CreateIndexModel<ApplicationUser>(
            Builders<ApplicationUser>.IndexKeys.Ascending(item => item.GoogleSubjectId), new CreateIndexOptions { Unique = true }));
        await SeedCourseOfferingsAsync();
        await SeedCourseCatalogAsync();

        await SeedInstructorsAsync();

        await SeedRoomsAsync();
        await SeedSemesterRecordsAsync();
        await RemoveUnsupportedScheduleDataAsync();
        await db.Semesters.Indexes.CreateOneAsync(new CreateIndexModel<AcademicSemester>(
            Builders<AcademicSemester>.IndexKeys.Ascending(item => item.Name), new CreateIndexOptions { Unique = true }));
        await db.CourseCatalog.Indexes.CreateOneAsync(new CreateIndexModel<CourseCatalogEntry>(
            Builders<CourseCatalogEntry>.IndexKeys.Ascending(item => item.CourseCode), new CreateIndexOptions { Unique = true }));
        var existingConstraints = await db.Constraints.Find(FilterDefinition<SchedulingConstraint>.Empty).ToListAsync();
        var legacyConstraintNames = new[]
        {
            (Legacy: "No room overlap", Current: "Avoid room conflicts"),
            (Legacy: "Instructor preference", Current: "Preferred time blocks")
        };
        foreach (var (legacyName, currentName) in legacyConstraintNames)
        {
            var legacyConstraint = existingConstraints.FirstOrDefault(x => x.Name.Equals(legacyName, StringComparison.OrdinalIgnoreCase));
            var hasCurrentName = existingConstraints.Any(x => x.Name.Equals(currentName, StringComparison.OrdinalIgnoreCase));
            if (legacyConstraint is null || hasCurrentName) continue;
            legacyConstraint.Name = currentName;
            await db.Constraints.ReplaceOneAsync(x => x.Id == legacyConstraint.Id, legacyConstraint);
        }

        var defaultConstraints = new[]
            {
                new SchedulingConstraint { Name="Instructor qualification", Description="Assign instructors only to courses they are qualified to teach.", Type="Required", Priority=1, Source="Instructor profile" },
                new SchedulingConstraint { Name="Instructor availability", Description="Schedule instructors only during their available teaching blocks.", Type="Required", Priority=1, Source="Instructor profile" },
                new SchedulingConstraint { Name="Room capacity", Description="Room capacity must meet predicted enrollment.", Type="Required", Priority=1, Source="Department rule" },
                new SchedulingConstraint { Name="Required room equipment", Description="Assigned rooms must provide all equipment required by the course.", Type="Required", Priority=1, Source="Course requirement" },
                new SchedulingConstraint { Name="Instructor maximum load", Description="Do not assign an instructor more courses than their maximum course load.", Type="Required", Priority=1, Source="Instructor profile" },
                new SchedulingConstraint { Name="Avoid instructor time conflicts", Description="An instructor cannot teach more than one course in the same time block.", Type="Required", Priority=1, Source="Department rule" },
                new SchedulingConstraint { Name="Avoid room conflicts", Description="A room cannot be assigned to two courses at the same time.", Type="Required", Priority=1, Source="Department rule" },
                new SchedulingConstraint { Name="Room availability", Description="Schedule courses only during a room's available blocks.", Type="Required", Priority=1, Source="Room resource" },
                new SchedulingConstraint { Name="Preferred time blocks", Description="Prefer time blocks selected by instructors when possible.", Type="Preference", Priority=2, Source="Instructor preference" }
            };
        var existingConstraintNames = await db.Constraints.Find(FilterDefinition<SchedulingConstraint>.Empty).Project(x => x.Name).ToListAsync();
        var missingConstraints = defaultConstraints
            .Where(item => !existingConstraintNames.Contains(item.Name, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (missingConstraints.Count > 0)
            await db.Constraints.InsertManyAsync(missingConstraints);
        var sharedConstraints = await db.Constraints.Find(x => x.Semester == "").ToListAsync();
        var semesters = await db.Semesters.Find(_ => true).ToListAsync();
        foreach (var semester in semesters)
        {
            if (await db.Constraints.Find(x => x.Semester == semester.Name).AnyAsync()) continue;
            var semesterConstraints = sharedConstraints.Select(item => new SchedulingConstraint
            {
                Semester = semester.Name, Name = item.Name, Description = item.Description, Type = item.Type,
                Priority = item.Priority, Enabled = item.Enabled, Source = item.Source
            }).ToList();
            if (semesterConstraints.Count > 0) await db.Constraints.InsertManyAsync(semesterConstraints);
        }
    }

    private async Task RemoveUnsupportedScheduleDataAsync()
    {
        await db.Constraints.DeleteManyAsync(item => item.Name == "Required laboratory room");

        var configurations = await db.ScheduleBlockConfigurations.Find(_ => true).ToListAsync();
        foreach (var configuration in configurations)
        {
            var changed = false;
            foreach (var block in configuration.Blocks)
            {
                var supportedTypes = block.CourseTypes
                    .Where(type => type.Equals("Lecture", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (block.CourseTypes.SequenceEqual(supportedTypes)) continue;
                block.CourseTypes = supportedTypes;
                changed = true;
            }
            if (changed)
                await db.ScheduleBlockConfigurations.ReplaceOneAsync(item => item.Id == configuration.Id, configuration);
        }
    }

    private async Task SeedCourseCatalogAsync()
    {
        var offerings = await db.Offerings.Find(_ => true).ToListAsync();
        var catalog = await db.CourseCatalog.Find(_ => true).ToListAsync();
        var knownCodes = catalog.Select(item => item.CourseCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = offerings.Where(item => knownCodes.Add(item.CourseCode)).GroupBy(item => item.CourseCode, StringComparer.OrdinalIgnoreCase).Select(group => group.First())
            .Select(item => new CourseCatalogEntry { CourseCode = item.CourseCode, CourseTitle = item.CourseTitle, ProgramLevel = item.ProgramLevel, Credits = item.Credits, RequiredEquipment = [.. item.RequiredEquipment] }).ToList();
        if (missing.Count > 0) await db.CourseCatalog.InsertManyAsync(missing);
        catalog = await db.CourseCatalog.Find(_ => true).ToListAsync();
        foreach (var offering in offerings)
        {
            var master = catalog.FirstOrDefault(item => item.CourseCode.Equals(offering.CourseCode, StringComparison.OrdinalIgnoreCase));
            if (master is null || offering.CatalogCourseId == master.Id) continue;
            offering.CatalogCourseId = master.Id;
            await db.Offerings.ReplaceOneAsync(item => item.Id == offering.Id, offering);
        }
    }

    private async Task SeedSemesterRecordsAsync()
    {
        var offerings = await db.Offerings.Find(_ => true).ToListAsync();
        foreach (var semesterName in offerings.Select(item => item.Semester).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await db.Semesters.Find(item => item.Name == semesterName).AnyAsync()) continue;
            var parts = semesterName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !int.TryParse(parts[1], out var year)) continue;
            await db.Semesters.InsertOneAsync(new AcademicSemester { Name = semesterName, Term = parts[0], Year = year });
        }

        var rooms = await db.Rooms.Find(_ => true).ToListAsync();
        var instructors = await db.Instructors.Find(_ => true).ToListAsync();
        foreach (var semesterName in offerings.Select(item => item.Semester).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!await db.RoomSemesterAvailabilities.Find(item => item.Semester == semesterName).AnyAsync())
            {
                var records = rooms.Where(room => room.AvailableBlocks.Count > 0).Select(room => new RoomSemesterAvailability
                {
                    RoomId = room.Id,
                    Semester = semesterName,
                    AvailableBlocks = [.. room.AvailableBlocks]
                }).ToList();
                if (records.Count > 0) await db.RoomSemesterAvailabilities.InsertManyAsync(records);
            }

            var existingInstructorIds = (await db.InstructorSemesterAvailabilities
                .Find(item => item.Semester == semesterName)
                .Project(item => item.InstructorId)
                .ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var instructorAvailability = instructors
                .Where(item => item.AvailableBlocks.Count > 0 && !existingInstructorIds.Contains(item.Id))
                .Select(item => new InstructorSemesterAvailability
            {
                InstructorId = item.Id,
                Semester = semesterName,
                AvailableBlocks = [.. item.AvailableBlocks],
                MaximumCourseLoad = item.MaximumCourseLoad,
                PreferredCourses = [.. item.PreferredCourses],
                PreferredTimeBlocks = [.. item.PreferredTimeBlocks]
            }).ToList();
            if (instructorAvailability.Count > 0) await db.InstructorSemesterAvailabilities.InsertManyAsync(instructorAvailability);
        }
    }

    private async Task SeedCourseOfferingsAsync()
    {
        var courses = new List<CourseOffering>
        {
            new() { CourseCode = "CSI 500", CourseTitle = "Operating Systems", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 30 },
            new() { CourseCode = "CSI 508", CourseTitle = "Database Systems I", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 30 },
            new() { CourseCode = "CSI 516", CourseTitle = "Computer Communications Networks", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 30, CrossListedWith = "ECE 516" },
            new() { CourseCode = "CSI 531", CourseTitle = "Data Mining", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 25 },
            new() { CourseCode = "CSI 535", CourseTitle = "Artificial Intelligence I", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 25 },
            new() { CourseCode = "CSI 536", CourseTitle = "Machine Learning", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 25 },
            new() { CourseCode = "CSI 519", CourseTitle = "Advanced Programming Concepts", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 25 },
            new() { CourseCode = "CSI 529", CourseTitle = "Probability and Computing", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 25 },
            new() { CourseCode = "CSI 509", CourseTitle = "Automata and Theory of Computation", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 25 },
            new() { CourseCode = "CSI 521", CourseTitle = "Discrete Mathematics with Applications", ProgramLevel = "Graduate", Semester = "Fall 2026", Credits = 3, PredictedEnrollment = 25 },
        };

        foreach (var course in courses)
        {
            var existing = await db.Offerings
                .Find(x => x.CourseCode == course.CourseCode && x.Semester == course.Semester)
                .FirstOrDefaultAsync();

            if (existing is null)
            {
                await db.Offerings.InsertOneAsync(course);
                continue;
            }

            existing.CourseTitle = course.CourseTitle;
            existing.ProgramLevel = course.ProgramLevel;
            existing.Credits = course.Credits;
            existing.CrossListedWith = course.CrossListedWith;
            await db.Offerings.ReplaceOneAsync(item => item.Id == existing.Id, existing);
        }
    }
    private async Task SeedInstructorsAsync()
    {
        var instructors = new List<Instructor>
        {
        new()
        {
            Name = "Avery Morgan",
            Email = "avery.morgan@example.edu",
            AcademicRank = "Assistant Professor",
            QualifiedCourses =
            ["CSI 519", "CSI 500"],
            PreferredCourses =
            ["CSI 519"],
            PreferredTimeBlocks = ["Monday 10:10-11:30", "Wednesday 10:10-11:30"],
            AvailableBlocks =
            [
                "Monday 10:10-11:30",
                "Monday 16:30-17:50",
                "Monday 18:00-19:20",
                "Tuesday 15:00-16:20",
                "Wednesday 10:10-11:30",
                "Thursday 15:00-16:20"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Priya Nair",
            Email = "priya.nair@example.edu",
            AcademicRank = "Associate Professor",
            QualifiedCourses =
            ["CSI 521", "CSI 529", "CSI 509"],
            PreferredCourses =
            ["CSI 521", "CSI 529"],
            PreferredTimeBlocks = ["Tuesday 15:00-16:20", "Thursday 15:00-16:20"],
            AvailableBlocks =
            [
                "Monday 10:10-11:30",
                "Tuesday 15:00-16:20",
                "Wednesday 10:10-11:30",
                "Thursday 15:00-16:20",
                "Friday 10:10-11:30"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Daniel Kim",
            Email = "daniel.kim@example.edu",
            AcademicRank = "Professor",
            QualifiedCourses =
            ["CSI 535", "CSI 536", "CSI 531"],
            PreferredCourses =
            ["CSI 535"],
            PreferredTimeBlocks = ["Monday 16:30-17:50", "Monday 18:00-19:20"],
            AvailableBlocks =
            [
                "Monday 16:30-17:50",
                "Monday 18:00-19:20",
                "Tuesday 09:00-10:20",
                "Tuesday 15:00-16:20",
                "Thursday 09:00-10:20",
                "Thursday 15:00-16:20"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = true
        },

        new()
        {
            Name = "Maya Patel",
            Email = "maya.patel@example.edu",
            AcademicRank = "Teaching Professor",
            QualifiedCourses =
            ["CSI 531", "CSI 535", "CSI 536"],
            PreferredCourses =
            ["CSI 531", "CSI 536"],
            PreferredTimeBlocks = ["Monday 15:00-16:20", "Monday 16:30-17:50"],
            AvailableBlocks =
            [
                "Monday 15:00-16:20",
                "Monday 16:30-17:50",
                "Wednesday 15:00-16:20",
                "Wednesday 16:30-17:50",
                "Friday 10:10-11:30"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Ethan Brooks",
            Email = "ethan.brooks@example.edu",
            AcademicRank = "Lecturer",
            QualifiedCourses =
            ["CSI 531", "CSI 536", "CSI 529"],
            PreferredCourses =
            ["CSI 531", "CSI 536"],
            PreferredTimeBlocks = ["Tuesday 15:00-16:20", "Thursday 15:00-16:20"],
            AvailableBlocks =
            [
                "Monday 10:10-11:30",
                "Tuesday 15:00-16:20",
                "Wednesday 10:10-11:30",
                "Thursday 15:00-16:20",
                "Thursday 13:30-14:50"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Sofia Rivera",
            Email = "sofia.rivera@example.edu",
            AcademicRank = "Assistant Professor",
            QualifiedCourses =
            ["CSI 535", "CSI 536", "CSI 531"],
            PreferredCourses =
            ["CSI 536", "CSI 535"],
            PreferredTimeBlocks = ["Tuesday 10:30-11:50"],
            AvailableBlocks =
            [
                "Tuesday 10:30-11:50",
                "Wednesday 15:00-16:20",
                "Thursday 09:00-10:20"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = true
        },

        new()
        {
            Name = "Noah Bennett",
            Email = "noah.bennett@example.edu",
            AcademicRank = "Associate Professor",
            QualifiedCourses =
            ["CSI 508", "CSI 516", "CSI 500"],
            PreferredCourses =
            ["CSI 508", "CSI 516"],
            PreferredTimeBlocks = ["Monday 15:00-16:20"],
            AvailableBlocks =
            [
                "Monday 15:00-16:20",
                "Wednesday 10:10-11:30",
                "Thursday 13:30-14:50"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Anika Shah",
            Email = "anika.shah@example.edu",
            AcademicRank = "Professor",
            QualifiedCourses =
            ["CSI 531", "CSI 535", "CSI 536"],
            PreferredCourses =
            ["CSI 531", "CSI 536"],
            PreferredTimeBlocks = ["Tuesday 09:00-10:20"],
            AvailableBlocks =
            [
                "Monday 15:00-16:20",
                "Tuesday 09:00-10:20",
                "Friday 10:10-11:30"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Lucas Chen",
            Email = "lucas.chen@example.edu",
            AcademicRank = "Teaching Professor",
            QualifiedCourses =
            ["CSI 531", "CSI 535", "CSI 536"],
            PreferredCourses =
            ["CSI 531", "CSI 535"],
            PreferredTimeBlocks = ["Wednesday 10:10-11:30"],
            AvailableBlocks =
            [
                "Tuesday 13:30-14:50",
                "Wednesday 10:10-11:30",
                "Thursday 15:00-16:20"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = true
        },

        new()
        {
            Name = "Grace Mitchell",
            Email = "grace.mitchell@example.edu",
            AcademicRank = "Lecturer",
            QualifiedCourses =
            ["CSI 500", "CSI 516"],
            PreferredCourses =
            ["CSI 500", "CSI 516"],
            PreferredTimeBlocks = ["Wednesday 15:00-16:20"],
            AvailableBlocks =
            [
                "Monday 10:10-11:30",
                "Wednesday 15:00-16:20",
                "Thursday 09:00-10:20"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = true
        },

        new()
        {
            Name = "Omar Hassan",
            Email = "omar.hassan@example.edu",
            AcademicRank = "Assistant Professor",
            QualifiedCourses =
            ["CSI 500", "CSI 519", "CSI 509"],
            PreferredCourses =
            ["CSI 519", "CSI 500"],
            PreferredTimeBlocks = ["Tuesday 10:30-11:50"],
            AvailableBlocks =
            [
                "Tuesday 10:30-11:50",
                "Wednesday 15:00-16:20",
                "Friday 10:10-11:30"
            ],
            MaximumCourseLoad = 3,
            PrefersBackToBack = true
        },

        new()
        {
            Name = "Elena Fischer",
            Email = "elena.fischer@example.edu",
            AcademicRank = "Associate Professor",
            QualifiedCourses =
            ["CSI 521", "CSI 529", "CSI 509"],
            PreferredCourses =
            ["CSI 529"],
            PreferredTimeBlocks = ["Tuesday 13:30-14:50"],
            AvailableBlocks =
            [
                "Monday 10:10-11:30",
                "Tuesday 13:30-14:50",
                "Thursday 10:30-11:50"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Arjun Mehta",
            Email = "arjun.mehta@example.edu",
            AcademicRank = "Professor",
            QualifiedCourses =
            ["CSI 509", "CSI 519", "CSI 521"],
            PreferredCourses =
            ["CSI 509", "CSI 519"],
            PreferredTimeBlocks = ["Monday 15:00-16:20"],
            AvailableBlocks =
            [
                "Monday 15:00-16:20",
                "Wednesday 10:10-11:30"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        },

        new()
        {
            Name = "Chloe Nguyen",
            Email = "chloe.nguyen@example.edu",
            AcademicRank = "Teaching Professor",
            QualifiedCourses =
            ["CSI 516", "CSI 535", "CSI 536"],
            PreferredCourses =
            ["CSI 516", "CSI 536"],
            PreferredTimeBlocks = ["Thursday 13:30-14:50"],
            AvailableBlocks =
            [
                "Tuesday 09:00-10:20",
                "Thursday 13:30-14:50",
                "Friday 15:00-16:20"
            ],
            MaximumCourseLoad = 2,
            PrefersBackToBack = false
        }
    };

        var existingInstructors = await db.Instructors.Find(_ => true).ToListAsync();
        var seededInstructorIds = new List<string>();
        for (var index = 0; index < instructors.Count; index++)
        {
            var instructor = instructors[index];
            instructor.AvailableBlocks = NormalizeUniversityBlocks(instructor.AvailableBlocks);
            instructor.PreferredTimeBlocks = NormalizeUniversityBlocks(instructor.PreferredTimeBlocks);
            var existing = existingInstructors.FirstOrDefault(item =>
                item.Name.Equals(instructor.Name, StringComparison.OrdinalIgnoreCase)
                || item.Email.Equals(instructor.Email, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                await db.Instructors.InsertOneAsync(instructor);
                seededInstructorIds.Add(instructor.Id);
            }
            else
            {
                instructor.Id = existing.Id;
                await db.Instructors.ReplaceOneAsync(x => x.Id == existing.Id, instructor);
                seededInstructorIds.Add(existing.Id);
            }
        }

        if (seededInstructorIds.Count > 0)
            await db.InstructorSemesterAvailabilities.DeleteManyAsync(item => seededInstructorIds.Contains(item.InstructorId));
    }

    private async Task SeedRoomsAsync()
    {
        var rooms = new List<Room>
    {
        new()
        {
            RoomNumber = "BI0248",
            Building = "Biology Building",
            Capacity = 100,
            RoomType = "Lecture",
            Equipment =
            [
                "Instructor PC",
                "Projector",
                "Internet",
                "Whiteboard"
            ],
            AvailableBlocks = DefaultRoomBlocks(),
        },

        new()
        {
            RoomNumber = "TA0122",
            Building = "Taconic Building",
            Capacity = 80,
            RoomType = "Lecture",
            Equipment =
            [
                "Instructor PC",
                "Projector",
                "Internet",
                "Whiteboard"
            ],
            AvailableBlocks = DefaultRoomBlocks(),
        },

        new()
        {
            RoomNumber = "HD0110",
            Building = "Hudson Building",
            Capacity = 30,
            RoomType = "Lecture",
            Equipment =
            [
                "Computers",
                "Projector",
                "Internet",
                "Whiteboard"
            ],
            AvailableBlocks = LabRoomBlocks(),
        },

        new()
        {
            RoomNumber = "CKB059",
            Building = "Campus Classroom Building",
            Capacity = 30,
            RoomType = "Lecture",
            Equipment =
            [
                "Computers",
                "Projector",
                "Internet"
            ],
            AvailableBlocks = LabRoomBlocks(),
        },

        new()
        {
            RoomNumber = "HU0111",
            Building = "Husted Hall",
            Capacity = 30,
            RoomType = "Lecture",
            Equipment =
            [
                "Computers",
                "Projector",
                "Internet",
                "Whiteboard"
            ],
            AvailableBlocks = LabRoomBlocks(),
        },

        new()
        {
            RoomNumber = "HU0019",
            Building = "Husted Hall",
            Capacity = 30,
            RoomType = "Lecture",
            Equipment =
            [
                "Computers",
                "Projector",
                "Internet"
            ],
            AvailableBlocks = LabRoomBlocks(),
        },

        new()
        {
            RoomNumber = "UAB400",
            Building = "University Art Building",
            Capacity = 40,
            RoomType = "Lecture",
            Equipment =
            [
                "Instructor PC",
                "Projector",
                "Internet",
                "Whiteboard"
            ],
            AvailableBlocks = DefaultRoomBlocks(),
        },

        new()
        {
            RoomNumber = "UAB420",
            Building = "University Art Building",
            Capacity = 35,
            RoomType = "Lecture",
            Equipment =
            [
                "Instructor PC",
                "Projector",
                "Internet"
            ],
            AvailableBlocks = DefaultRoomBlocks(),
        },

        new()
        {
            RoomNumber = "UAB424A",
            Building = "University Art Building",
            Capacity = 25,
            RoomType = "Lecture",
            Equipment =
            [
                "Computers",
                "Projector",
                "Internet"
            ],
            AvailableBlocks = LabRoomBlocks(),
        },

        new()
        {
            RoomNumber = "ETEC170C",
            Building = "ETEC",
            Capacity = 40,
            RoomType = "Lecture",
            Equipment =
            [
                "Computers",
                "Projector",
                "Internet",
                "Network equipment"
            ],
            AvailableBlocks = LabRoomBlocks(),
        }
    };

        foreach (var room in rooms)
        {
            room.AvailableBlocks = NormalizeUniversityBlocks(room.AvailableBlocks);
            var existing = await db.Rooms
                .Find(x => x.RoomNumber == room.RoomNumber)
                .FirstOrDefaultAsync();

            if (existing is null)
            {
                await db.Rooms.InsertOneAsync(room);
            }
            else
            {
                existing.Building = room.Building;
                existing.Capacity = room.Capacity;
                existing.RoomType = room.RoomType;
                existing.Equipment = room.Equipment;
                existing.AvailableBlocks = room.AvailableBlocks;

                await db.Rooms.ReplaceOneAsync(
                    x => x.Id == existing.Id,
                    existing);
            }
        }
    }
    private static List<string> DefaultRoomBlocks() => UniversityScheduleBlocks.Defaults()
        .Where(block => block.TimeBlock != "ASYNC")
        .SelectMany(block => block.AvailableDays.Select(day => $"{day} {block.TimeBlock}"))
        .ToList();

    private static List<string> LabRoomBlocks() => UniversityScheduleBlocks.Defaults()
        .Where(block => block.TimeBlock != "ASYNC" && block.Category != "Evening")
        .SelectMany(block => block.AvailableDays.Select(day => $"{day} {block.TimeBlock}"))
        .ToList();
    private static List<string> NormalizeUniversityBlocks(IEnumerable<string> selections)
    {
        var blocks = UniversityScheduleBlocks.Defaults();
        var normalized = new List<string>();
        foreach (var selection in selections)
        {
            var separator = selection.IndexOf(' ');
            if (separator < 0) continue;
            var day = selection[..separator];
            var timeBlock = selection[(separator + 1)..];
            var block = blocks.FirstOrDefault(item => item.TimeBlock.Equals(timeBlock, StringComparison.OrdinalIgnoreCase));
            if (block is not null && UniversityScheduleRules.IsAvailable(block, day))
                normalized.Add($"{day} {block.TimeBlock}");
        }
        return normalized.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

}
