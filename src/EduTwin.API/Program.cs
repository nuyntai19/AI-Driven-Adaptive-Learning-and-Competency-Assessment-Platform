using System;
using System.Linq;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using EduTwin.API.Health;
using EduTwin.BLL.Seeding;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.BLL.Organization;
using EduTwin.BLL.DigitalTwin;
using EduTwin.BLL.KnowledgeGraph;
using EduTwin.BLL.CurriculumAndQuestions;
using EduTwin.BLL.Assignments;
using EduTwin.BLL.AssessmentAndReasoning;
using EduTwin.BLL.Recommendations;
using EduTwin.BLL.AdaptivePractice;
using EduTwin.BLL.Dashboards;
using EduTwin.Contracts.IdentityAndTenancy;
using EduTwin.API.AssessmentAndReasoning.Background;
using EduTwin.API.AssessmentAndReasoning.AI;
using EduTwin.API.AssessmentAndReasoning.Attachments;
using EduTwin.API.Security;
using EduTwin.DAL.Seeding;
using EduTwin.BLL.Platform;
using EduTwin.BLL.Notifications;
using EduTwin.API.Notifications;

var repairMathGrading = args.Contains("--repair-math-grading", StringComparer.Ordinal);
var initStaging = args.Contains("--init-staging", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--repair-math-grading" && arg != "--init-staging").ToArray());

// --- Service Registration ---
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: false));
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = new System.Collections.Generic.Dictionary<string, string[]>();
            foreach (var entry in context.ModelState)
            {
                if (entry.Value.Errors.Count > 0)
                {
                    var key = entry.Key;
                    if (key.Length > 0 && char.IsUpper(key[0]))
                    {
                        key = char.ToLowerInvariant(key[0]) + key.Substring(1);
                    }
                    // Strip "$." prefix from JSON deserialization keys
                    if (key.StartsWith("$."))
                    {
                        key = key.Substring(2);
                        if (key.Length > 0 && char.IsUpper(key[0]))
                        {
                            key = char.ToLowerInvariant(key[0]) + key.Substring(1);
                        }
                    }
                    errors[key] = entry.Value.Errors
                        .Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? "Giá trị không hợp lệ." : e.ErrorMessage)
                        .ToArray();
                }
            }

            var problemDetails = new ProblemDetails
            {
                Type = "https://edutwin.local/problems/validation",
                Title = "Dữ liệu không hợp lệ",
                Status = Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest,
                Detail = "Một hoặc nhiều trường không hợp lệ.",
                Instance = context.HttpContext.Request.Path
            };
            problemDetails.Extensions.Add("traceId", context.HttpContext.TraceIdentifier);
            problemDetails.Extensions.Add("errorCode", "VALIDATION_FAILED");
            problemDetails.Extensions.Add("errors", errors);

            return new BadRequestObjectResult(problemDetails);
        };
    });

// Bind JwtOptions and check configuration validity early
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>();
if (jwtOptions == null)
{
    throw new InvalidOperationException("JWT configuration section is missing.");
}
jwtOptions.Validate();

builder.Services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization(options =>
{
    // Account type remains a domain boundary for student submissions. Effective
    // authorization is additionally enforced by learning.attempts.submit.
    options.AddPolicy(
        AuthorizationPolicies.StudentOnly,
        policy => policy.RequireClaim("role", nameof(UserRole.Student)));

    foreach (var permission in AuthorizationPermissionCatalog.CreatePermissions())
    {
        options.AddPolicy(
            permission.PermissionCode,
            policy => policy.AddRequirements(
                new PermissionRequirement(permission.PermissionCode)));
    }

    foreach (var compositePolicy in CompositePermissionPolicies.GetAnyPermissionPolicies())
    {
        options.AddPolicy(
            compositePolicy.Key,
            policy => policy.AddRequirements(
                new AnyPermissionRequirement(compositePolicy.Value)));
    }
});
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddScoped<IAuthorizationHandler, AnyPermissionAuthorizationHandler>();
builder.Services.AddSingleton<
    IAuthorizationMiddlewareResultHandler,
    ApiAuthorizationMiddlewareResultHandler>();
builder.Services.AddHealthChecks()
    .Add(new Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckRegistration(
        "mysql",
        sp => new TcpHealthCheck(
            builder.Configuration["HealthChecks:MySqlHost"] ?? "localhost",
            int.Parse(builder.Configuration["HealthChecks:MySqlPort"] ?? "3306")
        ),
        failureStatus: null,
        tags: null
    ));

