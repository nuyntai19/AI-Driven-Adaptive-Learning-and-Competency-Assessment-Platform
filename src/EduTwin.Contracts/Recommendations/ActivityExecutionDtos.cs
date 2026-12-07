using System;
using System.Collections.Generic;

namespace EduTwin.Contracts.Recommendations;

public class ActivityRunDto
{
    public LearningTutorFeedbackDto? AiFeedback { get; set; }
    public string? SubmittedResponse { get; set; }
    public string Stage { get; set; } = "";
    public QuestionLearningFeedbackDto? LearningFeedback { get; set; }
    public EduTwin.Contracts.Recommendations.NextQuestionDto? Question { get; set; }
    public ulong ActivityRunId { get; set; }
    public ulong SessionRunId { get; set; }
    public uint ActivityOrder { get; set; }
    public string ActivityType { get; set; } = "WorkedExample"; // WorkedExample, FindError, IndependentCheck, Explore, TransferChallenge
    public string Status { get; set; } = "NotStarted";

    public string? DraftPayload { get; set; }
    public uint DraftRevision { get; set; } = 1;

    public uint AssistanceRequestedCount { get; set; }
    public string AssistanceMode { get; set; } = "Normal";

    public decimal? Score { get; set; }
    public decimal? MaxScore { get; set; }
    public bool? IsMastered { get; set; }
    public string? Feedback { get; set; }

    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public ActivityContentDto? Content { get; set; }
}

public class LearningTutorFeedbackDto
{
    public string Status { get; set; } = "Unavailable";
    public string Comment { get; set; } = "";
    public string AiSolution { get; set; } = "";
    public string Understanding { get; set; } = "NotEnoughContext";
    public string Correction { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    public DateTime? GeneratedAt { get; set; }
}

public class ActivityContentDto
{
    public Guid ContentVersionId { get; set; }
    public string SkillId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ActivityType { get; set; } = string.Empty;
    public uint EstimatedDurationMinutes { get; set; } = 15;
    public object? Payload { get; set; }
    public object? Rubric { get; set; }
}

public class SaveActivityDraftRequest
{
    public string DraftPayload { get; set; } = string.Empty;
    public uint ExpectedRevision { get; set; } = 1;
}

public class SaveActivityDraftResponse
{
    public ulong ActivityRunId { get; set; }
    public uint DraftRevision { get; set; }
    public DateTime SavedAt { get; set; }
    public bool HasConflict { get; set; }
}

public class RequestAssistanceRequest
{
    public uint StepIndex { get; set; }
    public string? StudentQuery { get; set; }
    public ulong? QuestionId { get; set; }
}

public class AssistanceResponseDto
{
    public string AssistanceMode { get; set; } = "Normal"; // Normal, Blocked, HintOnly
    public string Explanation { get; set; } = string.Empty;
    public string? Hint { get; set; }
    public bool FallbackUsed { get; set; }
    public bool IsBlocked { get; set; }
    public string PolicyNotice { get; set; } = string.Empty;
    /// <summary>1-based level of the hint returned; hints are revealed one step at a time.</summary>
    public uint HintLevel { get; set; }
    public uint TotalHints { get; set; }
    public bool HasMoreHints { get; set; }
    public string? HintTitle { get; set; }
}

public class StartMissionRequest
{
    /// <summary>Start a new run of a finished mission. History of earlier runs is kept.</summary>
    public bool Retry { get; set; }
    /// <summary>Practice/review set size chosen by today's time budget; ignored for independent checks.</summary>
    public uint? QuestionCount { get; set; }
}

public class SubmitActivityRequest
{
    public bool Skipped { get; set; }
    public Guid ClientSubmissionId { get; set; }
    [System.Text.Json.Serialization.JsonNumberHandling(System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString)]
    public ulong? QuestionId { get; set; }
    public string FinalAnswer { get; set; } = string.Empty;
    public string? ReasoningText { get; set; }
    public string? AnswerDisplayLatex { get; set; }
    public int TimeSpentSeconds { get; set; } = 30;
    public string? DrawingUploadToken { get; set; }
    public string? SelectedErrorStep { get; set; }
    public string? MisconceptionReason { get; set; }
}

public class ActivitySubmissionResponseDto
{
    public QuestionLearningFeedbackDto? LearningFeedback { get; set; }
    public ulong ActivityRunId { get; set; }
    [System.Text.Json.Serialization.JsonNumberHandling(System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString | System.Text.Json.Serialization.JsonNumberHandling.WriteAsString)]
    public ulong? AttemptId { get; set; }
    public bool? IsCorrect { get; set; }
    public decimal? AwardedScore { get; set; }
    public string ActivityStatus { get; set; } = "Completed";
    public string OutcomeFeedback { get; set; } = string.Empty;
    public uint NextActivityOrder { get; set; }
    public bool IsRunFinished { get; set; }
}

public class QuestionLearningFeedbackDto
{
    public bool? IsCorrect { get; set; }
    public string Status { get; set; } = "Pending";
    public string SubmittedAnswer { get; set; } = "";
    public string CorrectAnswer { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string MethodGuide { get; set; } = "";
    public string NextStep { get; set; } = "";
    public string? AiReasoningFeedback { get; set; }
    public decimal? AiReasoningScore { get; set; }
}

public class V4SessionEvaluationResultDto
{
    public ulong SessionRunId { get; set; }
    public Guid SessionId { get; set; }
    public string Outcome { get; set; } = "InsufficientEvidence";
    public uint TotalActivities { get; set; }
    public uint CompletedActivities { get; set; }

