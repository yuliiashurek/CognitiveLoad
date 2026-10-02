using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CognitiveLoad.IntegrationTests;

public sealed class MigrationUpgradeTests
{
    [Fact]
    public async Task Hosted_migration_backfills_existing_interfaces_and_enforces_delivery_shape()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine")
            .WithDatabase("migration_upgrade_tests")
            .WithUsername("migration_upgrade_tests")
            .WithPassword("migration_upgrade_password")
            .Build();
        await postgres.StartAsync();

        var options = new DbContextOptionsBuilder<CognitiveLoadDbContext>()
            .UseNpgsql(postgres.GetConnectionString())
            .Options;
        await using var context = new CognitiveLoadDbContext(options);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20260902182726_RawTelemetryIngestion");

        var experimentId = Guid.NewGuid();
        var interfaceId = Guid.NewGuid();
        const string experimentTitle = "Upgrade source";
        const string interfaceName = "Existing external";
        const string externalUrl = "https://example.test/original";
        const string version = "v1";
        const string invalidName = "Invalid hosted";
        const string invalidUrl = "https://example.test/invalid";
        const string hostedTemplate = "cognitive-load-demo-v1";
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experiments (id, title, status, created_at)
            VALUES ({experimentId}, {experimentTitle}, {(short)ExperimentStatus.Draft}, {DateTimeOffset.UtcNow});
            INSERT INTO experiment_interfaces
                (id, experiment_id, name, start_url, version_label, default_presentation_order)
            VALUES
                ({interfaceId}, {experimentId}, {interfaceName}, {externalUrl}, {version}, {1});
            """);
        var telemetryEventId = await SeedExistingBrowserTelemetryAsync(context, experimentId, interfaceId);

        await migrator.MigrateAsync();
        context.ChangeTracker.Clear();
        var upgraded = await context.ExperimentInterfaces.AsNoTracking()
            .SingleAsync(item => item.Id == interfaceId);

        Assert.Equal(InterfaceDeliveryMode.External, upgraded.DeliveryMode);
        Assert.Equal("https://example.test/original", upgraded.StartUrl);
        Assert.Equal("https://example.test", upgraded.AllowedOrigin);
        Assert.True(upgraded.TrackingEnabled);
        Assert.Null(upgraded.HostedTemplateKey);
        Assert.Contains("20260908203203_HostedInterfaceDelivery",
            await context.Database.GetAppliedMigrationsAsync());
        Assert.Contains("20260909064320_PersistDomFeatureSnapshots",
            await context.Database.GetAppliedMigrationsAsync());
        Assert.Contains("20260930191659_ExternalWebsiteResearchFlow",
            await context.Database.GetAppliedMigrationsAsync());
        Assert.Equal(1, await context.Set<BrowserTelemetryEvent>()
            .CountAsync(item => item.Id == telemetryEventId));

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO experiment_interfaces
                    (id, experiment_id, name, delivery_mode, start_url, hosted_template_key, version_label, default_presentation_order)
                VALUES
                    ({Guid.NewGuid()}, {experimentId}, {invalidName}, {(short)InterfaceDeliveryMode.Hosted},
                     {invalidUrl}, {hostedTemplate}, {version}, {2});
                """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }

    [Fact]
    public async Task Clean_database_applies_DOM_snapshot_migration_and_its_Down_is_reversible()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine")
            .WithDatabase("migration_clean_tests")
            .WithUsername("migration_clean_tests")
            .WithPassword("migration_clean_password")
            .Build();
        await postgres.StartAsync();
        var options = new DbContextOptionsBuilder<CognitiveLoadDbContext>()
            .UseNpgsql(postgres.GetConnectionString())
            .Options;
        await using var context = new CognitiveLoadDbContext(options);

        await context.Database.MigrateAsync();

        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.Equal(1, (await context.Database.GetAppliedMigrationsAsync())
            .Count(name => name.EndsWith("HostedInterfaceDelivery", StringComparison.Ordinal)));
        Assert.Equal(1, (await context.Database.GetAppliedMigrationsAsync())
            .Count(name => name.EndsWith("PersistDomFeatureSnapshots", StringComparison.Ordinal)));
        Assert.Equal(1, (await context.Database.GetAppliedMigrationsAsync())
            .Count(name => name.EndsWith("ExternalWebsiteResearchFlow", StringComparison.Ordinal)));
        Assert.Equal("dom_feature_snapshots", await RelationNameAsync(context, "dom_feature_snapshots"));

        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20260908203203_HostedInterfaceDelivery");
        Assert.Null(await RelationNameAsync(context, "dom_feature_snapshots"));
        Assert.Equal("browser_telemetry_events", await RelationNameAsync(context, "browser_telemetry_events"));
        await migrator.MigrateAsync();
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
    }

    private static async Task<Guid> SeedExistingBrowserTelemetryAsync(
        CognitiveLoadDbContext context,
        Guid experimentId,
        Guid interfaceId)
    {
        var participantId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var executionId = Guid.NewGuid();
        var streamId = Guid.NewGuid();
        var epochId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO participants (id, anonymous_code, created_at)
            VALUES ({participantId}, {"P-UPGRADE01"}, {now});
            INSERT INTO experiment_access_links (id, experiment_id, token_hash, status, created_at)
            VALUES ({linkId}, {experimentId}, {new byte[32]}, {(short)ExperimentAccessLinkStatus.Active}, {now});
            INSERT INTO sessions (id, experiment_access_link_id, participant_id, status, started_at)
            VALUES ({sessionId}, {linkId}, {participantId}, {1}, {now});
            INSERT INTO session_interface_executions
                (id, session_id, experiment_interface_id, status, presentation_order)
            VALUES ({executionId}, {sessionId}, {interfaceId}, {1}, {1});
            INSERT INTO telemetry_streams
                (id, session_id, session_interface_execution_id, producer_type, producer_version,
                 schema_version, status, registered_at, highest_accepted_sequence, is_incomplete)
            VALUES ({streamId}, {sessionId}, {executionId}, {1}, {"upgrade-v1"}, {1}, {2}, {now}, {1L}, {false});
            INSERT INTO telemetry_clock_epochs
                (id, telemetry_stream_id, kind, client_wall_clock_at, client_monotonic_microseconds,
                 server_received_at)
            VALUES ({epochId}, {streamId}, {"document"}, {now}, {0L}, {now});
            INSERT INTO browser_telemetry_events
                (id, telemetry_stream_id, producer_type, sequence_number, clock_epoch_id,
                 document_instance_id, client_wall_clock_at, client_monotonic_microseconds,
                 server_received_at, event_type, schema_version, payload, content_hash)
            VALUES ({eventId}, {streamId}, {1}, {1L}, {epochId}, {epochId}, {now}, {1L}, {now},
                    {"pointer"}, {1}, {"{\"origin\":\"https://example.test\",\"pageKey\":\"p1_abcdefghijklmnopqrstuv\"}"}::jsonb,
                    {new string('a', 64)});
            """);
        return eventId;
    }

    private static async Task<string?> RelationNameAsync(CognitiveLoadDbContext context, string name)
    {
        await context.Database.OpenConnectionAsync();
        try
        {
            await using var command = new NpgsqlCommand(
                "SELECT to_regclass(@name)::text",
                (NpgsqlConnection)context.Database.GetDbConnection());
            command.Parameters.AddWithValue("name", name);
            return await command.ExecuteScalarAsync() as string;
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }
}
