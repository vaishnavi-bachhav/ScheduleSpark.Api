using Microsoft.AspNetCore.Mvc;
using ScheduleSpark.Api.Models;
using System.Net.Mail;
using ScheduleSpark.Api.Repositories;

namespace ScheduleSpark.Api.Controllers;

[ApiController, Route("api")]
public sealed class ResourcesController(IInstructorRepository instructors, IRoomRepository rooms, IConstraintRepository constraints) : ControllerBase
{
    [HttpGet("instructors")] public Task<List<Instructor>> GetInstructors() => instructors.GetAllAsync();
    [HttpPost("instructors")]
    public async Task<ActionResult<Instructor>> AddInstructor(CreateInstructorRequest request)
    {
        var name = request.Name?.Trim();
        var email = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return BadRequest(new { message = "Instructor name is required." });
        if (string.IsNullOrWhiteSpace(email) || !MailAddress.TryCreate(email, out var parsedEmail) || !parsedEmail.Address.Equals(email, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Enter a valid instructor email address." });
        if (request.MaximumCourseLoad < 0) return BadRequest(new { message = "Maximum course load must be zero or greater." });

        var normalizedEmail = email.ToLowerInvariant();
        var existingInstructors = await instructors.GetAllAsync();
        if (existingInstructors.Any(item => (item.Name ?? "").Trim().Equals(name, StringComparison.OrdinalIgnoreCase)))
            return Conflict(new { message = "An instructor with this name already exists." });
        if (existingInstructors.Any(item => (item.Email ?? "").Trim().Equals(normalizedEmail, StringComparison.OrdinalIgnoreCase)))
            return Conflict(new { message = "An instructor with this email already exists." });

        var item = new Instructor
        {
            Name = name,
            Email = normalizedEmail,
            AcademicRank = request.AcademicRank?.Trim() ?? "",
            QualifiedCourses = (request.QualifiedCourses ?? []).Where(course => !string.IsNullOrWhiteSpace(course)).Select(course => course.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            MaximumCourseLoad = request.MaximumCourseLoad,
        };
        await instructors.AddAsync(item);
        return CreatedAtAction(nameof(GetInstructor), new { id = item.Id }, item);
    }
    [HttpGet("instructors/{id}")] public async Task<ActionResult<Instructor>> GetInstructor(string id) { var item = await instructors.GetAsync(id); return item is null ? NotFound() : Ok(item); }
    [HttpPut("instructors/{id}")]
    public async Task<IActionResult> UpdateInstructor(string id, UpdateInstructorRequest request)
    {
        var item = await instructors.GetAsync(id);
        if (item is null) return NotFound();

        var name = request.Name?.Trim();
        var email = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return BadRequest(new { message = "Instructor name is required." });
        if (string.IsNullOrWhiteSpace(email) || !MailAddress.TryCreate(email, out var parsedEmail) || !parsedEmail.Address.Equals(email, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Enter a valid instructor email address." });

        var normalizedEmail = email.ToLowerInvariant();
        var existingInstructors = await instructors.GetAllAsync();
        if (existingInstructors.Any(existing => existing.Id != id && (existing.Name ?? "").Trim().Equals(name, StringComparison.OrdinalIgnoreCase)))
            return Conflict(new { message = "An instructor with this name already exists." });
        if (existingInstructors.Any(existing => existing.Id != id && (existing.Email ?? "").Trim().Equals(normalizedEmail, StringComparison.OrdinalIgnoreCase)))
            return Conflict(new { message = "An instructor with this email already exists." });

        item.Name = name;
        item.Email = normalizedEmail;
        item.AcademicRank = request.AcademicRank?.Trim() ?? "";
        item.QualifiedCourses = (request.QualifiedCourses ?? []).Where(course => !string.IsNullOrWhiteSpace(course)).Select(course => course.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        await instructors.UpdateAsync(item);
        return NoContent();
    }
    [HttpDelete("instructors/{id}")] public async Task<IActionResult> DeleteInstructor(string id) { await instructors.DeleteAsync(id); return NoContent(); }
    [HttpGet("rooms")] public Task<List<Room>> GetRooms() => rooms.GetAllAsync();
    [HttpPost("rooms")] public async Task<ActionResult<Room>> AddRoom(Room item) { await rooms.AddAsync(item); return CreatedAtAction(nameof(GetRoom), new { id = item.Id }, item); }
    [HttpGet("rooms/{id}")] public async Task<ActionResult<Room>> GetRoom(string id) { var item = await rooms.GetAsync(id); return item is null ? NotFound() : Ok(item); }
    [HttpPut("rooms/{id}")] public async Task<IActionResult> UpdateRoom(string id, Room item) { item.Id = id; if (await rooms.GetAsync(id) is null) return NotFound(); await rooms.UpdateAsync(item); return NoContent(); }
    [HttpDelete("rooms/{id}")] public async Task<IActionResult> DeleteRoom(string id) { await rooms.DeleteAsync(id); return NoContent(); }
    [HttpGet("constraints")] public Task<List<SchedulingConstraint>> GetConstraints([FromQuery] string? semester = null) => string.IsNullOrWhiteSpace(semester) ? constraints.GetAllAsync() : constraints.GetForSemesterAsync(semester);
    [HttpPost("constraints")] public async Task<ActionResult<SchedulingConstraint>> AddConstraint(SchedulingConstraint item) { await constraints.AddAsync(item); return Created($"/api/constraints/{item.Id}", item); }
    [HttpPut("constraints/{id}")] public async Task<IActionResult> UpdateConstraint(string id, SchedulingConstraint item) { item.Id = id; await constraints.UpdateAsync(item); return NoContent(); }
    [HttpDelete("constraints/{id}")] public async Task<IActionResult> DeleteConstraint(string id) { await constraints.DeleteAsync(id); return NoContent(); }
}
