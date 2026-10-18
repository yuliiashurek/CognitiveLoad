using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ExperimentalCollectionApiTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateClient();

    [Fact]
    public async Task Three_external_variants_keep_separate_steps_and_require_their_own_references()
    {
        var experiment = await JsonAsync(await _client.PostAsJsonAsync("/api/admin/experiments",
            new { title = "External comparison", requiresPostTaskAssessment = true }));
        var id = experiment.GetProperty("id").GetGuid();
        var taskIds = new List<Guid>();
        for (var index = 1; index <= 3; index++)
        {
            var definition = await JsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{id}/interfaces",
                new { name = $"Variant {index}", deliveryMode = "External", startUrl = $"https://example.org/{index}",
                    versionLabel = "v1", defaultPresentationOrder = index, conditionCode = $"V{index}" }));
            var interfaceId = definition.GetProperty("interfaces")[index - 1].GetProperty("id").GetGuid();
            definition = await JsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{id}/interfaces/{interfaceId}/tasks",
                new { title = "Task", instructions = $"Instructions {index}", defaultPresentationOrder = 1,
                    completionMode = 2, instructionMode = "StepByStep" }));
            var taskId = definition.GetProperty("interfaces")[index - 1].GetProperty("tasks")[0].GetProperty("id").GetGuid();
            taskIds.Add(taskId);
            for (var step = 1; step <= index; step++)
                await SuccessAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{id}/tasks/{taskId}/steps",
                    new { order = step, instruction = $"Variant {index}, step {step}", isRequired = true }));
        }
        await SuccessAsync(await _client.PostAsync($"/api/admin/experiments/{id}/publish", null));
        foreach (var taskId in taskIds)
        {
            var reference = await JsonAsync(await _client.GetAsync($"/api/admin/tasks/{taskId}/reference"));
            Assert.False(reference.GetProperty("ready").GetBoolean());
            Assert.Equal(taskId, reference.GetProperty("experimentTaskId").GetGuid());
        }
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync($"/api/admin/experiments/{id}/access-links",
            new { isVerification = false })).StatusCode);
        var link = await JsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{id}/access-links", new { isVerification = true }));
        var session = await StartSessionAsync(link.GetProperty("rawToken").GetString()!);
        var plan = await GetPlanAsync(session.GetProperty("sessionId").GetGuid());
        var variants = plan.GetProperty("interfaces").EnumerateArray().ToArray();
        Assert.Equal(3, variants.Length);
        for (var index = 0; index < variants.Length; index++)
        {
            Assert.Equal($"V{index + 1}", variants[index].GetProperty("interfaceCondition").GetString());
            Assert.Equal(index + 1, variants[index].GetProperty("tasks")[0].GetProperty("steps").GetArrayLength());
        }
    }

    [Fact]
    public async Task Two_sessions_counterbalance_and_one_session_exports_two_assessed_rows()
    {
        var experiment = await JsonAsync(await _client.PostAsJsonAsync("/api/admin/experiments",
            new { title = $"A/B {Guid.NewGuid():N}", description = "Pilot", isPilot = true,
                requiresPostTaskAssessment = true }));
        var experimentId = experiment.GetProperty("id").GetGuid();
        foreach (var (condition, template, order) in new[]
        {
            ("A", "request-processing-a-v1", 1), ("B", "request-processing-b-v1", 2)
        })
        {
            var withInterface = await JsonAsync(await _client.PostAsJsonAsync(
                $"/api/admin/experiments/{experimentId}/interfaces",
                new { name = $"Interface {condition}", deliveryMode = "Hosted", startUrl = (string?)null,
                    hostedTemplateKey = template, versionLabel = "v1", defaultPresentationOrder = order,
                    conditionCode = condition }));
            var interfaceId = withInterface.GetProperty("interfaces").EnumerateArray()
                .Single(x => x.GetProperty("conditionCode").GetString() == condition)
                .GetProperty("id").GetGuid();
            await SuccessAsync(await _client.PostAsJsonAsync(
                $"/api/admin/experiments/{experimentId}/interfaces/{interfaceId}/tasks",
                new { title = "Process A-104", instructions = "Process request A-104", taskKey = "request-a-104",
                    expectedResultJson = "{\"requestId\":\"A-104\"}", defaultPresentationOrder = 1,
                    completionMode = 1, referenceMeaningfulActionCount = condition == "A" ? 6 : 8,
                    referenceMousePathLength = condition == "A" ? 1000 : 1900 }));
        }
        await SuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experimentId}/publish", null));
        var link = await JsonAsync(await _client.PostAsJsonAsync(
            $"/api/admin/experiments/{experimentId}/access-links", new { expiresAt = (DateTimeOffset?)null }));
        var token = link.GetProperty("rawToken").GetString()!;

        var first = await StartSessionAsync(token);
        var firstSessionId = first.GetProperty("sessionId").GetGuid();
        var firstPlan = await GetPlanAsync(firstSessionId);
        var firstInterfaces = firstPlan.GetProperty("interfaces").EnumerateArray().ToArray();
        Assert.Equal(["A", "B"], firstInterfaces.Select(x => x.GetProperty("interfaceCondition").GetString()));

        var second = await StartSessionAsync(token);
        var secondPlan = await GetPlanAsync(second.GetProperty("sessionId").GetGuid());
        Assert.Equal(["B", "A"], secondPlan.GetProperty("interfaces").EnumerateArray()
            .Select(x => x.GetProperty("interfaceCondition").GetString()));

        // Starting a different session changes this client's bearer token; restore the first session's credential.
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            first.GetProperty("sessionAccessToken").GetString());
        Assert.Equal(firstInterfaces.Select(x => x.GetProperty("executionId").GetGuid()),
            (await GetPlanAsync(firstSessionId)).GetProperty("interfaces").EnumerateArray()
                .Select(x => x.GetProperty("executionId").GetGuid()));
        foreach (var item in firstInterfaces)
        {
            var executionId = item.GetProperty("executionId").GetGuid();
            var taskId = item.GetProperty("tasks")[0].GetProperty("executionId").GetGuid();
            await SuccessAsync(await _client.PostAsync($"/api/public/sessions/{firstSessionId}/interfaces/{executionId}/start", null));
            await SuccessAsync(await _client.PostAsync($"/api/public/sessions/{firstSessionId}/interfaces/{executionId}/tasks/{taskId}/start", null));
            await SuccessAsync(await _client.PostAsync($"/api/public/sessions/{firstSessionId}/interfaces/{executionId}/tasks/{taskId}/complete", null));
            Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(
                $"/api/public/sessions/{firstSessionId}/interfaces/{executionId}/complete", null)).StatusCode);
            var endpoint = $"/api/public/sessions/{firstSessionId}/tasks/{taskId}/raw-nasa-tlx";
            Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(endpoint,
                new { mentalDemand = 20, physicalDemand = 40, temporalDemand = 60,
                    performance = 80, effort = 40 })).StatusCode);
            var answers = new { mentalDemand = 20, physicalDemand = 40, temporalDemand = 60,
                performance = 80, effort = 40, frustration = 60 };
            var assessment = await JsonAsync(await _client.PostAsJsonAsync(endpoint, answers));
            var repeated = await JsonAsync(await _client.PostAsJsonAsync(endpoint, answers));
            Assert.Equal(assessment.GetProperty("id").GetGuid(), repeated.GetProperty("id").GetGuid());
            Assert.Equal(50, assessment.GetProperty("rawScore").GetDouble());
            await SuccessAsync(await _client.PostAsync(
                $"/api/public/sessions/{firstSessionId}/interfaces/{executionId}/complete", null));
        }
        await SuccessAsync(await _client.PostAsync($"/api/public/sessions/{firstSessionId}/complete", null));

        var dataset = await JsonAsync(await _client.GetAsync(
            $"/api/admin/experiments/{experimentId}/dataset?population=Pilot"));
        var rows = dataset.GetProperty("rows").EnumerateArray()
            .Where(x => x.GetProperty("sessionId").GetGuid() == firstSessionId).ToArray();
        Assert.Equal(2, rows.Length);
        Assert.Single(rows.Select(x => x.GetProperty("participantId").GetGuid()).Distinct());
        Assert.Equal(["A", "B"], rows.Select(x => x.GetProperty("interfaceCondition").GetString()));
        Assert.Equal([1, 2], rows.Select(x => x.GetProperty("executionOrder").GetInt32()));
        Assert.All(rows, row =>
        {
            Assert.Equal("request-a-104", row.GetProperty("taskKey").GetString());
            Assert.Equal(50, row.GetProperty("rawNasaTlxScore").GetDouble());
            Assert.Equal("NASA-TLX-RAW-1.0", row.GetProperty("assessmentVersion").GetString());
            Assert.Equal("1.0", row.GetProperty("metricAlgorithmVersion").GetString());
            foreach (var field in new[] { "taskCompletionTime", "weightedErrorRate", "taskSuccess",
                "revisitRate", "interactionOverhead", "inactivityRatio",
                "relativeMousePathLength", "quadrantGazeDwellDuration" })
                Assert.True(row.TryGetProperty(field, out _), $"Missing metric field {field}");
            Assert.True(row.TryGetProperty("qualityFlags", out _));
        });
        Assert.All(dataset.GetProperty("rows").EnumerateArray()
            .Where(x => x.GetProperty("sessionId").GetGuid() != firstSessionId), row =>
        {
            Assert.Equal(JsonValueKind.Null, row.GetProperty("taskSuccess").ValueKind);
            Assert.Equal(JsonValueKind.Null, row.GetProperty("metricAlgorithmVersion").ValueKind);
        });
        var csv = await _client.GetStringAsync($"/api/admin/experiments/{experimentId}/dataset/csv?population=Pilot");
        Assert.Contains("NasaMentalDemand", csv);
        // The second, unfinished participant is intentionally retained in the dataset.
        Assert.Equal(5, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
        Assert.Equal(new[] { 1, 2 }, await db.SessionInterfaceExecutions.AsNoTracking()
            .Where(x => x.SessionId == firstSessionId).OrderBy(x => x.PresentationOrder)
            .Select(x => x.PresentationOrder).ToArrayAsync());
        var taskExecutionIds = rows.Select(row => row.GetProperty("sessionTaskExecutionId").GetGuid()).ToArray();
        Assert.Equal(2, await db.PostTaskWorkloadAssessments.CountAsync(x =>
            taskExecutionIds.Contains(x.SessionTaskExecutionId)));

        var selectedCsv = await _client.GetStringAsync(
            $"/api/admin/experiments/{experimentId}/dataset/csv?population=Pilot&executionIds={taskExecutionIds[0]}");
        Assert.Equal(2, selectedCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains(taskExecutionIds[0].ToString(), selectedCsv);
        Assert.DoesNotContain(taskExecutionIds[1].ToString(), selectedCsv);
        var unknownCsv = await _client.GetStringAsync(
            $"/api/admin/experiments/{experimentId}/dataset/csv?population=Pilot&executionIds={Guid.NewGuid()}");
        Assert.Single(unknownCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries));

        var allDataset = await JsonAsync(await _client.GetAsync(
            $"/api/admin/experiments/{experimentId}/dataset?population=All"));
        Assert.Contains(allDataset.GetProperty("rows").EnumerateArray(),
            row => row.GetProperty("sessionId").GetGuid() == firstSessionId);
        Assert.All(allDataset.GetProperty("rows").EnumerateArray(),
            row => Assert.False(row.TryGetProperty("isSynthetic", out _)));
        Assert.DoesNotContain("IsSynthetic", selectedCsv);
        Assert.Contains("IntegralIndexDifference", selectedCsv);
        Assert.All(allDataset.GetProperty("rows").EnumerateArray(), row =>
        {
            Assert.True(row.TryGetProperty("integralIndex", out _));
            Assert.True(row.TryGetProperty("integralIndexDifference", out _));
            Assert.Equal("ridge-all-data-excel-2026-10-17-v2", row.GetProperty("integralIndexVersion").GetString());
        });

    }

    private async Task<JsonElement> StartSessionAsync(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/sessions")
        { Content = JsonContent.Create(new { interfacePresentationOrder = (Guid[]?)null }) };
        request.Headers.Add("X-Experiment-Access-Token", token);
        var result = await JsonAsync(await _client.SendAsync(request));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            result.GetProperty("sessionAccessToken").GetString());
        return result;
    }

    private async Task<JsonElement> GetPlanAsync(Guid sessionId) =>
        await JsonAsync(await _client.GetAsync($"/api/public/sessions/{sessionId}"));

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        await SuccessAsync(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task SuccessAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new Xunit.Sdk.XunitException($"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }
}
