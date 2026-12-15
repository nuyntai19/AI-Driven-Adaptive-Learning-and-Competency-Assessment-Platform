<div align="center">

# EduTwin

**Adaptive practice and competency tracking for high school learning centers**

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)
![React 19](https://img.shields.io/badge/React-19-087EA4?style=flat-square)
![TypeScript](https://img.shields.io/badge/TypeScript-3178C6?style=flat-square)
![MySQL 8](https://img.shields.io/badge/MySQL-8-00618A?style=flat-square)
![Docker Compose](https://img.shields.io/badge/Docker-Compose-1D63ED?style=flat-square)

[Product tour](#product-tour) · [Adaptive engine](#adaptive-engine) · [Architecture](#architecture) · [Run locally](#run-locally) · [Code guide](#explore-the-code) · [Tiếng Việt](./README.vi.md)

</div>

EduTwin helps students decide **what to study next**. It connects teacher-assigned work, independent practice and a topic-level learning profile in one workspace for Vietnamese high school students.

[![Student dashboard showing the full navigation, a calculus assignment, today's plan, topic priorities and a score goal](./screenshots/student-dashboard.png)](./screenshots/student-dashboard.png)

*Student dashboard · Grade 12 mathematics · Sample data · Click any screenshot for the full-resolution PNG.*

## Product tour

### From a dashboard to a study plan

In the example above, Minh Anh has finished **3 of 10 questions** in a calculus assignment. She can resume it, open her learning path, or spend ten minutes on integration, her lowest-rated topic. The dashboard keeps the predicted score **7.2/10** separate from her goal of **8.5/10** and her estimated mastery of integration **43%**.

### A personalized learning path

[![Student learning path with a five-question diagnostic on differentiation rules, a locked applications stage and a practice exam](./screenshots/student-learning-path.png)](./screenshots/student-learning-path.png)

*Learning path · Grade 12 mathematics · Sample data.*

Minh Anh can start a **five-question check on differentiation rules** before moving on to applications of derivatives. The left panel shows which stages are available. The right panel explains the current task, estimates how long it will take and lets her see why it was recommended.

### From handwritten work to a submitted answer

Students can type with **MathLive**, write on an A4 scratchpad, or upload a photo. Gemini can transcribe handwriting into editable steps. Students check the transcription before submitting, and **KaTeX** renders formulas alongside prose.

| Assignment format | What the student submits |
| --- | --- |
| Multiple choice | A selected option and a separate explanation. Scanning a solution does not change the selected option. |
| Short answer | An editable answer. The student can use a line from the scan or enter a different result. |
| Essay | The full written solution, so the teacher can review the reasoning across steps. |

### From past attempts to targeted review

[![Learning notebook showing a 30-day review, accuracy, pending results and topics to revisit](./screenshots/student-notebook.png)](./screenshots/student-notebook.png)

*Learning notebook · Sample data from a 30-day review window.*

The notebook distinguishes **34 attempts** from **24 distinct questions with results**. Of those 24, six need review. That leaves 18 correct, or **75%**. The two pending attempts are shown separately rather than counted as wrong.

## Adaptive engine

Two students get the same answer right. One solves a new problem independently; the other needs two hints. **Should their progress look the same?**

EduTwin records both answers as correct, but gives the independent solution more weight when estimating topic mastery. Students see what to practice next, and teachers can review the work behind each result.

For a new difficulty-3 question, the current practice rules produce the following changes before applying the mastery bounds:

| Evidence | Answer result | Change in estimated mastery |
| --- | --- | ---: |
| Solved independently | Correct | +6 |
| Solved with one hint | Correct | +2.5 |
| Solved with two or more hints | Correct | +1 |
| Incorrect answer | Incorrect | −2 |

These are **design parameters**, not exam points or measured probabilities. A repeat success on an already solved question adds at most one point. The [review scheduler](./src/EduTwin.BLL/AdaptivePractice/SpacedReviewPolicy.cs) uses intervals of 1, 3, 7 or 14 days and prioritizes topics by elapsed time relative to their interval.

## How it works

| Stage | What happens |
| --- | --- |
| **Practice** | Students work on weak topics, follow a learning path, choose a topic or revisit earlier material. They can type formulas, draw on a scratchpad or transcribe a photo. |
| **Grade** | For adaptive practice, the server checks the answer and records the result. A separate Gemini request reviews the student's reasoning. Students can move on without waiting for AI. |
| **Update** | The learning profile tracks evidence by topic. Difficulty, hints and previous correct attempts affect how much a new answer changes estimated mastery. |
| **Revisit** | A spaced review policy schedules weaker topics sooner. During practice, consecutive mistakes can trigger a prerequisite check. |

## Four workspaces

- **Students** complete assignments, practice math and English, and track topic-level progress.
- **Teachers** build question banks, assign work, review AI suggestions and finalize assignment grades.
- **Center managers** import rosters from Excel, manage classes and roles, and review activity logs and reports.
- **Platform administrators** manage centers and monitor AI usage and processing queues.

## Architecture

```mermaid
flowchart TD
    UI["React + TypeScript"] --> API["ASP.NET Core Web API"]
    API --> Rules["Practice, assignments and permissions"]
    Rules --> DAL["Entity Framework Core"]
    DAL --> DB[("MySQL")]
    API --> AI["Transcription and reasoning review"]
    AI --> Gemini["Google Gemini"]
```

**Why separate grading from AI feedback?** In adaptive practice the server saves the attempt and returns correctness first. The client then requests a comment for that specific session item. If the provider is busy, the student can continue. The review endpoint reads the saved work and returns text; it does not write a new grade.

**How are classes kept separate?** The backend scopes tenant records to a learning center. Within that center, users receive roles and roles receive permissions. The API checks active grants before allowing protected operations. For instance, creating a student account and enrolling that student in a class are separate permissions.

**What happens when a student submits twice?** The practice engine checks the client submission ID. If two requests race, the database uniqueness constraint lets the engine retrieve the original result rather than record a second attempt.

## Run locally

Install Git and Docker with Compose, then clone the project:

```bash
git clone https://github.com/nuyntai19/AI-Driven-Adaptive-Learning-and-Competency-Assessment-Platform.git edutwin
cd edutwin
```

**Windows:** Start Docker Desktop and run [start.bat](./start.bat) from the project folder.

**Manual setup:** Copy [.env.example](./.env.example) to `.env`, replace the database, JWT and bootstrap placeholders with local values, and enable demo seeding if needed. Configure Gemini for handwriting transcription and AI feedback. Keep `.env` out of version control.

```bash
docker compose up -d --build
docker compose ps
```

Open [localhost:3000](http://localhost:3000) and check [API and database readiness](http://localhost:3000/api/v1/health/ready).

**Try the student workflow:** With demo data enabled, select center `EDUTWIN_A` and sign in as `student01` using the initial password configured via `Seed__CenterManagerPassword`. Open **Luyện tập → Tự chọn chủ đề**, submit a solution with reasoning, then compare the immediate answer check with the AI comment. Changing the seed password does not reset existing accounts.

### Demo walkthrough

Use the following workspaces with the seeded **EDUTWIN_A** center. The labels match the Vietnamese interface.

| Account | Open | What to inspect |
| --- | --- | --- |
| `student01` | Tổng quan → Luyện tập | Choose a topic, use a hint and compare the result with the session summary. |
| `student01` | Sổ tay → Câu cần xem lại | Revisit questions from earlier work. |
| `teacher.math` | Ngân hàng câu hỏi → Danh sách bài tập | Filter by topic and question type, then preview an assignment. |
| `manager` | Thống kê & Báo cáo | Compare classes and inspect student-level results under the same filters. |

## Explore the code

| Engineering decision | Implementation |
| --- | --- |
| Keep grading independent of AI availability | [Practice engine](./src/EduTwin.BLL/AdaptivePractice/AdaptivePracticeEngine.cs) · [Review endpoint](./src/EduTwin.API/Controllers/AdaptivePracticeController.cs) · [Session UI](./web/edutwin-web/src/pages/AdaptivePracticeSessionPage.tsx) |
| Choose the next topic using mastery and elapsed time | [Spaced review policy](./src/EduTwin.BLL/AdaptivePractice/SpacedReviewPolicy.cs) |
| Enforce role permissions within each center | [Permission evaluator](./src/EduTwin.BLL/IdentityAndTenancy/PermissionEvaluator.cs) · [EF Core tenant filters](./src/EduTwin.DAL/Persistence/EduTwinDbContext.cs) |
| Turn handwritten work into editable text and render formulas | [Gemini transcription](./src/EduTwin.API/AssessmentAndReasoning/AI/HandwritingTranscriptionService.cs) · [KaTeX renderer](./web/edutwin-web/src/components/math/RichMathText.tsx) |

### Development checks

Use .NET SDK 10 and Node.js 22 for local builds and tests.

```bash
dotnet test EduTwin.sln --filter FullyQualifiedName~AdaptivePractice
cd web/edutwin-web
npm ci
npm run build
node --test tests/finalAnswer.test.ts tests/submittedMathReview.test.ts
```

---

EduTwin is a team project. [Project history and contributions](./PROJECT_TRACKING.md) · [Original course documentation](./README.vi.md)
