using Microsoft.AspNetCore.Mvc;
using ScheduleSpark.Api.Models;
using ScheduleSpark.Api.Services;

namespace ScheduleSpark.Api.Controllers;

[ApiController, Route("api/schedules")]
public sealed class SchedulesController(ISchedulingService scheduling, IConflictService conflicts, IDraftService drafts, IScheduleEditService edits) : ControllerBase
{
    [HttpPost("generate")] public async Task<ActionResult<ScheduleDraft>> Generate(GenerateDraftRequest request)
    {
        try { return Ok(await scheduling.GenerateDraftAsync(request)); }
        catch (InvalidOperationException e) { return BadRequest(new { message = e.Message }); }
    }
    [HttpPost("validate")] public async Task<IActionResult> Validate(ValidateDraftRequest request) { var details = await conflicts.ValidateDetailedAsync(request.Draft); return Ok(new { isValid = ScheduleValidation.IsValid(details), errors = details }); }
    [HttpGet("drafts")] public Task<List<ScheduleDraft>> GetDrafts() => drafts.GetAllAsync();
    [HttpGet("drafts/{id}")] public async Task<ActionResult<ScheduleDraft>> GetDraft(string id) { var d = await drafts.GetAsync(id); return d is null ? NotFound() : Ok(d); }
    [HttpPost("drafts")] public async Task<ActionResult<ScheduleDraft>> SaveDraft(ScheduleDraft draft) => Ok(await drafts.SaveAsync(draft));
    [HttpDelete("drafts/{id}")] public async Task<IActionResult> DeleteDraft(string id) => await drafts.DeleteAsync(id) ? NoContent() : NotFound(new { message = "Draft not found." });
    [HttpPost("drafts/{id}/duplicate")] public async Task<ActionResult<ScheduleDraft>> DuplicateDraft(string id) { var duplicate = await drafts.DuplicateAsync(id); return duplicate is null ? NotFound(new { message = "Draft not found." }) : Ok(duplicate); }
    [HttpGet("drafts/{id}/versions")] public async Task<IActionResult> GetDraftVersions(string id) { var versions = await drafts.GetVersionsAsync(id); return versions is null ? NotFound(new { message = "Draft not found." }) : Ok(versions); }
    [HttpPost("drafts/{id}/versions/{versionNumber:int}/restore")] public async Task<IActionResult> RestoreDraftVersion(string id, int versionNumber) { var restored = await drafts.RestoreVersionAsync(id, versionNumber); return restored is null ? NotFound(new { message = "Draft version not found." }) : Ok(restored); }
    [HttpPut("drafts/{draftId}/sections/{courseCode}")]
    public async Task<IActionResult> EditSection(string draftId, string courseCode, EditScheduleSectionRequest request)
    {
        var result = await edits.EditSectionAsync(draftId, courseCode, request);
        if (result.Draft is null) return NotFound(new { message = "Draft not found." });
        return Ok(new { draft = result.Draft, isValid = ScheduleValidation.IsValid(result.Conflicts), errors = result.Conflicts });
    }
}