builder.Services.AddEduTwinBll(builder.Configuration);
builder.Services.AddIdentityAndTenancy();
builder.Services.AddOrganization();
builder.Services.AddDigitalTwin();
builder.Services.AddKnowledgeGraph();
builder.Services.AddCurriculumAndQuestions();
builder.Services.AddAssignments();
builder.Services.AddAssessmentAndReasoning();
builder.Services.AddRecommendations();
builder.Services.AddAdaptivePractice();
builder.Services.AddDashboards();
builder.Services.AddPlatform(builder.Configuration);
builder.Services.AddSingleton<EduTwin.BLL.Platform.Operations.IOperationalHostProbe, EduTwin.API.PlatformOperations.OperationalHostProbe>();
builder.Services.AddHostedService<EduTwin.API.PlatformOperations.OperationsBackgroundService>();
builder.Services.AddNotifications();
builder.Services.AddSingleton<INotificationPreviewProtector, NotificationPreviewProtector>();
builder.Services.AddSingleton<IPasswordRecoveryTokenProtector, DataProtectionPasswordRecoveryTokenProtector>();
builder.Services.AddSingleton(sp => SmtpEmailOptions.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.Configure<NotificationWorkerOptions>(builder.Configuration.GetSection("Notifications:Worker"));
builder.Services.AddHostedService<NotificationBackgroundService>();
builder.Services.AddGeminiAI(builder.Configuration);
builder.Services.AddAttemptAttachmentStorage(builder.Configuration);

// We also need TimeProvider
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddAIAnalysisJobBackgroundWorker(options =>
{
    var grading = builder.Configuration.GetSection("AIGrading").Get<AIGradingOptions>() ?? new();
    // Feed two full microbatches rather than a 3+1 wave. This is job preparation
    // concurrency, not provider concurrency (quota admission remains authoritative).
    options.MaxConcurrentJobs = grading.RecommendedJobConcurrency;
    options.PerCenterBatchSize = grading.RecommendedPerCenterJobs;
    builder.Configuration.GetSection("AIAnalysisWorker").Bind(options);
});

// --- Rate Limiting (Single-Instance Ingress Defense) ---
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("PlatformSecurityPolicy", httpContext =>
    {
        var userId = httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                     ?? httpContext.User.FindFirst("sub")?.Value;

        var endpoint = httpContext.GetEndpoint() as RouteEndpoint;
        var routePattern = endpoint?.RoutePattern.RawText ?? httpContext.Request.Path.Value ?? string.Empty;
        var httpMethod = httpContext.Request.Method;

        var partitionKey = !string.IsNullOrEmpty(userId)
            ? $"user_{userId}_{httpMethod}_{routePattern}"
            : $"ip_{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}_{httpMethod}_{routePattern}";

        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
});

var app = builder.Build();

// --- Initialization ---
var seedDecision = StagingSeedPolicy.Evaluate(app.Configuration, app.Environment.EnvironmentName, initStaging);

await app.Services.ApplyMigrationsAndSeedAsync(
    app.Configuration,
    seedDecision.IsDevelopment,
    seedDecision.IsStagingSeedAllowed,
    seedDecision.ShouldSeed);

if (initStaging)
{
    Console.WriteLine("Staging database initialization and seeding completed successfully.");
    return;
}

// Explicit local maintenance command, never an HTTP endpoint or background job.
// Run only after a database backup; evidence/history are appended, never deleted.
if (repairMathGrading)
{
    var center = app.Configuration.GetValue<Guid>("RepairMathGrading:CenterId");
    var question = app.Configuration.GetValue<ulong>("RepairMathGrading:QuestionId");
    if (center == Guid.Empty || question == 0) throw new InvalidOperationException("An explicit center and question are required for math regrading.");
    using var scope = app.Services.CreateScope();
    using var tenant = scope.ServiceProvider.GetRequiredService<IBackgroundTenantScopeFactory>().BeginScope(center);
    var database = scope.ServiceProvider.GetRequiredService<EduTwin.DAL.Persistence.EduTwinDbContext>();
    var changed = await new EduTwin.BLL.AssessmentAndReasoning.PreliminaryGrading.MathGradingRepair(database).RepairAsync(center, question, CancellationToken.None);
    Console.WriteLine($"Math grading repair completed: {changed} attempts corrected; original evidence retained.");
    return;
}

// --- Middleware Pipeline ---
app.UseAuthentication();
app.UseMiddleware<EduTwin.API.Middleware.TenantContextMiddleware>();
app.UseMiddleware<EduTwin.API.Middleware.AuthorizationVersionMiddleware>();
app.Use(async (context, next) =>
{
    var tenant = context.RequestServices.GetRequiredService<EduTwin.BLL.IdentityAndTenancy.ITenantContext>();
    using var usageCenter = EduTwin.BLL.Platform.Operations.AiUsageCenter.Begin(tenant.IsResolved ? tenant.CenterId : null);
    await next(context);
});
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

app.Run();
