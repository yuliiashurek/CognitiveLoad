using System.Text.Json;
using CognitiveLoad.AdminWeb.Pages;

namespace CognitiveLoad.IntegrationTests;

public sealed class AdminReferenceViewTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «MissingOrNullStepStatusesCanBeEnumerated».
	/// </summary>
	[Theory]
	[InlineData("{}")]
	[InlineData("{\"stepStatuses\":null}")]
	[InlineData("{\"stepStatuses\":[]}")]
	public void MissingOrNullStepStatusesCanBeEnumerated(string json)
	{
		var reference = JsonSerializer.Deserialize<AdminReferenceView>(json,
			new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
		Assert.Empty(reference.StepStatuses);
		Assert.Null(reference.StepStatuses.FirstOrDefault(FirstOrDefaultMissingOrNullStepStatusesCanBeEnumerated));
	}

	/// <summary>
	/// Перевіряє сценарій «SuppliedStepStatusesArePreserved».
	/// </summary>
	[Fact]
	public void SuppliedStepStatusesArePreserved()
	{
		var id = Guid.NewGuid();
		var json = JsonSerializer.Serialize(new { stepStatuses = new[] { new { taskStepId = id, order = 1,
			instruction = "Зберегти", status = "Ready", readyPathCount = 1, hasConfirmedSignature = true } } });
		var reference = JsonSerializer.Deserialize<AdminReferenceView>(json,
			new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
		Assert.Equal(id, Assert.Single(reference.StepStatuses).TaskStepId);
	}

	#endregion


	#region Приватні методи

	private bool FirstOrDefaultMissingOrNullStepStatusesCanBeEnumerated(AdminReferenceStepStatusView x)
	{
		return x.TaskStepId == Guid.NewGuid();
	}

	#endregion
}
