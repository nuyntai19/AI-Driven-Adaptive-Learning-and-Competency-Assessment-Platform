using System.Text.Json;
using EduTwin.API.Controllers;
using EduTwin.BLL.AssessmentAndReasoning;
using EduTwin.BLL.AssessmentAndReasoning.Attachments;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Recommendations.Services;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.Common;
using EduTwin.Contracts.Recommendations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace EduTwin.BLL.Tests.Recommendations;

public sealed class ActivityDraftAttachmentTests
{
    private sealed class Tokens : IAttemptAttachmentTokenService
    {
        private readonly Dictionary<string, AttachmentUploadTokenPayload> values = new();
        public string Protect(AttachmentUploadTokenPayload payload)
        {
            var token = Guid.NewGuid().ToString(); values[token] = payload; return token;
        }
        public bool TryRead(string token, out AttachmentUploadTokenPayload? payload) => values.TryGetValue(token, out payload);
    }

    private static AttachmentUploadTokenPayload Payload(LearningPathV4Fixture f, DateTime expiry) =>
        new(f.Center, f.Student, Guid.NewGuid().ToString("N"), "digest", "drawing.png", 3, expiry);

    [Fact]
    public async Task SaveDraft_PinsImage_AndAllowsSamePersistedImageAfterExpiry()
    {
        using var f = new LearningPathV4Fixture();
        var mission = await f.Activate("Study");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId));
        var a = run.Activities[0];
        var tokens = new Tokens();
        var payload = Payload(f, DateTime.UtcNow.AddHours(1));
        var token = tokens.Protect(payload);
        var storage = new Mock<IAttemptAttachmentStorage>();
        storage.Setup(s => s.PromoteToPermanentAsync(payload, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PromotedAttemptAttachment("image.png", true));
        var service = new LearningActivityExecutionService(f.Db, TimeProvider.System, attachmentTokens: tokens, attachmentStorage: storage.Object);
        var draft = JsonSerializer.Serialize(new { drawingUploadToken = token, finalAnswer = "answer" });
        var saved = await service.SaveDraftAsync(f.Center, f.Student, a.ActivityRunId,
            new SaveActivityDraftRequest { ExpectedRevision = a.DraftRevision, DraftPayload = draft });
        Assert.False(saved.HasConflict);
        var future = new Mock<TimeProvider>(); future.Setup(c => c.GetUtcNow()).Returns(DateTimeOffset.UtcNow.AddHours(2));
        var later = new LearningActivityExecutionService(f.Db, future.Object, attachmentTokens: tokens, attachmentStorage: storage.Object);
        await later.SaveDraftAsync(f.Center, f.Student, a.ActivityRunId,
            new SaveActivityDraftRequest { ExpectedRevision = saved.DraftRevision, DraftPayload = draft });
        storage.Verify(s => s.PromoteToPermanentAsync(payload, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveDraft_RejectsForeignOrNewExpiredImage(bool foreign)
    {
        using var f = new LearningPathV4Fixture();
        var mission = await f.Activate("Study");
        var a = (await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId))).Activities[0];
        var tokens = new Tokens(); var storage = new Mock<IAttemptAttachmentStorage>();
        var payload = Payload(f, foreign ? DateTime.UtcNow.AddHours(1) : DateTime.UtcNow.AddHours(-1));
        if (foreign) payload = payload with { StudentId = Guid.NewGuid() };
        var service = new LearningActivityExecutionService(f.Db, TimeProvider.System, attachmentTokens: tokens, attachmentStorage: storage.Object);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveDraftAsync(f.Center, f.Student, a.ActivityRunId,
            new SaveActivityDraftRequest { ExpectedRevision = a.DraftRevision,
                DraftPayload = JsonSerializer.Serialize(new { drawingUploadToken = tokens.Protect(payload) }) }));
        storage.Verify(s => s.PromoteToPermanentAsync(It.IsAny<AttachmentUploadTokenPayload>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DraftPreview_IsOwnerScoped_AndCanReadPinnedExpiredImage()
    {
        using var f = new LearningPathV4Fixture();
        var mission = await f.Activate("Study");
        var a = (await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId))).Activities[0];
        var tokens = new Tokens(); var payload = Payload(f, DateTime.UtcNow.AddDays(-2));
        var stored = await f.Db.ActivityRuns.SingleAsync(x => x.ActivityRunId == a.ActivityRunId);
        stored.DraftPayload = JsonSerializer.Serialize(new { drawingUploadToken = tokens.Protect(payload) });
        await f.Db.SaveChangesAsync();
        var storage = new Mock<IAttemptAttachmentStorage>();
        storage.Setup(s => s.OpenPermanentReadAsync($"tenants/{f.Center:D}/attempt-attachments/{payload.UploadNonce}.png", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream([1, 2, 3]));
        var tenant = new TenantContext(); tenant.Initialize(f.Center, f.Student, "Student", 1);
        var controller = new ActivityAttachmentsController(f.Db, tenant, tokens, storage.Object)
            { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<FileStreamResult>(await controller.Get(a.ActivityRunId, default));
        var other = new TenantContext(); other.Initialize(f.Center, Guid.NewGuid(), "Student", 1);
        Assert.IsType<NotFoundResult>(await new ActivityAttachmentsController(f.Db, other, tokens, storage.Object).Get(a.ActivityRunId, default));
        var otherCenter = new TenantContext(); otherCenter.Initialize(Guid.NewGuid(), f.Student, "Student", 1);
        Assert.IsType<NotFoundResult>(await new ActivityAttachmentsController(f.Db, otherCenter, tokens, storage.Object).Get(a.ActivityRunId, default));
    }

    [Fact]
    public async Task Submit_RefreshesOnlyPersistedImage_AndPassesItToCanonicalGrading()
    {
        using var f = new LearningPathV4Fixture();
        var mission = await f.Activate("IndependentCheck", "102");
        var a = (await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(mission.MissionId))).Activities[0];
        var tokens = new Tokens(); var payload = Payload(f, DateTime.UtcNow.AddDays(-2)); var token = tokens.Protect(payload);
        var stored = await f.Db.ActivityRuns.SingleAsync(x => x.ActivityRunId == a.ActivityRunId);
        stored.DraftPayload = JsonSerializer.Serialize(new { drawingUploadToken = token }); await f.Db.SaveChangesAsync();
        SubmitAttemptRequest? received = null;
        var submit = new Mock<ISubmitAttemptUseCase>();
        submit.Setup(s => s.ExecuteAsync(It.IsAny<SubmitAttemptRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<SubmitAttemptRequest, string, CancellationToken>((request, _, _) => received = request)
            .ReturnsAsync(SubmitAttemptResult.Failure(ErrorCodes.ValidationFailed));
        var service = new LearningActivityExecutionService(f.Db, TimeProvider.System, submit.Object, attachmentTokens: tokens);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitActivityAsync(f.Center, f.Student, a.ActivityRunId,
            new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = a.Question!.Question!.QuestionId,
                FinalAnswer = "answer", DrawingUploadToken = token }));
        Assert.NotNull(received);
        Assert.True(tokens.TryRead(received.DrawingUploadToken!, out var refreshed));
        Assert.Equal(payload.UploadNonce, refreshed!.UploadNonce);
        Assert.True(refreshed.ExpiresAtUtc > DateTime.UtcNow);
    }
}
