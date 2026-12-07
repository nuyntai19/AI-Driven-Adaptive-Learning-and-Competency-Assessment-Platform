using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Xunit;
using EduTwin.DAL.Persistence;
using EduTwin.DAL.Persistence.Models;
using EduTwin.DAL.Persistence.Tenancy;
using EduTwin.BLL.IdentityAndTenancy;
using EduTwin.DAL.Organization;
using EduTwin.BLL.Seeding;

namespace EduTwin.BLL.Tests.IdentityAndTenancy;

public class GlobalQueryFilterTests
{
    private EduTwinDbContext CreateContext(ITenantIdAccessor? accessor = null)
    {
        var options = new DbContextOptionsBuilder<EduTwinDbContext>()
            .UseMySQL("Server=dummy")
            .Options;

        return accessor == null ? new EduTwinDbContext(options) : new EduTwinDbContext(options, accessor);
    }

#pragma warning disable CS0618

    [Fact]
    public void EveryTenantOwnedEntity_HasQueryFilter()
    {
        using var context = CreateContext();
        var entityTypes = context.Model.GetEntityTypes().Where(e => typeof(ITenantOwnedEntity).IsAssignableFrom(e.ClrType)).ToList();

        Assert.Equal(66, entityTypes.Count); // 61 + 3 Adaptive Practice entities + TeacherStudentNote + StudentQuestionBookmark

        foreach (var entityType in entityTypes)
        {
            Assert.NotNull(entityType.GetQueryFilter());
        }
    }

    [Fact]
    public void EveryMutableTenantAggregate_FilterIncludesCenterAndSoftDelete()
    {
        using var context = CreateContext();
        var entityTypes = context.Model.GetEntityTypes().Where(e => typeof(IMutableTenantAggregate).IsAssignableFrom(e.ClrType)).ToList();

        Assert.Equal(32, entityTypes.Count); // 29 + Adaptive Practice session/summary + TeacherStudentNote

        foreach (var entityType in entityTypes)
        {
            var filter = entityType.GetQueryFilter();
            Assert.NotNull(filter);
            var filterString = filter.ToString();
            Assert.Contains("CurrentTenantId", filterString);
            Assert.Contains("IsDeleted", filterString);
        }
    }

    [Fact]
    public void EveryAppendOnlyEntity_FilterIncludesCenterOnly()
    {
        using var context = CreateContext();
        var entityTypes = context.Model.GetEntityTypes().Where(e => typeof(ITenantAppendOnlyEntity).IsAssignableFrom(e.ClrType)).ToList();

        Assert.Equal(16, entityTypes.Count); // 14 + AdaptivePracticeSessionItem + StudentQuestionBookmark

        foreach (var entityType in entityTypes)
        {
            var filter = entityType.GetQueryFilter();
            Assert.NotNull(filter);
            var filterString = filter.ToString();
            Assert.Contains("CurrentTenantId", filterString);
            Assert.DoesNotContain("IsDeleted", filterString);
        }
    }

    [Fact]
    public void EveryTenantJoinEntity_FilterIncludesCenterOnly()
    {
        using var context = CreateContext();
        var entityTypes = context.Model.GetEntityTypes().Where(e => typeof(ITenantJoinEntity).IsAssignableFrom(e.ClrType)).ToList();

        Assert.Equal(18, entityTypes.Count); // prior 15 + KnowledgeGraphVersion, KnowledgeNodeGrade, KnowledgeEdgeGrade

        foreach (var entityType in entityTypes)
        {
            var filter = entityType.GetQueryFilter();
            Assert.NotNull(filter);
            var filterString = filter.ToString();
            Assert.Contains("CurrentTenantId", filterString);
            Assert.DoesNotContain("IsDeleted", filterString);
        }
    }

    [Fact]
    public void CenterEntity_HasNoTenantQueryFilter()
    {
        using var context = CreateContext();
        var centerType = context.Model.FindEntityType(typeof(Center));

        Assert.NotNull(centerType);
        Assert.Null(centerType.GetQueryFilter());

        var sql = context.Centers.ToQueryString().ToLowerInvariant();
        Assert.DoesNotContain("where", sql);
    }

