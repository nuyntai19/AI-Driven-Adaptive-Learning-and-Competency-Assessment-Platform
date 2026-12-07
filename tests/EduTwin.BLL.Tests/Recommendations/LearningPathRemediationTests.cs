using System.Text.Json;
using EduTwin.BLL.Recommendations.Planning;
using EduTwin.Contracts.AssessmentAndReasoning;
using EduTwin.Contracts.CurriculumAndQuestions;
using EduTwin.Contracts.Recommendations;
using EduTwin.DAL.CurriculumAndQuestions;
using EduTwin.DAL.AssessmentAndReasoning;
using EduTwin.DAL.Recommendations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduTwin.BLL.Tests.Recommendations;

public sealed class LearningPathRemediationTests
{
    private static Question Question(ulong id, string focus) => new() {
        QuestionId = id, Difficulty = 2, GradingCriteria = new() { LearningFocuses = [focus] }
    };

    [Fact]
    public void Focuses_UseExplicitObjectives_NotDistractorsOrSolutions_AndMatchLongestTenseFirst()
    {
        var question = Question(1, "Present simple");
        question.ExpectedReasoning = "Use present perfect continuous";
        question.GradingCriteria.CommonErrors = ["Using past perfect"];
        question.Solution = "Present continuous";
        Assert.Equal(["Hiện tại đơn"], LearningPathRemediation.Focuses(question));
        Assert.Equal(["Present simple"], EduTwin.BLL.CurriculumAndQuestions.QuestionOptionMisconceptionStore.Apply(question.GradingCriteria, []).LearningFocuses);
        question.GradingCriteria.LearningFocuses.Clear();
        Assert.Equal(["Hiện tại hoàn thành tiếp diễn"], LearningPathRemediation.Focuses(question));
        question.ExpectedReasoning = null;
        Assert.Empty(LearningPathRemediation.Focuses(question));
    }

    [Theory]
    // Wording copied from the seeded Math banks (QuestionSeedTemplates /
    // EduTwinSeedFactory.Expanded), which never set LearningFocuses.
    [InlineData("Sử dụng bảng nguyên hàm cơ bản.", "Nguyên hàm cơ bản")]
    [InlineData("Tìm nguyên hàm, sau đó áp dụng công thức Newton-Leibniz.", "Tính tích phân bằng công thức Newton-Leibniz")]
    [InlineData("Biết nguyên hàm cơ bản của các hàm lượng giác.", "Nguyên hàm lượng giác")]
    [InlineData("Áp dụng phương pháp đổi biến số để đưa tích phân về dạng cơ bản.", "Nguyên hàm, tích phân bằng đổi biến số")]
    [InlineData("Chọn chính xác u và dv cho phương pháp từng phần. Nhớ công thức từng phần và tính chính xác các tích phân.", "Nguyên hàm, tích phân từng phần")]
    [InlineData("Học sinh nhớ điều kiện tồn tại của biểu thức logarit là biểu thức dưới dấu logarit phải dương.", "Điều kiện xác định của hàm số logarit")]
    [InlineData("Biến đổi số nguyên dưới dấu logarit thành lũy thừa của cơ số tương ứng. Sử dụng tính chất log_a(a^n) = n.", "Tính giá trị biểu thức logarit")]
    [InlineData("Đưa hai vế về cùng cơ số 3. Sau đó cân bằng số mũ.", "Phương trình mũ")]
    [InlineData("Đặt điều kiện. Dùng công thức tổng hai logarit cùng cơ số. Giải phương trình bậc 2 và đối chiếu điều kiện.", "Phương trình logarit")]
    [InlineData("Biến đổi vế phải về cùng cơ số. Sử dụng tính chất hàm số mũ cơ số nhỏ hơn 1 nghịch biến (đổi chiều). Giải bất phương trình bậc 2.", "Bất phương trình mũ và logarit")]
    [InlineData("Nhận biết điều kiện để phân thức xác định là mẫu số phải khác 0, từ đó giải phương trình x - 2 = 0.", "Tập xác định của hàm số")]
    [InlineData("Hiểu giao điểm với trục hoành là nghiệm của phương trình y = 0. Giải phương trình bậc hai.", "Giải phương trình bậc hai")]
    [InlineData("Áp dụng công thức hoành độ đỉnh -b/2a. Thay hoành độ vào hàm số để tìm tung độ.", "Đỉnh của parabol")]
    [InlineData("Sử dụng đạo hàm để xét chiều biến thiên. Tính y', giải bất phương trình y' < 0 và kết luận.", "Đạo hàm và chiều biến thiên của hàm số")]
    [InlineData("Hoành độ đỉnh x = -b/2a = 2; tung độ y = 2² - 4·2 + 3 = -1.", "Đỉnh của parabol")]
    [InlineData("Δ = (-4)² - 4·2·2 = 16 - 16 = 0.", "Biệt thức và số nghiệm của phương trình bậc hai")]
    [InlineData("x² - x - 6 = (x+2)(x-3); tam thức âm trong khoảng hai nghiệm nên nghiệm là (-2;3).", "Bất phương trình bậc hai")]
    [InlineData("Áp dụng công thức khoảng cách: căn(3²+4²)=5.", "Khoảng cách giữa hai điểm")]
    [InlineData("a · b = x₁x₂ + y₁y₂ = 2·3 + (-1)·4 = 6 - 4 = 2.", null)] // no standard sub-part is stated, so no focus is guessed
    public void Focuses_DetectMathSubParts_FromSeededObjective_WithoutAuthoredLabels(string objective, string? expected)
    {
        var question = new Question { QuestionId = 1, Difficulty = 2, ExpectedReasoning = objective };
        Assert.Equal(expected == null ? [] : [expected], LearningPathRemediation.Focuses(question));
    }

