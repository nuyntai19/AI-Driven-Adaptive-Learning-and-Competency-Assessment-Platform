using System.Text.RegularExpressions;
using EduTwin.Contracts.Recommendations;
using EduTwin.DAL.CurriculumAndQuestions;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Recommendations;
using Microsoft.EntityFrameworkCore;

namespace EduTwin.BLL.Recommendations.Planning;

/// <summary>Subskill repair uses authored objectives and graded submissions, never an AI guess about a distractor.</summary>
public static class LearningPathRemediation
{
    public const uint MaxRounds = 6;
    public const int RequiredPassingSets = 2;
    public const decimal RepairPassRate = .7m;

    // Count different completed repair missions in this branch, not a streak or
    // repeated attempts at one mission. Use the same graded accuracy as evaluation.
    public static async Task<int> PassingSetsAsync(EduTwinDbContext db, LearningPathSessionRun run,
        ProposedMissionDto original, IEnumerable<ProposedMissionDto> missions, CancellationToken ct)
    {
        var root = original.RemediationRootMissionId ?? original.MissionId;
        var lineage = missions.Where(m => m.Purpose == "Practice" && m.RemediationRound > 0 &&
            m.SkillId == original.SkillId && (m.MissionId == root || m.RemediationRootMissionId == root))
            .Select(m => m.MissionId).ToHashSet();
        var items = await db.IssuedItems.AsNoTracking().Include(i => i.Attempt)
            .Include(i => i.ActivityRun).ThenInclude(a => a.SessionRun)
            .Where(i => i.CenterId == run.CenterId && i.ActivityRun.SessionRun.StudentId == run.StudentId &&
                i.ActivityRun.SessionRun.Session.LearningPathId == run.Session.LearningPathId &&
                (i.ActivityRun.SessionRun.Status == SessionRunStatus.Completed || i.ActivityRun.SessionRunId == run.SessionRunId) &&
                i.ActivityRun.ActivityType == "Practice" && i.SolutionExposedAt == null)
            .ToListAsync(ct);
        items = items.Where(i => lineage.Contains(i.ActivityRun.SessionRun.SessionId.ToString())).ToList();
        var ids = items.Where(i => i.AttemptId.HasValue).Select(i => i.AttemptId!.Value).ToList();
        var overrides = await db.ReasoningAnalyses.AsNoTracking()
            .Where(a => a.CenterId == run.CenterId && ids.Contains(a.AttemptId))
            .ToDictionaryAsync(a => a.AttemptId, ct);
        return items.GroupBy(i => i.ActivityRun.SessionRunId).Where(group => {
            var graded = group.Select(i => (Correct: LearningPracticeScoring.Correctness(i.Attempt, overrides.GetValueOrDefault(i.AttemptId ?? 0)),
                Hinted: i.ActivityRun.AssistanceRequestedCount > 0)).ToList();
            if (graded.Any(a => !a.Correct.HasValue)) return false;
            return LearningPathPacing.Accuracy(graded.Count, graded.Count(a => a.Correct == true),
                graded.Count(a => a.Correct == true && a.Hinted)) >= RepairPassRate;
        }).Select(group => group.First().ActivityRun.SessionRun.SessionId).Distinct().Count();
    }
    public const string MainBlocked = "Hãy hoàn thành nhánh ôn phần yếu của kỹ năng này trước khi luyện bộ tổng hợp tiếp theo.";