    [Fact]
    public void UnresolvedTenantContext_UsesFailClosedTenantId()
    {
        var context = new TenantContext();
        using var dbContext = CreateContext(context);

        var sql = dbContext.Users.ToQueryString().ToLowerInvariant();
        var emptyGuidStr = Guid.Empty.ToString().ToLowerInvariant();
        Assert.True(sql.Contains($"'{emptyGuidStr}'") || sql.Contains("00000000-0000-0000-0000-000000000000") || sql.Contains(Guid.Empty.ToString("D").ToLowerInvariant()));
    }

    [Fact]
    public void ResolvedTenantContext_UsesCurrentCenterId()
    {
        var context = new TenantContext();
        var centerId = Guid.NewGuid();
        context.Initialize(centerId, Guid.NewGuid(), "Teacher", 1);

        using var dbContext = CreateContext(context);

        var sql = dbContext.Users.ToQueryString().ToLowerInvariant();
        Assert.Contains(centerId.ToString("D").ToLowerInvariant(), sql);
    }

    [Fact]
    public void TwoDbContextsWithDifferentTenants_DoNotShareTenantParameter()
    {
        var centerId1 = Guid.NewGuid();
        var context1 = new TenantContext();
        context1.Initialize(centerId1, Guid.NewGuid(), "Teacher", 1);
        using var dbContext1 = CreateContext(context1);
        var sql1 = dbContext1.Users.ToQueryString().ToLowerInvariant();

        var centerId2 = Guid.NewGuid();
        var context2 = new TenantContext();
        context2.Initialize(centerId2, Guid.NewGuid(), "Teacher", 1);
        using var dbContext2 = CreateContext(context2);
        var sql2 = dbContext2.Users.ToQueryString().ToLowerInvariant();

        Assert.Contains(centerId1.ToString("D").ToLowerInvariant(), sql1);
        Assert.DoesNotContain(centerId2.ToString("D").ToLowerInvariant(), sql1);

        Assert.Contains(centerId2.ToString("D").ToLowerInvariant(), sql2);
        Assert.DoesNotContain(centerId1.ToString("D").ToLowerInvariant(), sql2);
    }

    [Fact]
    public void QueryFilterModel_IsReusableAcrossTenantScopes()
    {
        var centerId1 = Guid.NewGuid();
        var context1 = new TenantContext();
        context1.Initialize(centerId1, Guid.NewGuid(), "Teacher", 1);
        using var dbContext1 = CreateContext(context1);
        var sql1 = dbContext1.Users.ToQueryString().ToLowerInvariant();

        var centerId2 = Guid.NewGuid();
        var context2 = new TenantContext();
        context2.Initialize(centerId2, Guid.NewGuid(), "Teacher", 1);
        using var dbContext2 = CreateContext(context2);
        var sql2 = dbContext2.Users.ToQueryString().ToLowerInvariant();

        Assert.Same(dbContext1.Model, dbContext2.Model);
        Assert.NotEqual(sql1, sql2);
    }

    [Fact]
    public void TenantIdAccessor_InSameDIScopeSharesTenantContextInstance()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Server=dummy"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddEduTwinBll(configuration);
        services.AddIdentityAndTenancy();

        var serviceProvider = services.BuildServiceProvider();

        using var scope1 = serviceProvider.CreateScope();
        var sp1 = scope1.ServiceProvider;

        var init1 = sp1.GetRequiredService<ITenantContextInitializer>();
        var centerId1 = Guid.NewGuid();
        init1.Initialize(centerId1, Guid.NewGuid(), "Teacher", 1);

        var db1 = sp1.GetRequiredService<EduTwinDbContext>();
        Assert.Equal(centerId1, db1.CurrentTenantId);

        using var scope2 = serviceProvider.CreateScope();
        var sp2 = scope2.ServiceProvider;
        var init2 = sp2.GetRequiredService<ITenantContextInitializer>();
        var centerId2 = Guid.NewGuid();
        init2.Initialize(centerId2, Guid.NewGuid(), "Teacher", 1);

        var db2 = sp2.GetRequiredService<EduTwinDbContext>();
        Assert.Equal(centerId2, db2.CurrentTenantId);

        using var scope3 = serviceProvider.CreateScope();
        var sp3 = scope3.ServiceProvider;
        var db3 = sp3.GetRequiredService<EduTwinDbContext>();
        Assert.Equal(Guid.Empty, db3.CurrentTenantId);

