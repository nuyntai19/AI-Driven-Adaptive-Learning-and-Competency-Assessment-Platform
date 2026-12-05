using System;
using System.Collections.Generic;
using System.Linq;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.CurriculumAndQuestions;
using EduTwin.DAL.CurriculumAndQuestions;

namespace EduTwin.BLL.AssessmentAndReasoning.PreliminaryGrading;

public class ShortAnswerGrader : IQuestionGrader
{
    private static readonly System.Text.RegularExpressions.Regex SpaceAroundSeparators = new(@"\s*([,;])\s*", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex TrailingSentencePunctuation = new(@"[.!?…。]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private readonly IMathAnswerNormalizer _mathNormalizer;
    private readonly ICoordinateAnswerNormalizer _coordinateNormalizer;

    public ShortAnswerGrader(
        IMathAnswerNormalizer mathNormalizer,
        ICoordinateAnswerNormalizer coordinateNormalizer)
    {
        _mathNormalizer = mathNormalizer;
        _coordinateNormalizer = coordinateNormalizer;
    }

    public ShortAnswerGrader(IMathAnswerNormalizer mathNormalizer)
        : this(mathNormalizer, new CoordinateAnswerNormalizer(mathNormalizer))
    {
    }

    public ShortAnswerGrader()
        : this(new MathAnswerNormalizer())
    {
    }

    public PreliminaryGradingResult Grade(
        string? studentAnswer, 
        string? correctAnswer, 
        decimal maxScore, 
        GradingCriteria criteria, 
        IEnumerable<QuestionOption>? options = null)
    {
        return Grade(studentAnswer, correctAnswer, new QuestionGradingContext
        {
            EvaluationMode = QuestionAnswerEvaluationMode.TextExact,
            MaxScore = maxScore,
            Criteria = criteria,
            Options = options
        });
    }

    public PreliminaryGradingResult Grade(
        string? studentAnswer,
        string? correctAnswer,
        QuestionGradingContext context)
    {
        if (string.IsNullOrWhiteSpace(studentAnswer) || string.Equals(studentAnswer.Trim(), "SKIPPED", StringComparison.OrdinalIgnoreCase))
        {
            return new PreliminaryGradingResult
            {
                IsCorrect = false,
                Score = 0m,
                Feedback = "No answer provided (skipped).",
                ReasonCode = PreliminaryGradingReasonCodes.NoAnswer
            };
        }

        // Mode: Manual
        if (context.EvaluationMode == QuestionAnswerEvaluationMode.Manual)
        {
            return new PreliminaryGradingResult
            {
                IsCorrect = null,
                Score = null,
                Feedback = "Requires teacher review.",
                ReasonCode = PreliminaryGradingReasonCodes.ManualMode
            };
        }

        if (string.IsNullOrWhiteSpace(correctAnswer))
        {
            // If there's no correct answer to compare against, we can't grade it deterministically.
            return new PreliminaryGradingResult
            {
                IsCorrect = null,
                Score = null,
                Feedback = "Requires manual review.",
                ReasonCode = PreliminaryGradingReasonCodes.InvalidReferenceAnswer
            };
        }

        if (context.EvaluationMode == QuestionAnswerEvaluationMode.MathEquivalent)
        {
            var normalizer = new BoundedMathAnswerNormalizer();
            if (!normalizer.TryNormalize(correctAnswer, out var expected))
                return new PreliminaryGradingResult { IsCorrect = null, Score = null,
                    Feedback = "Reference is outside the supported mathematical grammar. Requires teacher review.",
                    ReasonCode = PreliminaryGradingReasonCodes.InvalidReferenceAnswer };
            if (!normalizer.TryNormalize(studentAnswer, out var actual))
                return new PreliminaryGradingResult { IsCorrect = null, Score = null,
                    Feedback = "Mathematical answer is outside the supported grammar. Requires teacher review.",
                    ReasonCode = PreliminaryGradingReasonCodes.UnsupportedMathFormat };
            var matches = actual == expected;
            return new PreliminaryGradingResult { IsCorrect = matches, Score = matches ? context.MaxScore : 0m,
                Feedback = matches ? "Equivalent mathematical answer." : "Different mathematical value or set.",
                ReasonCode = matches ? PreliminaryGradingReasonCodes.MathEquivalent : PreliminaryGradingReasonCodes.MathMismatch };
        }

        if (context.EvaluationMode == QuestionAnswerEvaluationMode.Coordinate2D)
        {
            if (!_coordinateNormalizer.TryNormalize(correctAnswer, out var expectedCoordinate))
            {
                return new PreliminaryGradingResult
                {
                    IsCorrect = null,
                    Score = null,
                    Feedback = "Requires manual review (invalid coordinate reference answer).",
                    ReasonCode = PreliminaryGradingReasonCodes.InvalidReferenceAnswer
                };
            }

            if (!_coordinateNormalizer.TryNormalize(studentAnswer, out var studentCoordinate))
            {
                return new PreliminaryGradingResult
                {
                    IsCorrect = null,
                    Score = null,
                    Feedback = "Unsupported coordinate format. Requires teacher review.",
                    ReasonCode = PreliminaryGradingReasonCodes.UnsupportedMathFormat
                };
            }

            var matches = studentCoordinate.GetValueOrDefault() == expectedCoordinate.GetValueOrDefault();
            return new PreliminaryGradingResult
            {
                IsCorrect = matches,
                Score = matches ? context.MaxScore : 0m,
                Feedback = matches ? "Correct coordinate." : "Incorrect coordinate.",
                ReasonCode = matches
                    ? PreliminaryGradingReasonCodes.CoordinateEquivalent
                    : PreliminaryGradingReasonCodes.CoordinateMismatch
            };
        }

        // Mode: NumericRational
        if (context.EvaluationMode == QuestionAnswerEvaluationMode.NumericRational)
        {
            if (!_mathNormalizer.TryNormalize(correctAnswer, out var expectedFraction))
            {
                return new PreliminaryGradingResult
                {
                    IsCorrect = null,
                    Score = null,
                    Feedback = "Requires manual review (invalid reference answer).",
                    ReasonCode = PreliminaryGradingReasonCodes.InvalidReferenceAnswer
                };
            }

            if (_mathNormalizer.TryNormalize(studentAnswer, out var studentFraction) ||
                (ConcludingSegment(studentAnswer) is { } segment && _mathNormalizer.TryNormalize(segment, out studentFraction)))
            {
                bool matches = studentFraction.Value.Numerator == expectedFraction.Value.Numerator &&
                               studentFraction.Value.Denominator == expectedFraction.Value.Denominator;

                return new PreliminaryGradingResult
                {
                    IsCorrect = matches,
                    Score = matches ? context.MaxScore : 0m,
                    Feedback = matches ? "Correct answer." : "Incorrect answer.",
                    ReasonCode = matches
                        ? PreliminaryGradingReasonCodes.NumericEquivalent
                        : PreliminaryGradingReasonCodes.NumericMismatch
                };
            }

            // Unsupported mathematical grammar/format: cannot assume student is wrong.
            // Coercing to false would mutate mastery prematurely. Defer to teacher review.
            return new PreliminaryGradingResult
            {
                IsCorrect = null,
                Score = null,
                Feedback = "Unsupported mathematical format. Requires teacher review.",
                ReasonCode = PreliminaryGradingReasonCodes.UnsupportedMathFormat
            };
        }

        // Mode: TextExact (Default)
        // "-1, 4" and "-1,4" are the same list; other inner spaces still count.
        // A full stop at the end does not change the answer: "She left" and "She left." match.
        var normalizedStudentAnswer = WithoutTrailingPunctuation(SpaceAroundSeparators.Replace(studentAnswer.Trim(), "$1"));
        var normalizedCorrectAnswer = WithoutTrailingPunctuation(SpaceAroundSeparators.Replace(correctAnswer.Trim(), "$1"));

        bool isCorrect = string.Equals(normalizedStudentAnswer, normalizedCorrectAnswer, StringComparison.OrdinalIgnoreCase);
        bool concludingMatch = !isCorrect && ConcludesWithAnswer(normalizedStudentAnswer, normalizedCorrectAnswer);
        if (concludingMatch) isCorrect = true;
        var reasonCode = isCorrect
            ? concludingMatch ? PreliminaryGradingReasonCodes.TextConcludingMatch : PreliminaryGradingReasonCodes.ExactMatch
            : AreEqualIgnoringWhitespace(normalizedStudentAnswer, normalizedCorrectAnswer)
                ? PreliminaryGradingReasonCodes.TextMismatchInternalWhitespace
                : PreliminaryGradingReasonCodes.TextMismatch;

        return new PreliminaryGradingResult
        {
            IsCorrect = isCorrect,
            Score = isCorrect ? context.MaxScore : 0m,
            Feedback = isCorrect ? "Correct answer." : "Incorrect answer.",
            ReasonCode = reasonCode
        };
    }

    /// <summary>The segment after the final '=', where a worked solution states its result; null when there is none.</summary>
    private static string? ConcludingSegment(string answer)
    {
        var eq = answer.LastIndexOf('=');
        if (eq <= 0 || eq == answer.Length - 1 || "!<>≠=".Contains(answer[..eq].TrimEnd().LastOrDefault())) return null;
        var segment = answer[(eq + 1)..].Trim();
        return segment.Length == 0 ? null : segment;
    }

    /// <summary>
    /// Students often state the answer at the end of a sentence instead of on its own:
    /// "Áp dụng Newton-Leibniz: 1^3 - 0^3 = 1" or "CV stands for Curriculum Vitae".
    /// Compare the entire conclusion, never an arbitrary suffix of a sentence or expression.
    /// </summary>
    private static bool ConcludesWithAnswer(string student, string correct)
    {
        if (student.Length <= correct.Length) return false;
        var segment = ConcludingSegment(student);
        if (segment != null && string.Equals(WithoutTrailingPunctuation(segment), correct, StringComparison.OrdinalIgnoreCase)) return true;
        if (!student.EndsWith(correct, StringComparison.OrdinalIgnoreCase)) return false;
        var prefix = student[..^correct.Length];
        return AnswerIntroduction.IsMatch(prefix);
    }

    private static readonly System.Text.RegularExpressions.Regex AnswerIntroduction = new(
        @"^(?:(?:đáp án|nghiệm|kết quả)(?: là\s+|\s*:\s*)|(?:the answer|answer)(?: is\s+|\s*:\s*)|[a-z0-9]+ stands for\s+)\z",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static string WithoutTrailingPunctuation(string value)
    {
        var stripped = TrailingSentencePunctuation.Replace(value, "").TrimEnd();
        return stripped.Length == 0 ? value : stripped;
    }

    private static bool AreEqualIgnoringWhitespace(string left, string right)
    {
        static string RemoveWhitespace(string value) =>
            string.Concat(value.Where(character => !char.IsWhiteSpace(character)));

        return string.Equals(
            RemoveWhitespace(left),
            RemoveWhitespace(right),
            StringComparison.OrdinalIgnoreCase);
    }
}
