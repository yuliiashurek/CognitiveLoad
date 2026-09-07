using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.RegularExpressions;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal static class TelemetryModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<SessionInterfaceExecution>().HasAlternateKey(x => new { x.Id, x.SessionId });

        var sessions = Table<SessionAccessCredential>(model, "session_access_credentials");
        sessions.HasOne<Session>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
        sessions.HasIndex(x => x.TokenHash).IsUnique();
        sessions.HasIndex(x => x.SessionId);
        sessions.ToTable(t => { t.HasCheckConstraint("ck_session_credential_hash", "octet_length(token_hash) = 32");
            t.HasCheckConstraint("ck_session_credential_expiry", "expires_at > created_at"); });

        var streams = Table<TelemetryStream>(model, "telemetry_streams");
        streams.HasOne<SessionInterfaceExecution>().WithMany()
            .HasForeignKey(x => new { x.SessionInterfaceExecutionId, x.SessionId })
            .HasPrincipalKey(x => new { x.Id, x.SessionId }).OnDelete(DeleteBehavior.Restrict);
        streams.HasAlternateKey(x => new { x.Id, x.ProducerType });
        streams.HasAlternateKey(x => new { x.Id, x.SessionId, x.ProducerType });
        streams.HasIndex(x => new { x.SessionInterfaceExecutionId, x.ProducerType }).IsUnique()
            .HasFilter("status IN (1, 2, 3)");
        streams.Property(x => x.ProducerVersion).HasMaxLength(80);
        streams.ToTable(t => {
            t.HasCheckConstraint("ck_stream_type", "producer_type IN (1,2)");
            t.HasCheckConstraint("ck_stream_status", "status IN (1,2,3,4,5)");
            t.HasCheckConstraint("ck_stream_sequence", "highest_accepted_sequence >= 0 AND (final_sequence_number IS NULL OR final_sequence_number = highest_accepted_sequence)");
            t.HasCheckConstraint("ck_stream_sealed", "(status IN (4,5)) = (sealed_at IS NOT NULL)");
            t.HasCheckConstraint("ck_stream_dates", "(started_at IS NULL OR started_at >= registered_at) AND (sealed_at IS NULL OR sealed_at >= registered_at)");
        });

        var credentials = Table<TelemetryProducerCredential>(model, "telemetry_producer_credentials");
        credentials.HasOne<TelemetryStream>().WithMany().HasForeignKey(x => x.TelemetryStreamId).OnDelete(DeleteBehavior.Restrict);
        credentials.HasIndex(x => x.TokenHash).IsUnique();
        credentials.Property(x => x.Scope).HasMaxLength(40);
        credentials.ToTable(t => {
            t.HasCheckConstraint("ck_producer_hash", "octet_length(token_hash) = 32");
            t.HasCheckConstraint("ck_producer_expiry", "expires_at > created_at");
            t.HasCheckConstraint("ck_producer_scope", "scope = 'telemetry:write'");
        });

        var epochs = Table<TelemetryClockEpoch>(model, "telemetry_clock_epochs");
        epochs.HasOne<TelemetryStream>().WithMany().HasForeignKey(x => x.TelemetryStreamId).OnDelete(DeleteBehavior.Restrict);
        epochs.HasAlternateKey(x => new { x.Id, x.TelemetryStreamId });
        epochs.Property(x => x.Kind).HasMaxLength(30);
        epochs.ToTable(t => t.HasCheckConstraint("ck_epoch_monotonic", "client_monotonic_microseconds >= 0"));

        var probes = Table<ClockProbeObservation>(model, "clock_probe_observations");
        probes.HasOne<TelemetryClockEpoch>().WithMany().HasForeignKey(x => new { x.ClockEpochId, x.TelemetryStreamId })
            .HasPrincipalKey(x => new { x.Id, x.TelemetryStreamId }).OnDelete(DeleteBehavior.Restrict);
        probes.ToTable(t => t.HasCheckConstraint("ck_probe_monotonic",
            "client_sent_monotonic_us >= 0 AND (client_received_monotonic_us IS NULL OR client_received_monotonic_us >= client_sent_monotonic_us)"));

        var calibration = Table<CalibrationRun>(model, "calibration_runs");
        calibration.HasOne<Session>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
        calibration.HasAlternateKey(x => new { x.Id, x.SessionId });
        calibration.Property(x => x.ArtifactJson).HasColumnType("jsonb");
        calibration.Property(x => x.ModelType).HasMaxLength(40);
        calibration.Property(x => x.GazeModelId).HasMaxLength(150);
        calibration.Property(x => x.GazeModelSha256).HasMaxLength(64);
        calibration.Property(x => x.ContentHash).HasMaxLength(64);
        calibration.ToTable(t => {
            t.HasCheckConstraint("ck_calibration_artifact", "jsonb_typeof(artifact_json) = 'object'");
            t.HasCheckConstraint("ck_calibration_sha", "gaze_model_sha256 ~ '^[a-f0-9]{64}$'");
        });

        var browser = Table<BrowserTelemetryEvent>(model, "browser_telemetry_events");
        browser.HasOne<TelemetryStream>().WithMany().HasForeignKey(x => new { x.TelemetryStreamId, x.ProducerType })
            .HasPrincipalKey(x => new { x.Id, x.ProducerType }).OnDelete(DeleteBehavior.Restrict);
        browser.HasOne<TelemetryClockEpoch>().WithMany().HasForeignKey(x => new { x.ClockEpochId, x.TelemetryStreamId })
            .HasPrincipalKey(x => new { x.Id, x.TelemetryStreamId }).OnDelete(DeleteBehavior.Restrict);
        browser.HasIndex(x => new { x.TelemetryStreamId, x.SequenceNumber }).IsUnique();
        browser.HasIndex(x => new { x.TelemetryStreamId, x.ClientWallClockAt });
        browser.Property(x => x.Payload).HasColumnType("jsonb");
        browser.Property(x => x.EventType).HasMaxLength(40);
        browser.Property(x => x.ContentHash).HasMaxLength(64);
        browser.ToTable(t => {
            t.HasCheckConstraint("ck_browser_type", "producer_type = 1");
            t.HasCheckConstraint("ck_browser_sequence", "sequence_number > 0 AND client_monotonic_microseconds >= 0");
            t.HasCheckConstraint("ck_browser_payload", "jsonb_typeof(payload) = 'object'");
            t.HasCheckConstraint("ck_browser_schema", "schema_version = 1");
        });

        var gaze = Table<GazeSample>(model, "gaze_samples");
        gaze.HasOne<TelemetryStream>().WithMany().HasForeignKey(x => new { x.TelemetryStreamId, x.SessionId, x.ProducerType })
            .HasPrincipalKey(x => new { x.Id, x.SessionId, x.ProducerType }).OnDelete(DeleteBehavior.Restrict);
        gaze.HasOne<CalibrationRun>().WithMany().HasForeignKey(x => new { x.CalibrationRunId, x.SessionId })
            .HasPrincipalKey(x => new { x.Id, x.SessionId }).OnDelete(DeleteBehavior.Restrict);
        gaze.HasOne<TelemetryClockEpoch>().WithMany().HasForeignKey(x => new { x.ClockEpochId, x.TelemetryStreamId })
            .HasPrincipalKey(x => new { x.Id, x.TelemetryStreamId }).OnDelete(DeleteBehavior.Restrict);
        gaze.HasIndex(x => new { x.TelemetryStreamId, x.SequenceNumber }).IsUnique();
        gaze.HasIndex(x => new { x.TelemetryStreamId, x.ClientWallClockAt });
        gaze.Property(x => x.InvalidReason).HasMaxLength(120);
        gaze.Property(x => x.Zone2x2).HasMaxLength(8);
        gaze.Property(x => x.Zone3x3).HasMaxLength(8);
        gaze.Property(x => x.ContentHash).HasMaxLength(64);
        gaze.Property(x => x.ScreenXNormalized).HasColumnName("screen_x_normalized");
        gaze.Property(x => x.ScreenYNormalized).HasColumnName("screen_y_normalized");
        gaze.ToTable(t => {
            t.HasCheckConstraint("ck_gaze_type", "producer_type = 2");
            t.HasCheckConstraint("ck_gaze_sequence", "sequence_number > 0 AND frame_sequence_number > 0 AND client_monotonic_microseconds >= 0");
            t.HasCheckConstraint("ck_gaze_confidence", "face_confidence IS NULL OR (face_confidence >= 0 AND face_confidence <= 1)");
            t.HasCheckConstraint("ck_gaze_raw", "NOT raw_is_valid OR (gaze_yaw_radians IS NOT NULL AND gaze_pitch_radians IS NOT NULL)");
            t.HasCheckConstraint("ck_gaze_calibrated",
                "(calibration_run_id IS NULL AND screen_x_normalized IS NULL AND screen_y_normalized IS NULL AND calibrated_is_valid IS NULL AND zone2x2 IS NULL AND zone3x3 IS NULL) OR " +
                "(calibration_run_id IS NOT NULL AND screen_x_normalized IS NOT NULL AND screen_y_normalized IS NOT NULL AND calibrated_is_valid IS NOT NULL)");
            t.HasCheckConstraint("ck_gaze_latency", "inference_latency_ms >= 0 AND inference_latency_ms < 'Infinity'::float8");
            foreach (var column in new[] { "gaze_yaw_radians", "gaze_pitch_radians", "screen_x_normalized", "screen_y_normalized" })
                t.HasCheckConstraint("ck_finite_" + column, $"{column} IS NULL OR ({column} > '-Infinity'::float8 AND {column} < 'Infinity'::float8)");
        });
    }

    private static EntityTypeBuilder<T> Table<T>(ModelBuilder model, string name) where T : class
    {
        var builder = model.Entity<T>();
        builder.ToTable(name);
        builder.HasKey("Id");
        builder.Property<Guid>("Id").ValueGeneratedNever();
        foreach (var property in builder.Metadata.GetProperties())
        {
            property.SetColumnName(Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
            if (property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?))
                property.SetColumnType("timestamp with time zone");
        }
        return builder;
    }
}
