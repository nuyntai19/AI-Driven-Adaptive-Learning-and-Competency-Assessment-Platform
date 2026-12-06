using EduTwin.BLL.AssessmentAndReasoning.Attachments;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Recommendations.Services;
using EduTwin.DAL.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.API.Controllers;

[ApiController]
[Route("api/v1/students/me/activities/{activityRunId}/attachment")]
[Authorize(Policy = "recommendations.student.read_own")]
public sealed class ActivityAttachmentsController(EduTwinDbContext db, ITenantContext tenant,
    IAttemptAttachmentTokenService tokens, IAttemptAttachmentStorage storage) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(ulong activityRunId, CancellationToken ct)
    {
        if (!tenant.IsResolved || tenant.Role != "Student" || tenant.CenterId is not Guid center || tenant.UserId is not Guid student)
            return NotFound();
        var draft = await db.ActivityRuns.AsNoTracking()
            .Where(a => a.CenterId == center && a.ActivityRunId == activityRunId && a.SessionRun.StudentId == student)
            .Select(a => a.DraftPayload).SingleOrDefaultAsync(ct);
        var payload = ActivityDraftAttachment.Resolve(tokens, ActivityDraftAttachment.Token(draft), center, student);
        if (payload == null) return NotFound();
        try
        {
            // SaveDraft pins this file. Expired upload tokens can be read only through
            // the student's own persisted activity, never from a client-supplied token.
            var key = $"tenants/{center:D}/attempt-attachments/{payload.UploadNonce}.png";
            var stream = await storage.OpenPermanentReadAsync(key, ct);
            Response.Headers.CacheControl = "no-store";
            return File(stream, "image/png");
        }
        catch (FileNotFoundException) { return NotFound(); }
    }
}
