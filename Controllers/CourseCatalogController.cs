using Microsoft.AspNetCore.Mvc;
using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Repositories;

namespace ScheduleSpark.Api.Controllers;

[ApiController, Route("api/courses/catalog")]
public sealed class CourseCatalogController(ICourseCatalogRepository catalog) : ControllerBase
{
    [HttpGet] public Task<List<CourseCatalogEntry>> GetAll() => catalog.GetAllAsync();

    [HttpPost] public async Task<IActionResult> Add(CourseCatalogEntry item)
    {
        if (string.IsNullOrWhiteSpace(item.CourseCode) || string.IsNullOrWhiteSpace(item.CourseTitle)) return BadRequest(new { message = "Course code and title are required." });
        if (await catalog.GetByCourseCodeAsync(item.CourseCode) is not null) return Conflict(new { message = $"Course {item.CourseCode} already exists in the catalog." });
        item.CourseCode = item.CourseCode.Trim();
        item.CourseTitle = item.CourseTitle.Trim();
        await catalog.AddAsync(item);
        return Created($"/api/courses/catalog/{Uri.EscapeDataString(item.CourseCode)}", item);
    }

    [HttpPut("{courseCode}")] public async Task<IActionResult> Update(string courseCode, CourseCatalogEntry item)
    {
        var existing = await catalog.GetByCourseCodeAsync(courseCode);
        if (existing is null) return NotFound();
        item.Id = existing.Id;
        item.CourseCode = existing.CourseCode;
        item.CourseTitle = item.CourseTitle.Trim();
        await catalog.UpdateAsync(item);
        return Ok(item);
    }
}