        Assert.NotSame(db1, db2);
        Assert.NotSame(db2, db3);
    }

    [Fact]
    public void OptionsOnlyDbContext_IsFailClosed()
    {
        using var dbContext = CreateContext(); // Uses parameterless accessor
        Assert.Equal(Guid.Empty, dbContext.CurrentTenantId);
    }

    [Fact]
    public void NoBusinessCodeUsesIgnoreQueryFilters()
    {
        var basePath = AppContext.BaseDirectory;
        var dir = new DirectoryInfo(basePath);
        while (dir != null && dir.GetFiles("EduTwin.sln").Length == 0)
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);

        var srcDir = Path.Combine(dir.FullName, "src");
        var allCsFiles = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories);

        var filesWithBypass = allCsFiles
            .Where(file => File.ReadAllText(file).Contains("IgnoreQueryFilters"))
            .Select(file => Path.GetRelativePath(dir.FullName, file).Replace("\\", "/"))
            .OrderBy(f => f)
            .ToList();

        var expectedWhitelist = new[]
        {
            "src/EduTwin.API/AssessmentAndReasoning/Attachments/AttachmentOrphanCleanupWorker.cs",
            // Background-only queue discovery; each dispatch re-enters a fail-closed tenant scope.
            "src/EduTwin.API/Notifications/NotificationBackgroundService.cs",
            "src/EduTwin.BLL/KnowledgeGraph/CreateKnowledgeEdgeUseCase.cs",
            "src/EduTwin.BLL/KnowledgeGraph/CreateKnowledgeNodeUseCase.cs",
            "src/EduTwin.BLL/KnowledgeGraph/CreateSubjectUseCase.cs",
            // Reads codes only, with an explicit CenterId + SubjectId filter: soft-deleted codes must be
            // counted so a suggested code never restores a deleted node through CreateKnowledgeNodeUseCase.
            "src/EduTwin.BLL/KnowledgeGraph/SuggestKnowledgeNodeCodeUseCase.cs",
            // Code uniqueness check only (center + subject explicit), counting soft-deleted codes like create does.
            "src/EduTwin.BLL/KnowledgeGraph/UpdateKnowledgeNodeUseCase.cs",
            // Explicit sender/recipient relay policy; own-message aggregate receipts only.
            "src/EduTwin.BLL/Notifications/NotificationAudiencePolicy.cs",
            "src/EduTwin.BLL/Notifications/NotificationManualService.cs",
            // Scoped exclusively by owned delivery/message IDs for support relay projection.
            "src/EduTwin.BLL/Notifications/NotificationProjection.cs",
            "src/EduTwin.BLL/Notifications/NotificationInboxService.cs",
            "src/EduTwin.BLL/Platform/PlatformAuditService.cs",
            // Approved root-only technical aggregates; explicit center sets and no academic entity materialization.
            "src/EduTwin.BLL/Platform/Operations/OperationsMaintenance.cs",
            "src/EduTwin.BLL/Platform/Operations/PlatformOperationsService.cs",
            "src/EduTwin.BLL/Platform/PlatformCenterService.cs",
            // Historical explanation requirements only; explicit CenterId and owned attempt question IDs.
            "src/EduTwin.BLL/Recommendations/Services/LearningPathV4Evaluator.cs",
            "src/EduTwin.BLL/Seeding/AuthorizationBootstrapper.cs",
            // Startup-only additive role repair, not callable as a business endpoint.
            "src/EduTwin.BLL/Seeding/DefaultSystemRolePermissionBackfill.cs",
            "src/EduTwin.BLL/Seeding/ExpandedDemoSeedBackfill.cs",
            "src/EduTwin.BLL/Seeding/ManifestEvaluator.cs",
            "src/EduTwin.BLL/Seeding/PlatformAdminProvisioner.cs",
            "src/EduTwin.BLL/Seeding/SeedQuestionGradeBackfill.cs",
            // Development seed upgrade; touches only the seed-owned subject by deterministic ID and center.
            "src/EduTwin.BLL/Seeding/SeedSubjectCodeBackfill.cs",
            "src/EduTwin.DAL/IdentityAndTenancy/RefreshTokenStore.cs"
        }.OrderBy(f => f).ToList();

        Assert.Equal(expectedWhitelist, filesWithBypass);
    }
}
