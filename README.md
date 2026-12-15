<div align="center">

# EduTwin

**Adaptive practice and competency tracking for high school learning centers**

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)
![React 19](https://img.shields.io/badge/React-19-087EA4?style=flat-square)
![TypeScript](https://img.shields.io/badge/TypeScript-3178C6?style=flat-square)
![MySQL 8](https://img.shields.io/badge/MySQL-8-00618A?style=flat-square)
![Docker Compose](https://img.shields.io/badge/Docker-Compose-1D63ED?style=flat-square)

[How it works](#how-it-works) · [Run locally](#run-locally) · [Explore the code](#explore-the-code) · [Tài liệu tiếng Việt](./README.vi.md)

</div>

Two students get the same answer right. One solves a new problem independently; the other needs two hints. **Should their progress look the same?**

EduTwin records both answers as correct, but gives the independent solution more weight when estimating topic mastery. Students see what to practice next, and teachers can review the work behind each result.

<p align="center">
  <img src="./screenshots/mastery-trend-multiple.jpg" width="620" alt="EduTwin student dashboard showing three color-coded topic mastery trends across practice attempts" />
  <br />
  <em>Student dashboard in Vietnamese · Each line tracks a different topic across attempts.</em>
</p>

## How it works

| Stage | What happens |
| --- | --- |
| **Practice** | Students work on weak topics, follow a learning path, choose a topic or revisit earlier material. They can type formulas, draw on a scratchpad or transcribe a photo. |
| **Grade** | For adaptive practice, the server checks the answer and records the result. A separate Gemini request reviews the student's reasoning. Students can move on without waiting for AI. |
| **Update** | The learning profile tracks evidence by topic. Difficulty, hints and previous correct attempts affect how much a new answer changes estimated mastery. |
| **Revisit** | A spaced review policy schedules weaker topics sooner. During practice, consecutive mistakes can trigger a prerequisite check. |

### Four workspaces

- **Students** complete assignments, practice math and English, and track topic-level progress.
- **Teachers** build question banks, assign work, review AI suggestions and finalize assignment grades.
- **Center managers** import rosters from Excel, manage classes and roles, and review activity logs and reports.
- **Platform administrators** manage centers and monitor AI usage and processing queues.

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
