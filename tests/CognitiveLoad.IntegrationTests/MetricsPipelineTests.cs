using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CognitiveLoad.Contracts;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

public sealed partial class ExperimentLifecycleApiTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Task_scoped_raw_telemetry_produces_versioned_reviewable_metrics(bool automatic)
    {
        var experiment = await CreateExperimentAsync();
        var interfaceId = await AddInterfaceAsync(experiment.Id, 1, "Metric pipeline");
        await EnsureSuccessAsync(await _client.PostAsJsonAsync(
            $"/api/admin/experiments/{experiment.Id}/interfaces/{interfaceId}/tasks",
            new
            {
                title = "Controlled task", instructions = "Follow the deterministic route",
                defaultPresentationOrder = 1, completionMode = 1,
                referenceMeaningfulActionCount = 6, referenceMousePathLength = .08d,
                inactivityThresholdMs = 3000,
                referenceStateRouteJson = "[\"A\",\"B\",\"C\"]",
                expectedResultJson = "{\"completed\":true}", metricAlgorithmVersion = "1.0"
            }));
        await EnsureSuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null));
        var bootstrap = await CreateAccessLinkAsync(experiment.Id);
        var started = await ReadJsonAsync(await StartSessionAsync(bootstrap));
        var sessionId = started.GetProperty("sessionId").GetGuid();
        var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{sessionId}"));
        var interfaceExecution = plan.GetProperty("interfaces")[0];
        var executionId = interfaceExecution.GetProperty("executionId").GetGuid();
        var taskId = interfaceExecution.GetProperty("tasks")[0].GetProperty("executionId").GetGuid();
        var producer = await RegisterAsync(sessionId, executionId, "Browser");
        var epoch = await EpochAsync(producer);
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/start", null));
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskId}/start", null));

        var at = DateTimeOffset.UtcNow;
        var events = new List<BrowserItem>();
        long sequence = 0;
        void Add(string type, object payload) {
            var value = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(payload))!;
            if (automatic && value["logicalStateId"] is { } state) value["logicalStateId"] = "screen:" + state.GetValue<string>();
            events.Add(new BrowserItem(Guid.NewGuid(), ++sequence, epoch, epoch,
                at.AddTicks(sequence), sequence * 1000, type, 1, MergePagePayload(value), taskId));
        }
        Add("document-start", new { kind = "measurement-2" });
        Add("input-activity", new { kind = "input" });
        Add("pointer-leave", new { });
        Add("state-changed", new { logicalStateId = "A" });
        for (var i = 0; i < 6; i++) Add("meaningful-interaction", new { logicalStateId = i < 2 ? "A" : "B", actionType = "controlled", valueCategory = "committed" });
        Add("error", new { logicalStateId = "B", errorType = "minor", severity = "Minor", weight = 1, relatedElement = "control", description = "Controlled error" });
        Add("state-changed", new { logicalStateId = "B" });
        Add("state-changed", new { logicalStateId = "C" });
        Add("pointer", new { logicalStateId = "C", clientX = 0, clientY = 0, pageX = 0, pageY = 0, scrollX = 0, scrollY = 0, viewportWidth = 100, viewportHeight = 100, normalizedX = 0, normalizedY = 0 });
        Add("pointer", new { logicalStateId = "C", clientX = 3, clientY = 4, pageX = 3, pageY = 4, scrollX = 0, scrollY = 0, viewportWidth = 100, viewportHeight = 100, normalizedX = .03, normalizedY = .04 });
        Add("pointer", new { logicalStateId = "C", clientX = 6, clientY = 8, pageX = 6, pageY = 8, scrollX = 0, scrollY = 0, viewportWidth = 100, viewportHeight = 100, normalizedX = .06, normalizedY = .08 });
        Add("result-confirmed", new { });
        Add("task-completed", new { logicalStateId = "C", taskSuccess = true });
        if (automatic) {
            Add("page-navigation", new { });
            Add("state-changed", new { kind = "participant-step-completed", stepId = Guid.NewGuid(),
                verificationMethod = "action-inferred", verificationScore = .8 });
        }

        var ingested = await ProducerAsync(producer, "browser-batches", new BrowserBatch(events));
        await EnsureSuccessAsync(ingested);
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/telemetry-stop", null));
        await EnsureSuccessAsync(await ProducerAsync(producer, "seal", new SealRequest(sequence, false, 0, false)));
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskId}/complete", null));

        var reviewResponse = await _client.GetAsync($"/api/admin/metrics/task-executions/{taskId}?page=1&pageSize=100&errorsOnly=false&mouseEvents=false&gazeEvents=false&focusEvents=false");
        await EnsureSuccessAsync(reviewResponse);
        var review = await reviewResponse.Content.ReadFromJsonAsync<MetricsReviewView>();
        Assert.NotNull(review);
        Assert.Equal(events.Count, review.RawTimeline.TotalCount);
        Assert.Equal(automatic ? ["screen:A", "screen:B", "screen:C"] : new[] { "A", "B", "C" }, review.StateSequence);
        Assert.Equal(.08, review.TaskConfiguration.ReferenceMousePathLength);
        Assert.Equal(6, review.Metrics.Single(x => x.Name == "Weighted error rate").Inputs["meaningfulActions"]);
        Assert.Equal(1d / 6d, review.Metrics.Single(x => x.Name == "Weighted error rate").Value!.Value, 10);
        Assert.Equal(.1, review.Metrics.Single(x => x.Name == "Relative mouse path length").Inputs["actualNormalized"]!.Value, 10);
        Assert.Equal(10, review.Metrics.Single(x => x.Name == "Relative mouse path length").Inputs["actualRawCssPx"]);
        Assert.Equal(.25, review.Metrics.Single(x => x.Name == "Relative mouse path length").Value!.Value, 10);

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
        Assert.Equal(events.Count, await db.Set<BrowserTelemetryEvent>().CountAsync(x => x.SessionTaskExecutionId == taskId));
        var stored = await db.TaskMetricResults.SingleAsync(x => x.SessionTaskExecutionId == taskId);
        Assert.Equal("1.0", stored.AlgorithmVersion);
        Assert.Equal(MetricQualityFlag.None, (MetricQualityFlag)stored.QualityFlags & MetricQualityFlag.InsufficientGazeData);
        Assert.Equal(automatic, ((MetricQualityFlag)stored.QualityFlags).HasFlag(MetricQualityFlag.AutomaticResultInference));
        using var inputs = JsonDocument.Parse(stored.InputsJson);
        Assert.Equal(9, inputs.RootElement.GetProperty("ContextPolicyVersion").GetInt32());
        Assert.Equal(automatic ? 1 : 0, inputs.RootElement.GetProperty("OutcomeEvidence").GetArrayLength());
        Assert.False(inputs.RootElement.GetProperty("RevisitEligibleForAnalysis").GetBoolean());
        Assert.Equal(0, stored.RevisitRate);
        Assert.True(((MetricQualityFlag)stored.QualityFlags).HasFlag(MetricQualityFlag.IncompleteScreenObservation));
    }

    private static JsonElement MergePagePayload(object payload)
    {
        var values = JsonSerializer.SerializeToElement(payload).EnumerateObject()
            .ToDictionary(x => x.Name, x => x.Value.Clone());
        values["origin"] = JsonSerializer.SerializeToElement("https://example.test");
        values["pageKey"] = JsonSerializer.SerializeToElement("p1_abcdefghijklmnopqrstuv");
        return JsonSerializer.SerializeToElement(values);
    }
}
