using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace CognitiveLoad.ArchitectureTests.Persistence;

public sealed class ModelMappingTests
{
    private static readonly string[] ExpectedTables =
    [
        "experiment_access_links",
        "experiment_interfaces",
        "experiment_tasks",
        "experiments",
        "participants",
        "session_interface_executions",
        "session_task_executions",
        "sessions"
    ];

    [Fact]
    public void Domain_entities_map_to_expected_tables()
    {
        using var context = CreateContext();

        var tables = context.Model.GetEntityTypes()
            .Select(entity => entity.GetTableName())
            .Where(table => table is not null)
            .Cast<string>()
            .OrderBy(table => table)
            .ToArray();

        Assert.Equal(ExpectedTables.Concat(new[] { "session_access_credentials", "telemetry_streams", "telemetry_producer_credentials", "telemetry_clock_epochs", "clock_probe_observations", "calibration_runs", "browser_telemetry_events", "dom_feature_snapshots", "gaze_samples", "task_metric_results", "task_inactivity_intervals", "task_focus_intervals", "gaze_dwell_intervals", "experiment_assignment_counters", "post_task_workload_assessments", "reference_executions", "experiment_task_steps", "reference_step_paths", "reference_checkpoints", "task_step_completion_signatures", "session_task_step_results", "AspNetUsers", "AspNetRoles", "AspNetUserRoles", "AspNetUserClaims", "AspNetRoleClaims", "AspNetUserLogins", "AspNetUserTokens", "ParticipantProfiles", "Invitation", "AdministratorParticipant", "ExperimentAssignment", "ExperimentAudiences", "ActivityArea" }).OrderBy(x => x), tables);
    }

    [Fact]
    public void Every_relationship_uses_restrict_delete_behavior()
    {
        using var context = CreateContext();

        var foreignKeys = context.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetForeignKeys())
            .ToArray();

        var ownedMetricIntervals = new[] { typeof(TaskInactivityInterval), typeof(TaskFocusInterval), typeof(GazeDwellInterval) };
        Assert.All(foreignKeys.Where(x => !ownedMetricIntervals.Contains(x.DeclaringEntityType.ClrType)), foreignKey =>
            Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
        Assert.All(foreignKeys.Where(x => ownedMetricIntervals.Contains(x.DeclaringEntityType.ClrType)), foreignKey =>
            Assert.Equal(DeleteBehavior.Cascade, foreignKey.DeleteBehavior));
    }

    [Fact]
    public void Session_participant_and_execution_orders_are_unique()
    {
        using var context = CreateContext();

        AssertUniqueIndex<Session>(context, nameof(Session.ParticipantId));
        AssertUniqueIndex<SessionInterfaceExecution>(
            context,
            nameof(SessionInterfaceExecution.SessionId),
            nameof(SessionInterfaceExecution.PresentationOrder));
        AssertUniqueIndex<SessionTaskExecution>(
            context,
            nameof(SessionTaskExecution.SessionInterfaceExecutionId),
            nameof(SessionTaskExecution.PresentationOrder));
    }

