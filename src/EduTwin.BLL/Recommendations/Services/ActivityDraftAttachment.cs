using System.Text.Json;
using EduTwin.BLL.AssessmentAndReasoning.Attachments;

namespace EduTwin.BLL.Recommendations.Services;

public static class ActivityDraftAttachment
{
    public static string? Token(string? draft)
    {
        try
        {
            using var json = JsonDocument.Parse(draft ?? "{}");
            return json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("drawingUploadToken", out var token) && token.ValueKind == JsonValueKind.String
                ? token.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    public static AttachmentUploadTokenPayload? Resolve(IAttemptAttachmentTokenService tokens,
        string? token, Guid centerId, Guid studentId)
        => !string.IsNullOrWhiteSpace(token) && tokens.TryRead(token, out var payload) && payload != null &&
            payload.CenterId == centerId && payload.StudentId == studentId ? payload : null;
}
