using EduTwin.BLL.Recommendations.Planning;
using EduTwin.DAL.AssessmentAndReasoning;
using Xunit;

namespace EduTwin.BLL.Tests.Recommendations;

public sealed class LearningPracticeScoringTests
{
    [Theory]
    [InlineData("Correct", false, true)]
    [InlineData("Incorrect", false, false)]
    [InlineData("Uncertain", false, null)]
    [InlineData("Correct", true, null)]
    [InlineData("Incorrect", true, null)]
    public void OnlyExplicitNonFallbackAnswerVerdictsResolveUnknownGrades(string verdict, bool fallback, bool? expected)
    {
        var attempt = new Attempt { FinalAnswer = "21\\text{ m}" };
        var analysis = new ReasoningAnalysis { IsFallback = fallback, AnswerAssessment = verdict, SuggestedScore = 0 };
        Assert.Equal(expected, LearningPracticeScoring.Correctness(attempt, analysis));
        Assert.Null(attempt.IsCorrect);
    }

    [Fact]
    public void TeacherAndDeterministicGradesTakePriority_AndNonAnswersCannotGainAiCredit()
    {
        var attempt = new Attempt { FinalAnswer = "21\\text{ m}", IsCorrect = false };
        var analysis = new ReasoningAnalysis { IsFallback = false, AnswerAssessment = "Correct" };
        Assert.False(LearningPracticeScoring.Correctness(attempt, analysis));
        analysis.OverrideIsCorrect = true;
        Assert.True(LearningPracticeScoring.Correctness(attempt, analysis));
        analysis.OverrideIsCorrect = null;
        attempt.IsCorrect = null;
        attempt.FinalAnswer = "không biết";
        Assert.False(LearningPracticeScoring.Correctness(attempt, analysis));
    }
}
