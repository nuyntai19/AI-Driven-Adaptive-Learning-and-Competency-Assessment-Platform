using EduTwin.DAL.AssessmentAndReasoning;

namespace EduTwin.BLL.AssessmentAndReasoning;

/// <summary>Projects a combined AI proposal without rewriting the historical AI response or teacher grade.</summary>
public static class AiProposalScorePolicy
{
    public static decimal? Resolve(ReasoningAnalysis? analysis, bool reasoningRequired, bool hasReasoningEvidence)
    {
        if (analysis is null || analysis.IsFallback) return null;
        return RequiresZero(analysis, reasoningRequired, hasReasoningEvidence)
            ? 0m : analysis.SuggestedScore;
    }

    public static bool RequiresZero(ReasoningAnalysis analysis, bool reasoningRequired, bool hasReasoningEvidence) =>
        !analysis.IsFallback && reasoningRequired &&
        (!hasReasoningEvidence || ReasoningEvidencePolicy.ProviderFoundNoMethod(analysis));
}
