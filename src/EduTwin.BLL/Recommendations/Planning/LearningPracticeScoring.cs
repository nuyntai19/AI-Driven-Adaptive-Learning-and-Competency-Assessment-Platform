using EduTwin.BLL.AssessmentAndReasoning;
using EduTwin.DAL.AssessmentAndReasoning;

namespace EduTwin.BLL.Recommendations.Planning;

public static class LearningPracticeScoring
{
    // A parser failing to read "không biết" is still a non-answer, not a
    // reason to shrink the set's denominator. A genuinely unresolved answer
    // stays unknown; it must not disappear to produce an inflated percentage.
    public static bool? Correctness(Attempt? attempt, ReasoningAnalysis? analysis)
    {
        if (attempt == null || attempt.Skipped) return false;
        if (analysis?.OverrideIsCorrect is bool reviewed) return reviewed;
        if (attempt.IsCorrect is bool graded) return graded;
        if (!ReasoningEvidencePolicy.HasText(attempt.FinalAnswer)) return false;
        // Practice must not wait forever for the numeric parser after a validated
        // AI analysis has resolved the answer. This projection leaves the stored
        // deterministic grade and teacher authority unchanged; uncertainty stays unknown.
        if (analysis is { IsFallback: false, AnswerAssessment: "Correct" }) return true;
        if (analysis is { IsFallback: false, AnswerAssessment: "Incorrect" }) return false;
        return null;
    }
}