    [Fact]
    public void Lifecycle_entities_have_database_check_constraints()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        Assert.NotEmpty(model.FindEntityType(typeof(Experiment))!.GetCheckConstraints());
        Assert.NotEmpty(model.FindEntityType(typeof(ExperimentAccessLink))!.GetCheckConstraints());
        Assert.NotEmpty(model.FindEntityType(typeof(Participant))!.GetCheckConstraints());
        Assert.NotEmpty(model.FindEntityType(typeof(Session))!.GetCheckConstraints());
        Assert.NotEmpty(model.FindEntityType(typeof(SessionInterfaceExecution))!.GetCheckConstraints());
        Assert.NotEmpty(model.FindEntityType(typeof(SessionTaskExecution))!.GetCheckConstraints());
    }

    [Fact]
    public void Interface_delivery_columns_and_constraint_are_mapped()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var entity = model.FindEntityType(typeof(ExperimentInterface))!;

        Assert.False(entity.FindProperty(nameof(ExperimentInterface.DeliveryMode))!.IsNullable);
        Assert.True(entity.FindProperty(nameof(ExperimentInterface.StartUrl))!.IsNullable);
        Assert.True(entity.FindProperty(nameof(ExperimentInterface.HostedTemplateKey))!.IsNullable);
        Assert.True(entity.FindProperty(nameof(ExperimentInterface.AllowedOrigin))!.IsNullable);
        Assert.False(entity.FindProperty(nameof(ExperimentInterface.TrackingEnabled))!.IsNullable);
        Assert.Contains(entity.GetCheckConstraints(), constraint =>
            constraint.Name == "ck_interfaces_delivery");
    }

    [Fact]
    public void External_task_rules_and_assessment_policy_are_mapped()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var task = model.FindEntityType(typeof(ExperimentTask))!;
        var experiment = model.FindEntityType(typeof(Experiment))!;

        Assert.False(task.FindProperty(nameof(ExperimentTask.CompletionRuleType))!.IsNullable);
        Assert.Equal("jsonb", task.FindProperty(nameof(ExperimentTask.CompletionRuleJson))!.GetColumnType());
        Assert.Equal("jsonb", task.FindProperty(nameof(ExperimentTask.SignificantActionsJson))!.GetColumnType());
        Assert.Equal("jsonb", task.FindProperty(nameof(ExperimentTask.ErrorDefinitionsJson))!.GetColumnType());
        Assert.False(experiment.FindProperty(nameof(Experiment.PostTaskAssessmentPolicy))!.IsNullable);
        Assert.False(task.FindProperty(nameof(ExperimentTask.InstructionMode))!.IsNullable);
        AssertUniqueIndex<ExperimentTaskStep>(context, nameof(ExperimentTaskStep.ExperimentTaskId), nameof(ExperimentTaskStep.Order));
        AssertUniqueIndex<ReferenceStepPath>(context, nameof(ReferenceStepPath.ReferenceExecutionId), nameof(ReferenceStepPath.ExperimentTaskStepId), nameof(ReferenceStepPath.PathIndex));
    }

    [Fact]
    public void DOM_feature_snapshots_have_independent_ordering_and_dataset_query_indexes()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var entity = model.FindEntityType(typeof(DomFeatureSnapshot))!;

        AssertUniqueIndex<DomFeatureSnapshot>(
            context,
            nameof(DomFeatureSnapshot.TelemetryStreamId),
            nameof(DomFeatureSnapshot.SequenceNumber));
        Assert.Contains(entity.GetIndexes(), index => index.Properties.Select(x => x.Name).SequenceEqual([
            nameof(DomFeatureSnapshot.TelemetryStreamId), nameof(DomFeatureSnapshot.ClientWallClockAt)]));
        Assert.Contains(entity.GetIndexes(), index => index.Properties.Select(x => x.Name)
            .SequenceEqual([nameof(DomFeatureSnapshot.DocumentInstanceId)]));
        Assert.Equal("jsonb", entity.FindProperty(nameof(DomFeatureSnapshot.Features))!.GetColumnType());
        Assert.Equal("jsonb", entity.FindProperty(nameof(DomFeatureSnapshot.Coverage))!.GetColumnType());
        Assert.All(entity.GetForeignKeys(), foreignKey =>
            Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
    }

    private static CognitiveLoadDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<CognitiveLoadDbContext>()
            .UseNpgsql("Host=localhost;Database=mapping_only;Username=mapping_only;Password=unused")
            .Options;
        return new CognitiveLoadDbContext(options);
    }

    private static void AssertUniqueIndex<TEntity>(
        CognitiveLoadDbContext context,
        params string[] propertyNames)
    {
        var entityType = context.Model.FindEntityType(typeof(TEntity))!;
        var index = entityType.GetIndexes().SingleOrDefault(candidate =>
            candidate.Properties.Select(property => property.Name).SequenceEqual(propertyNames));

        Assert.NotNull(index);
        Assert.True(index.IsUnique);
    }
}
