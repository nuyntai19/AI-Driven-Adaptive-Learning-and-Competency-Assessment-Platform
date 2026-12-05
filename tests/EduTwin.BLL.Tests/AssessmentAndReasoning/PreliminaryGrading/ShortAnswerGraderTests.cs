using EduTwin.BLL.AssessmentAndReasoning.PreliminaryGrading;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.CurriculumAndQuestions;
using FluentAssertions;
using Xunit;

namespace EduTwin.BLL.Tests.AssessmentAndReasoning.PreliminaryGrading;

public class ShortAnswerGraderTests
{
    private readonly ShortAnswerGrader _sut = new();
    private readonly GradingCriteria _criteria = new();

    [Theory]
    [InlineData("She has left", "She has left.", true)]
    [InlineData("She has left.", "She has left", true)]
    [InlineData("went!", "went", true)]
    [InlineData("Is he a doctor", "Is he a doctor?", true)]
    [InlineData("She has lef", "She has left.", false)]
    [InlineData("She. has left", "She has left", false)]
    [InlineData("...", "...", true)]
    public void Grade_TextExact_IgnoresSentencePunctuationAtTheEndOnly(string answer, string reference, bool expected)
    {
        _sut.Grade(answer, reference, 1m, _criteria).IsCorrect.Should().Be(expected);
    }

    // QA round 1 (ST-GRADE-01): correct work stated at the end of a sentence was graded 0.
    [Theory]
    [InlineData("Nguyên hàm của 3x^2 là x^3. Áp dụng Newton-Leibniz: 1^3 - 0^3 = 1", "1", true)]
    [InlineData("Ta có tích phân từ 0 đến 1 của 3x^2 dx = [x^3] cận 0 đến 1 = 1 - 0 = 1.", "1", true)]
    [InlineData("CV stands for Curriculum Vitae.", "curriculum vitae", true)]
    [InlineData("Đáp án là 4", "4", true)]
    [InlineData("Nghiệm là 2,3", "2,3", true)]
    [InlineData("x = -1,4", "-1,4", true)]
    [InlineData("Lan plants trees", "trees", false)] // Not an explicitly stated conclusion.
    [InlineData("-4", "4", false)]
    [InlineData("not true", "true", false)]
    [InlineData("Đáp án là -4", "4", false)]
    [InlineData("Đáp án là -4", "-4", true)]
    [InlineData("x != 4", "4", false)]
    [InlineData("2 + 4", "4", false)]
    [InlineData("Đặt t = x^2 thì dt = 2x dx. Nguyên hàm là 2e^t + C nên đáp án là 2e^(x^2) + C", "e^(x^2) + C", false)]
    [InlineData("Kết quả là 14", "4", false)]
    [InlineData("He climbs trees and bushes", "trees", false)]
    [InlineData("indecision", "decision", false)]
    public void Grade_TextExact_AnswerStatedAtEndOfSentence(string answer, string reference, bool expected)
    {
        _sut.Grade(answer, reference, 1m, _criteria).IsCorrect.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Grade_NullOrEmptyAnswer_ReturnsFalseAndZeroScore(string? answer)
    {
        var result = _sut.Grade(answer, "Correct", 1m, _criteria);
        
        result.IsCorrect.Should().BeFalse();
        result.Score.Should().Be(0m);
        result.ReasonCode.Should().Be(PreliminaryGradingReasonCodes.NoAnswer);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Grade_NullOrEmptyCorrectAnswer_ReturnsNullIsCorrect(string? correctAnswer)
    {
        var result = _sut.Grade("Student Answer", correctAnswer, 1m, _criteria);
        
        result.IsCorrect.Should().BeNull();
        result.Score.Should().BeNull();
        result.ReasonCode.Should().Be(PreliminaryGradingReasonCodes.InvalidReferenceAnswer);
    }

    [Theory]
    [InlineData("Correct", "Correct")]
    [InlineData(" correct ", "Correct")]
    [InlineData("CORRECT", "correct")]
    public void Grade_MatchingAnswer_ReturnsTrueAndMaxScore(string studentAnswer, string correctAnswer)
    {
        var result = _sut.Grade(studentAnswer, correctAnswer, 2m, _criteria);
        
        result.IsCorrect.Should().BeTrue();
        result.Score.Should().Be(2m);
    }

    [Theory]
    [InlineData("Wrong", "Correct")]
    [InlineData("almost", "almost correct")]
    public void Grade_NonMatchingAnswer_ReturnsFalseAndZeroScore(string studentAnswer, string correctAnswer)
    {
        var result = _sut.Grade(studentAnswer, correctAnswer, 2m, _criteria);
        
        result.IsCorrect.Should().BeFalse();
        result.Score.Should().Be(0m);
    }
}