    // A completed repair run is not necessarily successful (scarce bank, more
    // rounds, or support required). Only the evaluator's RETURN releases it.
    public static HashSet<string> PendingSkills(IEnumerable<(PathDecision Decision, string Mission)> events,
        IReadOnlyDictionary<string, ProposedMissionDto> definitions)
    {
        var pending = new Dictionary<string, string>();
        foreach (var (decision, id) in events.OrderBy(e => e.Decision.DecisionId))
        {
            if (!definitions.TryGetValue(id, out var m) || decision.ReasonCodes.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
            var root = m.RemediationRootMissionId ?? id;
            foreach (var reason in decision.ReasonCodes.RootElement.EnumerateArray())
                switch (reason.GetString())
                {
                    case "RELATED_PRACTICE_DONE": case "FOCUS_REPAIR_RETURN": pending.Remove(root); break;
                    case "FOCUS_REPAIR_BRANCH": case "FOCUS_REPAIR_SUPPORT": case "FOCUS_REPAIR_NEEDS_QUESTIONS":
                        pending[root] = m.SkillId; break;
                }
        }
        return pending.Values.ToHashSet();
    }
    public static bool MainPractice(ProposedMissionDto m) => m.Purpose == "Practice" && m.RemediationRound == 0;
    public static bool BlockWhilePending(ProposedMissionDto m) =>
        MainPractice(m) && !(m.IsRepair && m.AssessedSkillIds.Count > 0) ||
        m.Purpose == "IndependentCheck" && !m.IsProbe && !m.IsMilestoneExam && !m.IsExternalPrerequisiteAssessment;
    public static string? CheckBlockReason(PathProposalDto plan, ProposedMissionDto check)
    {
        // Placement/diagnostic and scheduled exams retain their separate policies.
        if (plan.IsPlacement || check.Purpose != "IndependentCheck" || check.IsProbe || check.IsMilestoneExam || check.IsExternalPrerequisiteAssessment) return null;
        var milestone = plan.Milestones.FirstOrDefault(m => m.Missions.Any(mission => mission.MissionId == check.MissionId));
        if (milestone == null || milestone.ReadyForCheck || !milestone.Missions.Any(mission => mission.SkillId == check.SkillId &&
            mission.Purpose == "Practice" && mission.RemediationRound > 0)) return null;
        return "Nhánh ôn phần yếu và phần luyện tổng hợp chưa hoàn tất. Hoàn thành các vòng ôn rồi đạt các bộ luyện tổng hợp trước khi tự kiểm tra; thiếu câu phần yếu thì cần giáo viên bổ sung, không tự coi là đã vững.";
    }

    public static string ProgressStatus(string? decisionCode, bool missingQuestions) => decisionCode switch {
        "FOCUS_REPAIR_RETURN" => "ReturnedToMain",
        "FOCUS_REPAIR_NEEDS_QUESTIONS" => "NeedsQuestions",
        "FOCUS_REPAIR_SUPPORT" => missingQuestions ? "NeedsQuestions" : "NeedsSupport",
        "FOCUS_REPAIR_BRANCH" => "NeedsPractice",
        _ => "NotConfirmed"
    };
    // Stored set numbers remain the total practice count for limits/history.
    // Display numbers count only the main route; repair rounds have their own labels.
    public static Dictionary<string, uint> MainSetNumbers(IEnumerable<ProposedMissionDto> missions) => missions
        .Where(mission => mission.Purpose == "Practice" && mission.RemediationRound == 0)
        .GroupBy(mission => mission.SkillId)
        .SelectMany(group => group.Select((mission, index) => (mission.MissionId, Number: (uint)index + 1)))
        .ToDictionary(item => item.MissionId, item => item.Number);

    public static string DisplayTitle(ProposedMissionDto mission, IReadOnlyDictionary<string, uint> mainNumbers)
    {
        if (mission.RemediationRound > 0 && mission.RemediationFocuses.Count > 0)
            return mission.Purpose == "Practice"
                ? $"Rèn lại bằng bài tập: {string.Join(" + ", mission.RemediationFocuses)} · vòng {mission.RemediationRound}"
                : mission.Purpose == "Study" ? $"Ôn kiến thức: {string.Join(" + ", mission.RemediationFocuses)}" : mission.Title;
        return mission.Purpose == "Practice" && mainNumbers.TryGetValue(mission.MissionId, out var number)
            ? Regex.Replace(mission.Title, @"· bộ \d+$", $"· bộ {number}") : mission.Title;
    }

    public static string? OriginLabel(ProposedMissionDto mission, IReadOnlyDictionary<string, ProposedMissionDto> definitions,
        IReadOnlyDictionary<string, uint> mainNumbers)
    {
        if (mission.RemediationSourceMissionId == null || !definitions.TryGetValue(mission.RemediationSourceMissionId, out var source)) return null;
        return source.RemediationRound > 0 ? $"Tiếp nối bài tập phần yếu vòng {source.RemediationRound}"
            : mainNumbers.TryGetValue(source.MissionId, out var number) ? $"Nhánh bổ trợ sau bộ luyện chính {number}"
            : $"Nhánh bổ trợ sau: {source.Title}";
    }

    /// <summary>Keep at least 80% focused practice even when the bank or daily budget is small.</summary>
    public static (int Target, int Contrast) Composition(int targetAvailable, int contrastAvailable, int requested)
    {
        requested = Math.Max(0, requested);
        if (targetAvailable <= 0 || requested == 0) return (0, 0);
        var contrast = Math.Min(contrastAvailable, requested / 5);
        var target = Math.Min(targetAvailable, requested - contrast);
        contrast = Math.Min(contrast, target / 4);
        return (target, contrast);
    }
    private static readonly (string English, string Vietnamese)[] Tenses = [
        ("present perfect continuous", "Hiện tại hoàn thành tiếp diễn"), ("past perfect continuous", "Quá khứ hoàn thành tiếp diễn"),
        ("future perfect continuous", "Tương lai hoàn thành tiếp diễn"), ("present continuous", "Hiện tại tiếp diễn"),
        ("past continuous", "Quá khứ tiếp diễn"), ("future continuous", "Tương lai tiếp diễn"),
        ("present perfect", "Hiện tại hoàn thành"), ("past perfect", "Quá khứ hoàn thành"), ("future perfect", "Tương lai hoàn thành"),
        ("present simple", "Hiện tại đơn"), ("past simple", "Quá khứ đơn"), ("future simple", "Tương lai đơn")
    ];

    public static List<string> Focuses(Question question)
    {
        var authored = question.GradingCriteria.LearningFocuses ?? [];
        if (authored.Count > 0) return authored.Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // Compatibility for existing English banks: only known tense names in the
        // authored learning objective. Never scan options, mistakes, or reference answers.
        var objective = question.ExpectedReasoning ?? "";
        var result = new List<string>();
        // Legacy banks: only an explicit integral application in the authored
        // learning objective. "Diện tích" alone could be elementary geometry.
        if (MathIntegralGeometry.IsMatch(objective)) result.Add(IntegralGeometry);
        foreach (var (english, vietnamese) in Tenses)
        {
            if (!Regex.IsMatch(objective, $@"\b{Regex.Escape(english)}\b", RegexOptions.IgnoreCase)) continue;
            result.Add(vietnamese);
            objective = Regex.Replace(objective, $@"\b{Regex.Escape(english)}\b", "", RegexOptions.IgnoreCase);
        }
        // Legacy Math banks have no tense names to match, so without a Math
        // catalog they never yielded a focus and repair fell back to another
        // main set. Match only standard sub-part names stated in the authored
        // objective (most specific first, one Math focus per question); never
        // scan options, mistakes, or reference answers.
        if (result.Count == 0)
            foreach (var (label, pattern) in MathParts)
                if (pattern.IsMatch(objective)) { result.Add(label); break; }
        return result;
    }

    private static string Normalize(string label)
    {
        var value = Regex.Replace(label.Trim(), @"\s+", " ");
        if (MathIntegralGeometry.Match(value) is { Success: true } match && match.Length == value.Length)
            return IntegralGeometry;
        foreach (var (canonical, pattern) in MathParts)
            if (pattern.Match(value) is { Success: true } full && full.Length == value.Length)
                return canonical;
        return Tenses.FirstOrDefault(tense => string.Equals(tense.English, value, StringComparison.OrdinalIgnoreCase)
            || string.Equals(tense.Vietnamese, value, StringComparison.OrdinalIgnoreCase)).Vietnamese ?? value;
    }

    private const string IntegralGeometry = "Ứng dụng hình học của tích phân";
    private static readonly Regex MathIntegralGeometry = new(
        @"\b(?:ứng dụng (?:hình học của tích phân|tích phân (?:trong|vào) hình học)|tích phân hình học|(?:dùng|sử dụng|ứng dụng) tích phân (?:để )?tính (?:diện tích|thể tích)|tính (?:diện tích|thể tích)[^.;\n]{0,60}? bằng tích phân)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Standard Math sub-parts, most specific first. Patterns use the wording
    // teachers and the seeded banks state in ExpectedReasoning.
    private static readonly (string Label, Regex Pattern)[] MathParts = [
        ("Nguyên hàm, tích phân từng phần", new(@"từng phần", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Nguyên hàm, tích phân bằng đổi biến số", new(@"đổi biến", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tính tích phân bằng công thức Newton-Leibniz", new(@"Newton-Leibniz", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Nguyên hàm lượng giác", new(@"nguyên hàm[^.;\n]{0,40}?lượng giác", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Nguyên hàm cơ bản", new(@"bảng nguyên hàm cơ bản|nguyên hàm cơ bản", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Điều kiện xác định của hàm số logarit", new(@"điều kiện[^.;\n]{0,40}?logarit|dưới dấu logarit phải dương", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Phương trình logarit", new(@"phương trình log|tổng hai logarit", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Bất phương trình mũ và logarit", new(@"nghịch biến \(đổi chiều\)|đổi chiều bất phương trình|giải bất phương trình mũ|bất phương trình logarit", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Phương trình mũ", new(@"cùng cơ số|cân bằng số mũ|đưa[^.;\n]{0,30}?về cùng cơ số", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tính giá trị biểu thức logarit", new(@"log_a\(a\^n\)|thành lũy thừa của cơ số|tính chất[^.;\n]{0,20}?logarit", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tính giá trị của hàm số tại một điểm", new(@"thay thế giá trị của biến|vào biểu thức hàm số|tính giá trị của hàm số", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tập xác định của hàm số", new(@"tập xác định|phân thức xác định|mẫu số (phải )?khác 0", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tọa độ trung điểm của đoạn thẳng", new(@"trung điểm", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tích vô hướng của hai vectơ", new(@"tích vô hướng", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Góc giữa hai vectơ", new(@"góc giữa hai vectơ|cos[^.;\n]{0,20}?góc|cos\s*[A-Z]{3}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Khoảng cách giữa hai điểm", new(@"công thức khoảng cách|khoảng cách giữa", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tìm tọa độ điểm bằng tính chất hình bình hành", new(@"hình bình hành", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Tọa độ của vectơ", new(@"tọa độ[^.;\n]{0,20}?vectơ|vectơ [A-Z]{2} =", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Đỉnh của parabol", new(@"đỉnh", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Biệt thức và số nghiệm của phương trình bậc hai", new(@"biệt thức|nghiệm kép|Δ|delta", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Bất phương trình bậc hai", new(@"bất phương trình bậc|tam thức", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Giải phương trình bậc hai", new(@"phương trình bậc (hai|2)|phương trình hoành độ giao điểm|phân tích \(x|=\s*0 nên x\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Đạo hàm và chiều biến thiên của hàm số", new(@"chiều biến thiên|đạo hàm để xét", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
    ];

    public sealed record Observation(ulong QuestionId, List<string> Focuses, bool Correct, bool Hinted);
    public static List<string> WeakFocuses(IEnumerable<Observation> observations) => observations
        .SelectMany(answer => answer.Focuses.Select(focus => (Focus: focus, Answer: answer)))
        .GroupBy(x => x.Focus, StringComparer.OrdinalIgnoreCase)
        .Where(group => group.Any(x => !x.Answer.Correct) &&
            group.Average(x => x.Answer.Correct ? x.Answer.Hinted ? .5m : 1m : 0m) < LearningPathPacing.PassRate)
        .OrderByDescending(group => group.Count(x => !x.Answer.Correct)).ThenBy(group => group.Key)
        .Select(group => group.Key).Take(2).ToList();

    public static bool Secure(IReadOnlyList<string> focuses, IEnumerable<Observation> observations, int minimumDistinct = 3, int? window = 5)
    {
        var answers = observations.ToList();
        return focuses.Count > 0 && focuses.All(focus => {
            var relevant = answers.Where(answer => answer.Focuses.Contains(focus, StringComparer.OrdinalIgnoreCase))
                .DistinctBy(answer => answer.QuestionId).Take(window ?? int.MaxValue).ToList();
            return relevant.Count >= minimumDistinct && relevant.Average(answer => answer.Correct ? answer.Hinted ? .5m : 1m : 0m) >= LearningPathPacing.PassRate;
        });
    }

    public static async Task<(List<Observation> Current, List<Observation> History)> ObserveAsync(EduTwinDbContext db,
        LearningPathSessionRun run, ProposedMissionDto original, List<ProposedMissionDto> missions, CancellationToken ct)
    {
        var root = original.RemediationRootMissionId ?? original.MissionId;
        var lineage = missions.Where(mission => mission.MissionId == root || mission.RemediationRootMissionId == root)
            .Select(mission => mission.MissionId).ToHashSet();
        var items = await db.IssuedItems.AsNoTracking().Include(item => item.Attempt).ThenInclude(attempt => attempt!.Question)
            .Include(item => item.ActivityRun).ThenInclude(activity => activity.SessionRun)
            .Where(item => item.CenterId == run.CenterId && item.Attempt != null && !item.Attempt.Skipped &&
                item.SolutionExposedAt == null && item.ActivityRun.SessionRun.StudentId == run.StudentId &&
                item.ActivityRun.SessionRun.Session.LearningPathId == run.Session.LearningPathId &&
                item.ActivityRun.SessionRun.Session.TopicNodeId == run.Session.TopicNodeId).ToListAsync(ct);
        items = items.Where(item => lineage.Contains(item.ActivityRun.SessionRun.SessionId.ToString())).ToList();
        var attemptIds = items.Select(item => item.AttemptId!.Value).ToList();
        var analyses = await db.ReasoningAnalyses.AsNoTracking().Where(analysis => analysis.CenterId == run.CenterId && attemptIds.Contains(analysis.AttemptId))
            .ToDictionaryAsync(analysis => analysis.AttemptId, ct);
        Observation? Read(IssuedItem item)
        {
            // Use the same correctness policy as the set's percentage: an explicit
            // non-answer still identifies a part needing practice when the math parser
            // returned null. Truly unresolved substantive answers remain unknown.
            var correct = LearningPracticeScoring.Correctness(item.Attempt, analyses.GetValueOrDefault(item.AttemptId!.Value));
            // IsPostFeedback also marks ALL guided practice in the evidence pipeline;
            // it is not an indication that this student opened a hint. Match practice accuracy.
            return correct.HasValue ? new(item.QuestionId!.Value, Focuses(item.Attempt!.Question), correct.Value,
                item.ActivityRun.AssistanceRequestedCount > 0) : null;
        }
        List<Observation> Latest(IEnumerable<IssuedItem> source) => source.OrderByDescending(item => item.Attempt!.CreatedAt)
            .ThenByDescending(item => item.AttemptId).DistinctBy(item => item.QuestionId).Select(Read).OfType<Observation>().ToList();
        return (Latest(items.Where(item => item.ActivityRun.SessionRunId == run.SessionRunId)), Latest(items));
    }

    /// <summary>About 80% target items, balanced across focuses; keep one contrast item when possible. Input is already scope/reservation/cooldown filtered.</summary>
    public static List<Question> Select(List<Question> pool, IReadOnlyList<string> focuses, HashSet<ulong> used,
        HashSet<ulong> wrong, byte? difficulty, int size, Random? random = null)
    {
        random ??= Random.Shared;
        var labels = pool.ToDictionary(question => question.QuestionId, Focuses);
        var ordered = pool.OrderBy(question => used.Contains(question.QuestionId) ? wrong.Contains(question.QuestionId) ? 1 : 2 : 0)
            .ThenBy(question => difficulty.HasValue ? Math.Abs(question.Difficulty - difficulty.Value) : question.Difficulty)
            .ThenBy(_ => random.Next()).ToList();
        bool Target(Question question) => labels[question.QuestionId].Any(label => focuses.Contains(label, StringComparer.OrdinalIgnoreCase));
        var focused = ordered.Where(Target).ToList();
        var others = ordered.Where(question => !Target(question)).ToList();
        var composition = Composition(focused.Count, others.Count, size);
        var targetCount = composition.Target;
        var picked = new List<Question>();
        while (picked.Count < targetCount)
        {
            var before = picked.Count;
            foreach (var focus in focuses)
            {
                var question = focused.FirstOrDefault(candidate => !picked.Contains(candidate) && labels[candidate.QuestionId].Contains(focus, StringComparer.OrdinalIgnoreCase));
                if (question != null) picked.Add(question);
                if (picked.Count == targetCount) break;
            }
            if (before == picked.Count) break;
        }
        picked.AddRange(others.Take(composition.Contrast));
        return picked.OrderBy(question => question.Difficulty).ThenBy(_ => random.Next()).ToList();
    }
}
