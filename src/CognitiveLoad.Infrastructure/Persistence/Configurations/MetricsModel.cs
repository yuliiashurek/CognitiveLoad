using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal static class MetricsModel
{
    public static void Configure(ModelBuilder model)
    {
        var result = model.Entity<TaskMetricResult>();
        result.ToTable("task_metric_results", t =>
        {
            t.HasCheckConstraint("ck_metric_numeric", "actual_mouse_path_length >= 0 AND actual_mouse_path_length < 'Infinity'::float8 AND total_inactivity_ms >= 0 AND total_inactivity_ms < 'Infinity'::float8 AND total_out_of_app_ms >= 0 AND total_out_of_app_ms < 'Infinity'::float8");
            t.HasCheckConstraint("ck_metric_nullable_finite", "(task_completion_time_ms IS NULL OR (task_completion_time_ms >= 0 AND task_completion_time_ms < 'Infinity'::float8)) AND (weighted_error_rate IS NULL OR (weighted_error_rate >= 0 AND weighted_error_rate < 'Infinity'::float8)) AND (revisit_rate IS NULL OR revisit_rate BETWEEN 0 AND 1) AND (interaction_overhead IS NULL OR (interaction_overhead > '-Infinity'::float8 AND interaction_overhead < 'Infinity'::float8)) AND (inactivity_ratio IS NULL OR inactivity_ratio BETWEEN 0 AND 1) AND (actual_mouse_path_length_normalized IS NULL OR (actual_mouse_path_length_normalized >= 0 AND actual_mouse_path_length_normalized < 'Infinity'::float8)) AND (relative_mouse_path_length IS NULL OR (relative_mouse_path_length > '-Infinity'::float8 AND relative_mouse_path_length < 'Infinity'::float8)) AND (quadrant_gaze_dwell_mean_ms IS NULL OR (quadrant_gaze_dwell_mean_ms >= 0 AND quadrant_gaze_dwell_mean_ms < 'Infinity'::float8))");
            t.HasCheckConstraint("ck_metric_counts", "meaningful_action_count >= 0 AND weighted_error_sum >= 0 AND derived_critical_error_count >= 0 AND state_visit_count >= 0 AND unique_state_count >= 0 AND unique_state_count <= state_visit_count AND mouse_sample_count >= 0 AND valid_gaze_sample_count >= 0 AND invalid_gaze_sample_count >= 0 AND outside_measured_area_gaze_sample_count >= 0");
            t.HasCheckConstraint("ck_metric_inputs", "jsonb_typeof(inputs_json) = 'object'");
        });
        result.HasKey(x => x.Id);
        result.HasOne<SessionTaskExecution>().WithMany().HasForeignKey(x => x.SessionTaskExecutionId).OnDelete(DeleteBehavior.Restrict);
        result.HasIndex(x => new { x.SessionTaskExecutionId, x.AlgorithmVersion }).IsUnique();
        result.Property(x => x.AlgorithmVersion).HasMaxLength(40);
        result.Property(x => x.InputsJson).HasColumnType("jsonb");

        ConfigureInterval<TaskInactivityInterval>(model, "task_inactivity_intervals");
        model.Entity<TaskInactivityInterval>().Property(x => x.Type).HasConversion<short>();
        model.Entity<TaskInactivityInterval>().ToTable("task_inactivity_intervals", t =>
        {
            t.HasCheckConstraint("ck_inactivity_interval_type", "type IN (1,2,3)");
            t.HasCheckConstraint("ck_inactivity_interval_dates", "finished_at >= started_at AND duration_ms >= 0 AND duration_ms < 'Infinity'::float8");
        });
        ConfigureInterval<TaskFocusInterval>(model, "task_focus_intervals");
        model.Entity<TaskFocusInterval>().ToTable("task_focus_intervals", t =>
            t.HasCheckConstraint("ck_focus_interval_dates", "finished_at >= started_at AND duration_ms >= 0 AND duration_ms < 'Infinity'::float8"));
        ConfigureInterval<GazeDwellInterval>(model, "gaze_dwell_intervals");
        model.Entity<GazeDwellInterval>().Property(x => x.Quadrant).HasMaxLength(2);
        model.Entity<GazeDwellInterval>().ToTable("gaze_dwell_intervals", t =>
        {
            t.HasCheckConstraint("ck_gaze_dwell_quadrant", "quadrant IN ('Q1','Q2','Q3','Q4')");
            t.HasCheckConstraint("ck_gaze_dwell_dates", "finished_at >= started_at AND duration_ms >= 0 AND duration_ms < 'Infinity'::float8");
        });

        foreach (var entity in new[] { result.Metadata, model.Entity<TaskInactivityInterval>().Metadata,
                     model.Entity<TaskFocusInterval>().Metadata, model.Entity<GazeDwellInterval>().Metadata })
        foreach (var property in entity.GetProperties())
        {
            property.SetColumnName(Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
            if (property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?))
                property.SetColumnType("timestamp with time zone");
        }
    }

    private static void ConfigureInterval<T>(ModelBuilder model, string table) where T : class
    {
        var builder = model.Entity<T>();
        builder.ToTable(table);
        builder.HasKey("Id");
        builder.HasOne<TaskMetricResult>().WithMany().HasForeignKey("TaskMetricResultId").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex("TaskMetricResultId", "StartedAt");
    }
}