    public List<string> ProvenSkills { get; set; } = new();
    public List<string> SkillsNeedingSupport { get; set; } = new();
    public List<string> UnmeasuredSkills { get; set; } = new();

    public List<string> DecisionReasons { get; set; } = new();
    public List<ProposedMissionDto> NextActions { get; set; } = new();

    public bool HasPendingReview { get; set; }
    public DateTime EvaluatedAt { get; set; }
    /// <summary>Practice/review answer accuracy. Non-answers and skips count in the denominator; unresolved grades leave the percentage unavailable.</summary>
    public decimal? PracticeAccuracy { get; set; }
    /// <summary>Whole-set answer score out of 10. Every issued exercise is in the denominator; wrong, skipped and explicit non-answers earn zero. Null while an actual answer is unresolved.</summary>
    public decimal? OverallScore { get; set; }
    public uint TotalQuestions { get; set; }
    public uint CorrectQuestions { get; set; }
    public uint UnresolvedQuestions { get; set; }
    /// <summary>AI's combined answer/work proposal over every exercise's native maximum, normalized to 10. Required-but-missing reasoning is zero; genuinely unavailable proposals leave the total null.</summary>
    public decimal? AiOverallScore { get; set; }
    public uint AiScoredQuestions { get; set; }
    public uint AiUnresolvedQuestions { get; set; }
    public uint AiMissingRequiredReasoning { get; set; }
    public bool AiGradingInProgress { get; set; }
    /// <summary>Passed, but some evidence still waits for a teacher.</summary>
    public bool IsProvisional { get; set; }
    public string? NextStep { get; set; }
    /// <summary>AI's overall view of the answers together with their explanations. Reference only: it never changes the score above.</summary>
    public AiReasoningReviewDto? AiReasoningReview { get; set; }
}

public class AiReasoningReviewDto
{
    public uint PendingAnswers { get; set; }
    public uint FailedAnswers { get; set; }
    /// <summary>Average known AI reasoning quality for questions requiring or containing an explanation. Unavailable scores are excluded.</summary>
    public decimal? Score { get; set; }
    public uint MissingExplanations { get; set; }
    public uint AnalyzedAnswers { get; set; }
    /// <summary>Questions requiring an explanation or containing a separately supplied explanation.</summary>
    public uint TotalAnswers { get; set; }
    public uint ValidExplanations { get; set; }
    public uint WeakExplanations { get; set; }
    public uint InvalidExplanations { get; set; }
    /// <summary>Correct answer whose explanation the AI judged wrong or missing.</summary>
    public uint CorrectButUnexplained { get; set; }
    public string Summary { get; set; } = string.Empty;
}

public class MissionRunDto
{
    public bool RequiresSubmissionConfirmation { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string Outcome { get; set; } = "None";
    public ulong SessionRunId { get; set; }
    public Guid SessionId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public List<ActivityRunDto> Activities { get; set; } = new();
}