    [Fact]
    public void WeakFocuses_SeparateMathSubParts_SoOnlyTheFailedPartIsRepaired()
    {
        var observations = new[] {
            new LearningPathRemediation.Observation(1, ["Nguyên hàm, tích phân bằng đổi biến số"], false, false),
            new LearningPathRemediation.Observation(2, ["Nguyên hàm, tích phân bằng đổi biến số"], false, false),
            new LearningPathRemediation.Observation(3, ["Nguyên hàm cơ bản"], true, false),
            new LearningPathRemediation.Observation(4, ["Nguyên hàm cơ bản"], true, false)
        };
        Assert.Equal(["Nguyên hàm, tích phân bằng đổi biến số"], LearningPathRemediation.WeakFocuses(observations));
    }

    [Fact]
    public async Task MathLegacyBank_WeakSubPartCreatesFocusedChildSet_NotAnotherMainSet()
    {
        using var f = new LearningPathV4Fixture();
        const string weak = "Nguyên hàm, tích phân bằng đổi biến số";
        // Real seeded Math questions carry no LearningFocuses; the sub-part is
        // only stated in the authored ExpectedReasoning.
        foreach (var question in await f.Db.Questions.Where(q => q.PrimaryTopicNodeId == 201).ToListAsync())
            question.ExpectedReasoning = question.QuestionId % 2 == 1
                ? "Áp dụng phương pháp đổi biến số để đưa tích phân về dạng cơ bản."
                : "Sử dụng bảng nguyên hàm cơ bản.";
        await f.Db.SaveChangesAsync();
        var goal = await f.Planner.CreateOrUpdateGoalAsync(f.Center, f.Student, new CreateLearningGoalRequest {
            SubjectId = f.Math, Title = "Toán", TargetSkillIds = ["201"], AvailableMinutesPerDay = 15, AvailableDaysPerWeek = 5,
            Schedule = new() { QuestionReuseDelayDays = 0 } });
        var plan = await f.Planner.GeneratePathProposalAsync(f.Center, f.Student, new GeneratePathProposalRequest { GoalId = goal.GoalId, SubjectId = f.Math });
        await f.Planner.AcceptPathProposalAsync(f.Center, f.Student, plan.ProposalId);
        var original = plan.Milestones.SelectMany(m => m.Missions).First(m => m.Purpose == "Practice");
        await Finish(f, original.MissionId, true, weak);
        var missions = (await Plan(f)).Milestones.SelectMany(m => m.Missions).ToList();
        // The bug: Math used to gain another main set here instead of a child set.
        Assert.Single(missions, m => m.Purpose == "Practice" && m.RemediationRound == 0);
        var branch = Assert.Single(missions, m => m.Purpose == "Practice" && m.RemediationRound == 1);
        Assert.Equal([weak], branch.RemediationFocuses);
        Assert.Equal(original.MissionId, branch.RemediationSourceMissionId);
        Assert.Contains(missions, m => m.Purpose == "Study" && m.RemediationRound == 1);
        // The child set actually issued is ~80% weak-part questions plus at most one contrast question.
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(branch.MissionId));
        var issued = run.Activities.Where(a => a.Question?.Question != null).Select(a => a.Question!.Question!).ToList();
        Assert.True(issued.Count >= 5, $"branch issued only {issued.Count} questions");
        Assert.Equal(issued.Count - 1, issued.Count(q => LearningPathRemediation.Focuses(
            f.Db.Questions.Single(dbQuestion => dbQuestion.QuestionId == q.QuestionId)).Contains(weak)));
    }

    [Theory]
    [InlineData("không biết", true)]
    [InlineData("Kết quả cần đánh giá thêm", false)]
    public async Task NullMathGrade_UsesTheSameNonAnswerRuleForAccuracyAndFocusedRepair(string answer, bool needsRepair)
    {
        using var f = new LearningPathV4Fixture();
        const string focus = "Định lý Viète";
        foreach (var question in await f.Db.Questions.Where(q => q.PrimaryTopicNodeId == 201).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = [focus] };
        await f.Db.SaveChangesAsync();
        var goal = await f.Planner.CreateOrUpdateGoalAsync(f.Center, f.Student, new CreateLearningGoalRequest {
            SubjectId = f.Math, Title = "Toán", TargetSkillIds = ["201"], AvailableMinutesPerDay = 15, AvailableDaysPerWeek = 5,
            Schedule = new() { QuestionReuseDelayDays = 0 } });
        var proposal = await f.Planner.GeneratePathProposalAsync(f.Center, f.Student,
            new GeneratePathProposalRequest { GoalId = goal.GoalId, SubjectId = f.Math });
        await f.Planner.AcceptPathProposalAsync(f.Center, f.Student, proposal.ProposalId);
        var original = proposal.Milestones.SelectMany(m => m.Missions).First(m => m.Purpose == "Practice");
        var run = await f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(original.MissionId));
        Assert.Equal(6, run.Activities.Count);
        foreach (var activity in run.Activities)
            await f.Execution.SubmitActivityAsync(f.Center, f.Student, activity.ActivityRunId,
                new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = activity.Question!.Question!.QuestionId, FinalAnswer = answer });
        foreach (var attempt in await f.Db.Attempts.Where(a => a.SessionRunId == run.SessionRunId).ToListAsync())
        {
            attempt.IsCorrect = null; // Numeric parser cannot interpret the submitted text.
            attempt.Status = AttemptStatus.NeedsTeacherReview;
        }
        foreach (var job in await f.Db.AIAnalysisJobs.ToListAsync()) job.Status = AIJobStatus.Completed;
        await f.Db.SaveChangesAsync();
        var result = await f.Evaluator.EvaluateMissionRunAsync(f.Center, f.Student, run.SessionRunId);
        var missions = (await Plan(f)).Milestones.SelectMany(m => m.Missions).ToList();
        if (needsRepair)
        {
            Assert.Equal(0m, result.PracticeAccuracy);
            var child = Assert.Single(missions, m => m.Purpose == "Practice" && m.RemediationRound == 1);
            Assert.Equal([focus], child.RemediationFocuses);
            Assert.Equal(original.MissionId, child.RemediationSourceMissionId);
            Assert.Contains(missions, m => m.Purpose == "Study" && m.RemediationRound == 1);
            Assert.Single(missions, m => m.Purpose == "Practice" && m.RemediationRound == 0);
        }
        else
        {
            Assert.Null(result.PracticeAccuracy);
            Assert.DoesNotContain(missions, m => m.RemediationRound > 0);
        }
    }

    [Fact]
    public void Selector_BalancesWeakParts_PrefersNewVariants_AndKeepsAContrastQuestion()
    {
        var pool = Enumerable.Range(1, 8).Select(id => Question((ulong)id, id % 2 == 0 ? "A" : "B"))
            .Concat(Enumerable.Range(9, 4).Select(id => Question((ulong)id, "C"))).ToList();
        var selected = LearningPathRemediation.Select(pool, ["A", "B"], [1], [1], 2, 6, new Random(42));
        Assert.Equal(6, selected.Count);
        Assert.Equal(5, selected.Count(question => LearningPathRemediation.Focuses(question).Any(focus => focus is "A" or "B")));
        Assert.Contains(selected, question => LearningPathRemediation.Focuses(question).Contains("A"));
        Assert.Contains(selected, question => LearningPathRemediation.Focuses(question).Contains("B"));
        Assert.DoesNotContain(selected, question => question.QuestionId == 1);
        Assert.Equal(6, selected.Select(question => question.QuestionId).Distinct().Count());
    }

    [Fact]
    public void SmallTargetBank_ShortensTheSet_InsteadOfSubstitutingUnrelatedQuestions()
    {
        var selected = LearningPathRemediation.Select([Question(1, "A"), Question(2, "B"), Question(3, "B"), Question(4, "B")],
            ["A"], [], [], 2, 6, new Random(1));
        Assert.Single(selected);
        Assert.Contains(selected, question => question.QuestionId == 1);
    }

    [Fact]
    public void Readiness_RequiresEachFocusAndDistinctQuestions_AndDiscountsHints()
    {
        var answers = new[] {
            new LearningPathRemediation.Observation(1, ["A"], true, false),
            new LearningPathRemediation.Observation(2, ["A"], true, false),
            new LearningPathRemediation.Observation(3, ["A"], true, false)
        };
        Assert.True(LearningPathRemediation.Secure(["A"], answers));
        Assert.False(LearningPathRemediation.Secure(["A", "B"], answers));
        Assert.False(LearningPathRemediation.Secure(["A"], [answers[0], answers[0], answers[0]]));
        Assert.False(LearningPathRemediation.Secure(["A"], answers.Select(answer => answer with { Hinted = true })));
    }

    [Theory]
    [InlineData(1, 12, 6, 1, 0)]
    [InlineData(2, 12, 6, 2, 0)]
    [InlineData(3, 12, 6, 3, 0)]
    [InlineData(4, 12, 6, 4, 1)]
    [InlineData(8, 12, 6, 5, 1)]
    [InlineData(8, 12, 2, 2, 0)]
    [InlineData(0, 12, 6, 0, 0)]
    public void Composition_NeverDilutesWeakPractice_InShortOrScarceSets(int weak, int other, int size, int expectedWeak, int expectedOther)
    {
        Assert.Equal((expectedWeak, expectedOther), LearningPathRemediation.Composition(weak, other, size));
    }

    [Fact]
    public void Labels_SeparateMainSetsFromRepairRounds_AndExplainTheOrigin()
    {
        var main1 = new ProposedMissionDto { MissionId = "main1", SkillId = "A", Purpose = "Practice", SetNumber = 1, Title = "Rèn kỹ năng: Thì · bộ 1" };
        var main2 = new ProposedMissionDto { MissionId = "main2", SkillId = "A", Purpose = "Practice", SetNumber = 2, Title = "Rèn kỹ năng: Thì · bộ 2" };
        var branch = new ProposedMissionDto { MissionId = "branch1", SkillId = "A", Purpose = "Practice", SetNumber = 3, RemediationRound = 1,
            Title = "Rèn lại: Hiện tại tiếp diễn · vòng 1 · bộ 3", RemediationFocuses = ["Hiện tại tiếp diễn"], RemediationSourceMissionId = "main2" };
        var follow = new ProposedMissionDto { MissionId = "branch2", SkillId = "A", Purpose = "Practice", SetNumber = 4, RemediationRound = 2,
            RemediationFocuses = ["Hiện tại tiếp diễn"], RemediationSourceMissionId = "branch1" };
        var next = new ProposedMissionDto { MissionId = "main3", SkillId = "A", Purpose = "Practice", SetNumber = 5, Title = "Rèn kỹ năng: Thì · bộ 5" };
        var missions = new[] { main1, main2, branch, follow, next };
        var numbers = LearningPathRemediation.MainSetNumbers(missions);
        Assert.Equal(3u, numbers[next.MissionId]);
        Assert.DoesNotContain(branch.MissionId, numbers.Keys);
        Assert.Equal("Rèn lại bằng bài tập: Hiện tại tiếp diễn · vòng 1", LearningPathRemediation.DisplayTitle(branch, numbers));
        Assert.Equal("Rèn kỹ năng: Thì · bộ 3", LearningPathRemediation.DisplayTitle(next, numbers));
        Assert.Equal("Nhánh bổ trợ sau bộ luyện chính 2", LearningPathRemediation.OriginLabel(branch, missions.ToDictionary(m => m.MissionId), numbers));
        Assert.Equal("Tiếp nối bài tập phần yếu vòng 1", LearningPathRemediation.OriginLabel(follow, missions.ToDictionary(m => m.MissionId), numbers));
    }

    [Fact]
    public async Task LegacyBranch_ShowsRepairExercisesWithoutMainNumber_AndActuallyIssuesOnlyTheWeakQuestion_WhenScarce()
    {
        using var fixture = new LearningPathV4Fixture();
        foreach (var question in await fixture.Db.Questions.Where(q => q.PrimaryTopicNodeId == 101).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = [question.QuestionId == 10101 ? "Hiện tại tiếp diễn" : "Hiện tại đơn"] };
        await fixture.Db.SaveChangesAsync();
        var original = await fixture.Activate("Practice", "101");
        await Finish(fixture, original.MissionId, true);
        var plan = await Plan(fixture);
        var branch = plan.Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == 1);
        branch.Title = "Rèn lại: Hiện tại tiếp diễn · vòng 1 · bộ 3";
        var path = await fixture.Db.LearningPaths.SingleAsync(p => p.Status == LearningPathStatus.Active);
        path.PlanJson = JsonSerializer.SerializeToDocument(plan, LearningPathV4Data.Json);
        await fixture.Db.SaveChangesAsync();
        var agenda = await fixture.Planner.GetLearningAgendaAsync(fixture.Center, fixture.Student, fixture.English);
        var item = Assert.Single(agenda.Missions, m => m.MissionId == branch.MissionId);
        Assert.Equal(0u, item.SetNumber);
        Assert.Equal(0u, item.EstimatedSets);
        Assert.Equal(1u, item.QuestionCount);
        Assert.Equal("Nhánh bổ trợ sau bộ luyện chính 1", item.RemediationOriginLabel);
        Assert.Contains("bằng bài tập", item.Title);
        Assert.DoesNotContain("bộ 3", item.Title);
        var run = await fixture.Execution.StartMissionAsync(fixture.Center, fixture.Student, Guid.Parse(branch.MissionId));
        var activity = Assert.Single(run.Activities);
        Assert.Equal("Practice", activity.ActivityType);
        Assert.Equal(10101ul, activity.Question!.Question!.QuestionId);
        Assert.DoesNotContain("bộ 3", run.Title);
    }
    [Fact]
    public void CheckGate_ProtectsUnfinishedRepair_ButPreservesPlacementAndDiagnosticPolicies()
    {
        var branch = new ProposedMissionDto { MissionId = "branch", SkillId = "101", Purpose = "Practice", RemediationRound = 1 };
        var check = new ProposedMissionDto { MissionId = "check", SkillId = "101", Purpose = "IndependentCheck" };
        var plan = new PathProposalDto { Milestones = [new() { Missions = [branch, check] }] };
        Assert.NotNull(LearningPathRemediation.CheckBlockReason(plan, check));
        Assert.Null(LearningPathRemediation.CheckBlockReason(plan, branch));
        plan.Milestones[0].ReadyForCheck = true;
        Assert.Null(LearningPathRemediation.CheckBlockReason(plan, check));
        plan.Milestones[0].ReadyForCheck = false;
        plan.IsPlacement = true;
        Assert.Null(LearningPathRemediation.CheckBlockReason(plan, check));
        plan.IsPlacement = false;
        check.IsProbe = true;
        Assert.Null(LearningPathRemediation.CheckBlockReason(plan, check));
    }

    [Theory]
    [InlineData("FOCUS_REPAIR_SUPPORT", true, "NeedsQuestions")]
    [InlineData("FOCUS_REPAIR_NEEDS_QUESTIONS", true, "NeedsQuestions")]
    [InlineData("FOCUS_REPAIR_SUPPORT", false, "NeedsSupport")]
    [InlineData("FOCUS_REPAIR_BRANCH", false, "NeedsPractice")]
    [InlineData("FOCUS_REPAIR_RETURN", false, "ReturnedToMain")]
    public void Progress_ExplainsCurrentAndLegacyFollowUpDecisions(string code, bool missing, string expected)
        => Assert.Equal(expected, LearningPathRemediation.ProgressStatus(code, missing));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScarceBranch_CanContinueWithoutThreeQuestionsPerFocus_ButCannotStartFinalCheck(bool answerWrong)
    {
        using var fixture = new LearningPathV4Fixture();
        foreach (var question in await fixture.Db.Questions.Where(q => q.PrimaryTopicNodeId == 101).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = [question.QuestionId == 10101 ? "Hiện tại tiếp diễn" : "Hiện tại đơn"] };
        await fixture.Db.SaveChangesAsync();
        var original = await fixture.Activate("Practice", "101");
        await Finish(fixture, original.MissionId, true);
        var branch = (await Plan(fixture)).Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == 1);
        await Finish(fixture, branch.MissionId, answerWrong);
        var plan = await Plan(fixture);
        Assert.False(plan.Milestones.Single().ReadyForCheck);
        Assert.Contains(plan.Milestones.Single().Missions, m => m.Purpose == "Practice" && m.RemediationRound == 2);
        var agenda = await fixture.Planner.GetLearningAgendaAsync(fixture.Center, fixture.Student, fixture.English);
        var completedBranch = Assert.Single(agenda.Missions, m => m.MissionId == branch.MissionId);
        Assert.Equal("NeedsPractice", completedBranch.RemediationStatus);
        Assert.Contains("không cần liên tiếp", completedBranch.Advice);
        var check = Assert.Single(agenda.Missions, m => m.Purpose == "IndependentCheck");
        Assert.False(check.CanStart);
        Assert.False(check.CanRetry);
        var runCount = await fixture.Db.LearningPathSessionRuns.CountAsync();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Execution.StartMissionAsync(fixture.Center, fixture.Student, Guid.Parse(check.MissionId)));
        Assert.Contains("Nhánh ôn", error.Message);
        Assert.Equal(runCount, await fixture.Db.LearningPathSessionRuns.CountAsync());
    }

    [Fact]
    public async Task WrongRepairWithEnoughQuestions_CreatesRoundsTwoAndThree_AndKeepsCheckLocked()
    {
        using var fixture = new LearningPathV4Fixture();
        foreach (var question in await fixture.Db.Questions.Where(q => q.PrimaryTopicNodeId == 101).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = ["Hiện tại tiếp diễn"] };
        await fixture.Db.SaveChangesAsync();
        var original = await fixture.Activate("Practice", "101");
        await Finish(fixture, original.MissionId, true);
        var first = (await Plan(fixture)).Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == 1);
        await Finish(fixture, first.MissionId, true);
        var second = (await Plan(fixture)).Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == 2);
        Assert.Equal(first.MissionId, second.RemediationSourceMissionId);
        await Finish(fixture, second.MissionId, true);
        var third = (await Plan(fixture)).Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == 3);
        Assert.Equal(second.MissionId, third.RemediationSourceMissionId);
        var agenda = await fixture.Planner.GetLearningAgendaAsync(fixture.Center, fixture.Student, fixture.English);
        Assert.Contains(agenda.Missions, m => m.MissionId == second.MissionId && m.RemediationStatus == "NeedsPractice");
        Assert.False(Assert.Single(agenda.Missions, m => m.Purpose == "IndependentCheck").CanStart);
    }
    [Theory]
    [InlineData(5, 4, 0, 1)]
    [InlineData(5, 3, 0, 0)]
    [InlineData(10, 7, 0, 1)]
    [InlineData(10, 6, 0, 0)]
    [InlineData(10, 7, 1, 0)]
    public async Task RepairPassingSets_UsesInclusive70Percent_WithHintWeighting(int total, int correct, int hinted, int expected)
    {
        using var fixture = new LearningPathV4Fixture();
        var mission = await fixture.Activate("Practice", "101");
        mission.RemediationRound = 1;
        var now = DateTime.UtcNow;
        var session = await fixture.Db.LearningPathSessions.SingleAsync(s => s.SessionId == Guid.Parse(mission.MissionId));
        var run = new LearningPathSessionRun { CenterId = fixture.Center, StudentId = fixture.Student,
            Session = session, SessionId = session.SessionId, Status = SessionRunStatus.Completed,
            StartedAt = now, LastActivityAt = now, CompletedAt = now, CreatedAt = now, UpdatedAt = now };
        for (var i = 0; i < total; i++)
        {
            var attempt = new Attempt { CenterId = fixture.Center, StudentId = fixture.Student,
                QuestionId = 10101ul + (ulong)i, FinalAnswer = "fixture", ReasoningLanguage = "vi",
                IsCorrect = i < correct, Status = AttemptStatus.Completed, ClientSubmissionId = Guid.NewGuid(),
                CreatedAt = now, UpdatedAt = now };
            fixture.Db.IssuedItems.Add(new IssuedItem { CenterId = fixture.Center, Attempt = attempt,
                IssuedAt = now, CreatedAt = now, UpdatedAt = now,
                ActivityRun = new ActivityRun { CenterId = fixture.Center, SessionRun = run,
                    StartedAt = now, CreatedAt = now, UpdatedAt = now,
                    ActivityType = "Practice", AssistanceRequestedCount = i < hinted ? 1u : 0u } });
        }
        await fixture.Db.SaveChangesAsync();

        Assert.Equal(expected, await LearningPathRemediation.PassingSetsAsync(fixture.Db, run, mission, [mission], default));
    }

    [Fact]
    public async Task TwoPassingRepairSetsSeparatedByFailure_ReturnToMain_WithoutPerFocusGate()
    {
        using var fixture = new LearningPathV4Fixture();
        foreach (var question in await fixture.Db.Questions.Where(q => q.PrimaryTopicNodeId == 101).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = ["Hiện tại tiếp diễn"] };
        await fixture.Db.SaveChangesAsync();
        var original = await fixture.Activate("Practice", "101");
        await Finish(fixture, original.MissionId, true);
        foreach (var (round, fail) in new[] { (1u, false), (2u, true), (3u, false) })
        {
            var branch = (await Plan(fixture)).Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == round);
            var result = await Finish(fixture, branch.MissionId, fail);
            Assert.Contains("từ 70% trở lên", result.NextStep);
            if (round < 3) Assert.DoesNotContain("Quay lại bộ luyện tổng hợp", result.NextStep);
            else Assert.Contains("Quay lại bộ luyện tổng hợp", result.NextStep);
        }
        var plan = await Plan(fixture);
        Assert.DoesNotContain(plan.Milestones.Single().Missions, m => m.RemediationRound == 4);
        Assert.Equal(2, plan.Milestones.Single().Missions.Count(m => m.Purpose == "Practice" && m.RemediationRound == 0));
        Assert.False(plan.Milestones.Single().ReadyForCheck);
    }

    [Fact]
    public async Task AllWrongFiveQuestionSet_CreatesRepair_ThenTwoFourOfFiveSetsReturnToMainAcrossFailure()
    {
        using var fixture = new LearningPathV4Fixture();
        foreach (var question in await fixture.Db.Questions.Where(q => q.PrimaryTopicNodeId == 101).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = ["Hiện tại tiếp diễn"] };
        await fixture.Db.SaveChangesAsync();
        var original = await fixture.Activate("Practice", "101");
        var failed = await Finish(fixture, original.MissionId, true, questionCount: 5, correctCount: 0);
        Assert.Equal(0m, failed.PracticeAccuracy);
        Assert.Contains("0/2 bộ ôn đạt từ 70% trở lên", failed.NextStep);
        Assert.Single((await Plan(fixture)).Milestones.Single().Missions, m => m.RemediationRound == 1 && m.Purpose == "Practice");

        foreach (var (round, correct) in new[] { (1u, 4), (2u, 3), (3u, 4) })
        {
            var branch = (await Plan(fixture)).Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == round);
            var result = await Finish(fixture, branch.MissionId, false, questionCount: 5, correctCount: correct);
            Assert.Equal(correct / 5m, result.PracticeAccuracy);
            var milestone = (await Plan(fixture)).Milestones.Single();
            Assert.False(milestone.ReadyForCheck);
            if (round < 3)
            {
                Assert.Contains("1/2 bộ ôn đạt từ 70% trở lên", result.NextStep);
                Assert.DoesNotContain("Quay lại bộ luyện tổng hợp", result.NextStep);
                Assert.Single(milestone.Missions, m => m.Purpose == "Practice" && m.RemediationRound == round + 1);
            }
            else
            {
                Assert.Contains("Đã có 2 bộ ôn đạt từ 70% trở lên", result.NextStep);
                Assert.Contains("Quay lại bộ luyện tổng hợp", result.NextStep);
                Assert.DoesNotContain(milestone.Missions, m => m.RemediationRound == 4);
                Assert.Equal(2, milestone.Missions.Count(m => m.Purpose == "Practice" && m.RemediationRound == 0));
                var agenda = await fixture.Planner.GetLearningAgendaAsync(fixture.Center, fixture.Student, fixture.English);
                Assert.Equal("ReturnedToMain", Assert.Single(agenda.Missions, m => m.MissionId == branch.MissionId).RemediationStatus);
            }
        }
    }

    private static async Task<V4SessionEvaluationResultDto> Finish(LearningPathV4Fixture fixture, string missionId, bool missWeak, string weak = "Hiện tại tiếp diễn", uint? questionCount = null, int? correctCount = null)
    {
        var run = await fixture.Execution.StartMissionAsync(fixture.Center, fixture.Student, Guid.Parse(missionId), new StartMissionRequest { QuestionCount = questionCount });
        if (questionCount.HasValue) Assert.Equal((int)questionCount.Value, run.Activities.Count);
        var index = 0;
        foreach (var activity in run.Activities)
        {
            var question = await fixture.Db.Questions.SingleAsync(q => q.QuestionId == activity.Question!.Question!.QuestionId);
            var wrong = correctCount.HasValue ? index >= correctCount.Value : missWeak && LearningPathRemediation.Focuses(question).Contains(weak);
            index++;
            await fixture.Execution.SubmitActivityAsync(fixture.Center, fixture.Student, activity.ActivityRunId,
                new SubmitActivityRequest { ClientSubmissionId = Guid.NewGuid(), QuestionId = question.QuestionId, FinalAnswer = wrong ? "wrong" : question.CorrectAnswer });
        }
        foreach (var attempt in await fixture.Db.Attempts.Where(a => a.Status != AttemptStatus.Completed).ToListAsync())
        { attempt.Status = AttemptStatus.Completed; await fixture.Assess(attempt); }
        foreach (var job in await fixture.Db.AIAnalysisJobs.ToListAsync()) job.Status = AIJobStatus.Completed;
        await fixture.Db.SaveChangesAsync();
        return await fixture.Evaluator.EvaluateMissionRunAsync(fixture.Center, fixture.Student, run.SessionRunId);
    }

    private static async Task<PathProposalDto> Plan(LearningPathV4Fixture fixture) => JsonSerializer.Deserialize<PathProposalDto>(
        (await fixture.Db.LearningPaths.SingleAsync(path => path.Status == LearningPathStatus.Active)).PlanJson!.RootElement.GetRawText(), LearningPathV4Data.Json)!;

    [Fact]
    public async Task RelatedTopicPractice_AllWrongCreatesItsOwnChildBeforeTakingCheck()
    {
        using var f = new LearningPathV4Fixture();
        var parent = await f.Activate("Practice", "101");
        var path = await f.Db.LearningPaths.SingleAsync(p => p.Status == LearningPathStatus.Active);
        var plan = await Plan(f);
        var steps = plan.Milestones.SelectMany(m => m.Missions).ToList();
        steps.Single(m => m.MissionId == parent.MissionId).AssessedSkillIds = ["102"];
        path.PlanJson = JsonSerializer.SerializeToDocument(plan, LearningPathV4Data.Json);
        foreach (var q in await f.Db.Questions.Where(q => q.PrimaryTopicNodeId == 102).ToListAsync())
            q.GradingCriteria = new() { LearningFocuses = ["synthetic-focus"] };
        await f.Db.SaveChangesAsync();
        var result = await Finish(f, parent.MissionId, true, "synthetic-focus");
        Assert.Equal(0m, result.PracticeAccuracy);
        steps = (await Plan(f)).Milestones.SelectMany(m => m.Missions).ToList();
        var child = Assert.Single(steps, m => m.RemediationSourceMissionId == parent.MissionId);
        Assert.Equal(["102"], child.AssessedSkillIds);
        var check = steps.Single(m => m.Purpose == "IndependentCheck");
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(check.MissionId)));
        Assert.False((await f.Planner.GetLearningAgendaAsync(f.Center, f.Student, f.English)).Missions.Single(m => m.MissionId == check.MissionId).CanStart);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothSubjects_WeakSetCreatesFocusedPractice_NotAnotherMainSet(bool math)
    {
        using var f = new LearningPathV4Fixture();
        var subject = math ? f.Math : f.English;
        ulong skill = math ? 201ul : 101ul;
        var weak = math ? "Ứng dụng hình học của tích phân" : "Hiện tại tiếp diễn";
        foreach (var question in await f.Db.Questions.Where(q => q.PrimaryTopicNodeId == skill).ToListAsync())
            question.ExpectedReasoning = math ? "Dùng tích phân để tính diện tích hình phẳng." : "Use the present continuous.";
        await f.Db.SaveChangesAsync();
        var goal = await f.Planner.CreateOrUpdateGoalAsync(f.Center, f.Student, new CreateLearningGoalRequest {
            SubjectId = subject, Title = weak, TargetSkillIds = [skill.ToString()], AvailableMinutesPerDay = 15, AvailableDaysPerWeek = 5,
            Schedule = new() { QuestionReuseDelayDays = 0 } });
        var plan = await f.Planner.GeneratePathProposalAsync(f.Center, f.Student, new GeneratePathProposalRequest { GoalId = goal.GoalId, SubjectId = subject });
        await f.Planner.AcceptPathProposalAsync(f.Center, f.Student, plan.ProposalId);
        var original = plan.Milestones.SelectMany(m => m.Missions).First(m => m.Purpose == "Practice");
        await Finish(f, original.MissionId, true, weak);
        var missions = (await Plan(f)).Milestones.SelectMany(m => m.Missions).ToList();
        Assert.Single(missions, m => m.Purpose == "Practice" && m.RemediationRound == 0);
        var branch = Assert.Single(missions, m => m.Purpose == "Practice" && m.RemediationRound == 1);
        Assert.Equal([weak], branch.RemediationFocuses);
        var agenda = await f.Planner.GetLearningAgendaAsync(f.Center, f.Student, subject);
        Assert.False(agenda.Missions.Single(m => m.MissionId == original.MissionId).CanRetry);
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => f.Execution.StartMissionAsync(f.Center, f.Student,
            Guid.Parse(original.MissionId), new StartMissionRequest { Retry = true }));
        Assert.Equal(LearningPathRemediation.MainBlocked, blocked.Message);
        var check = missions.First(m => m.Purpose == "IndependentCheck");
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Execution.StartMissionAsync(f.Center, f.Student, Guid.Parse(check.MissionId)));
        await Finish(f, branch.MissionId, false, weak);
        missions = (await Plan(f)).Milestones.SelectMany(m => m.Missions).ToList();
        Assert.Single(missions, m => m.Purpose == "Practice" && m.RemediationRound == 0);
        Assert.Contains(missions, m => m.Purpose == "Practice" && m.RemediationRound == 2);
    }

    [Fact]
    public async Task FailedPart_BranchesIntoFocusedStudyAndPractice_ThenReturnsAfterVerifiedPractice()
    {
        using var fixture = new LearningPathV4Fixture();
        foreach (var question in await fixture.Db.Questions.Where(q => q.PrimaryTopicNodeId == 101).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = [question.QuestionId % 2 == 1 ? "Hiện tại tiếp diễn" : "Hiện tại đơn"] };
        await fixture.Db.SaveChangesAsync();
        // Keep enough unseen variants for two repair rounds; repeated exposed
        // answers are deliberately weaker evidence and must not pass this test.
        for (ulong id = 10113; id <= 10132; id++) fixture.Db.Questions.Add(new Question {
            QuestionId = id, CenterId = fixture.Center, SubjectId = fixture.English, PrimaryTopicNodeId = 101,
            QuestionType = QuestionType.ShortAnswer, AnswerEvaluationMode = QuestionAnswerEvaluationMode.TextExact,
            QuestionText = $"Biến thể #{id}", CorrectAnswer = $"answer-{id}", Solution = "Ví dụ đã biên soạn",
            LanguageCode = "vi", Status = QuestionStatus.Active, MaxScore = 10, Difficulty = 1, GradeLevel = 10,
            GradingCriteria = new() { LearningFocuses = [id % 2 == 1 ? "Hiện tại tiếp diễn" : "Hiện tại đơn"] },
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        });
        await fixture.Db.SaveChangesAsync();
        var original = await fixture.Activate("Practice", "101");
        await Finish(fixture, original.MissionId, true);
        var plan = await Plan(fixture);
        var branch = Assert.Single(plan.Milestones.SelectMany(m => m.Missions), m => m.Purpose == "Practice" && m.RemediationRound == 1);
        Assert.Equal(["Hiện tại tiếp diễn"], branch.RemediationFocuses);
        Assert.Equal(original.MissionId, branch.RemediationSourceMissionId);
        Assert.Contains(plan.Milestones.SelectMany(m => m.Missions), m => m.Purpose == "Study" && m.RemediationRound == 1);
        var result = await Finish(fixture, branch.MissionId, false);
        Assert.DoesNotContain("Quay lại bộ luyện tổng hợp", result.NextStep);
        plan = await Plan(fixture);
        var second = Assert.Single(plan.Milestones.SelectMany(m => m.Missions), m => m.Purpose == "Practice" && m.RemediationRound == 2);
        result = await Finish(fixture, second.MissionId, false);
        var diagnosticPlan = await Plan(fixture);
        var secondId = Guid.Parse(second.MissionId);
        var diagnosticRun = await fixture.Db.LearningPathSessionRuns.Include(r => r.Session).SingleAsync(r => r.SessionId == secondId);
        var diagnostic = await LearningPathRemediation.ObserveAsync(fixture.Db, diagnosticRun, second, diagnosticPlan.Milestones.Single().Missions, default);
        Assert.True(result.NextStep?.Contains("Quay lại bộ luyện tổng hợp") == true,
            $"Accuracy={result.PracticeAccuracy}; priorStreak={second.PassStreak}; current={JsonSerializer.Serialize(diagnostic.Current)}; recent={JsonSerializer.Serialize(diagnostic.History.Take(8))}");
        Assert.False((await Plan(fixture)).Milestones.Single().ReadyForCheck);
        var agenda = await fixture.Planner.GetLearningAgendaAsync(fixture.Center, fixture.Student, fixture.English);
        Assert.Contains(agenda.Missions, m => m.RemediationRound == 1 && m.RemediationFocuses.Contains("Hiện tại tiếp diễn"));
        Assert.All(agenda.Missions.Where(m => m.Purpose == "Study" && m.RemediationRound > 0), m => Assert.Equal("Skipped", m.Status));
    }

    [Fact]
    public async Task RepeatedFailure_StopsAutomaticDrilling_WithoutMarkingReadyOrDuplicatingFollowUp()
    {
        using var fixture = new LearningPathV4Fixture();
        foreach (var question in await fixture.Db.Questions.Where(q => q.PrimaryTopicNodeId == 101).ToListAsync())
            question.GradingCriteria = new() { LearningFocuses = ["Hiện tại tiếp diễn"] };
        await fixture.Db.SaveChangesAsync();
        var original = await fixture.Activate("Practice", "101");
        await Finish(fixture, original.MissionId, true);
        var plan = await Plan(fixture);
        var branch = plan.Milestones.Single().Missions.Single(m => m.Purpose == "Practice" && m.RemediationRound == 1);
        branch.RemediationRound = LearningPathRemediation.MaxRounds;
        var path = await fixture.Db.LearningPaths.SingleAsync(p => p.Status == LearningPathStatus.Active);
        path.PlanJson = JsonSerializer.SerializeToDocument(plan, LearningPathV4Data.Json);
        await fixture.Db.SaveChangesAsync();
        var result = await Finish(fixture, branch.MissionId, true);
        Assert.Contains("Tạm dừng", result.NextStep);
        Assert.False((await Plan(fixture)).Milestones.Single().ReadyForCheck);
        var before = await fixture.Db.LearningPathSessions.CountAsync();
        var branchId = Guid.Parse(branch.MissionId);
        var run = await fixture.Db.LearningPathSessionRuns.SingleAsync(r => r.SessionId == branchId);
        await fixture.Evaluator.EvaluateMissionRunAsync(fixture.Center, fixture.Student, run.SessionRunId);
        Assert.Equal(before, await fixture.Db.LearningPathSessions.CountAsync());
    }
}
