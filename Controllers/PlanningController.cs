using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;

namespace ScheduleSpark.Api.Controllers;

[ApiController, Route("api/planning")]
public sealed class PlanningController(IPlanningService service, IScheduleImportService importService) : ControllerBase
{
    [HttpGet("semesters")] public Task<List<AcademicSemester>> GetSemesters([FromServices] ISemesterManagementService semesters) => semesters.GetAllAsync();
    [HttpPost("semesters")] public async Task<IActionResult> CreateSemester([FromBody] CreateSemesterRequest request, [FromServices] ISemesterManagementService semesters)
    {
        try { return Ok(await semesters.CreateAsync(request)); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
    [HttpDelete("semesters/{name}")] public async Task<IActionResult> DeleteSemester(string name, [FromBody] DeleteSemesterRequest request, [FromServices] ISemesterManagementService semesters)
    {
        try { await semesters.DeleteAsync(name, request); return NoContent(); }
        catch (KeyNotFoundException e) { return NotFound(new { message = e.Message }); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
    [HttpGet("workspace/{semester}")] public Task<object> Workspace(string semester)=>service.GetWorkspaceAsync(semester);
    [HttpPut("blocks/{semester}")] public async Task<IActionResult> SaveBlocks(string semester, SaveScheduleBlocksRequest request)
    {
        try { return Ok(await service.SaveScheduleBlocksAsync(semester, request)); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
    [HttpPut("instructors/{instructorId}/availability/{semester}")] public async Task<IActionResult> SaveInstructorAvailability(string instructorId, string semester, SaveInstructorAvailabilityRequest request)
    {
        try { return Ok(await service.SaveInstructorAvailabilityAsync(instructorId, semester, request)); }
        catch (KeyNotFoundException e) { return NotFound(new { message = e.Message }); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
    [HttpPut("rooms/{roomId}/availability/{semester}")] public async Task<IActionResult> SaveRoomAvailability(string roomId, string semester, SaveRoomAvailabilityRequest request)
    {
        try { return Ok(await service.SaveRoomAvailabilityAsync(roomId, semester, request)); }
        catch (KeyNotFoundException e) { return NotFound(new { message = e.Message }); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
    [HttpPost("offerings")] public async Task<ActionResult<CourseOffering>> CreateOffering(CreateOfferingRequest request){try{return Ok(await service.CreateOfferingAsync(request));}catch(ArgumentException e){return BadRequest(new{message=e.Message});}}
    [HttpPost("import/preview"), Consumes("multipart/form-data")] public async Task<IActionResult> PreviewImport([FromForm] string semester, [FromForm] List<IFormFile> files)
    {
        try { return Ok(await importService.PreviewAsync(semester, files)); }
        catch (InvalidDataException e) { return BadRequest(new { message = e.Message }); }
        catch (System.Xml.XmlException) { return BadRequest(new { message = "The Excel workbook could not be read. Check that it is a valid .xlsx file." }); }
    }
    [HttpPost("import/confirm")] public async Task<IActionResult> ConfirmImport(ScheduleImportBatch batch) => Ok(await importService.ConfirmAsync(batch));
}
