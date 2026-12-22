using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.ArchitectureTests.Persistence;

public sealed class TelemetryInvariantTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Stream_requires_stop_and_exact_flush_watermark_before_sealing».
	/// </summary>
	[Fact]
	public void Stream_requires_stop_and_exact_flush_watermark_before_sealing()
	{
		var now = DateTimeOffset.UtcNow;
		var result = Guid.NewGuid();
		var result1 = Guid.NewGuid();
		var result2 = Guid.NewGuid();
		var stream = new TelemetryStream(result, result1, result2, ProducerType.Browser, "v1", now);
		Assert.Throws<DomainRuleViolationException>(() => stream.Accept(1));
		stream.Activate(now);
		stream.Accept(1);
		Assert.Throws<DomainRuleViolationException>(() => stream.Seal(1, false, now));
		stream.RequestStop(now);
		stream.Accept(3);
		stream.AcceptDomSnapshot(1);
		stream.AcceptDomSnapshot(3);
		Assert.True(stream.IsIncomplete);
		Assert.Throws<DomainRuleViolationException>(() => stream.Seal(2, false, now));
		Assert.Throws<DomainRuleViolationException>(() => stream.Seal(3, false, now));
		stream.Seal(3, false, now, 3);
		stream.Seal(3, false, now, 3);
		Assert.True(stream.DomSnapshotsIncomplete);
		Assert.True(stream.IsIncomplete);
		Assert.Throws<DomainRuleViolationException>(() => stream.Accept(4));
		Assert.Throws<DomainRuleViolationException>(() => stream.AcceptDomSnapshot(4));
	}

	/// <summary>
	/// Перевіряє сценарій «Calibration_update_and_delete_are_rejected_before_database_access».
	/// </summary>
	[Fact]
	public async Task Calibration_update_and_delete_are_rejected_before_database_access()
	{
		using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql("Host=localhost;Database=not_accessed;Username=unused")
			.Options);
		var artifact = new CalibrationRun
		{
			Id = Guid.NewGuid(),
			SessionId = Guid.NewGuid(),
			ModelType = "affine-v1"
		};
		db.Attach(artifact);
		db.Entry(artifact).Property(x => x.ModelType).CurrentValue = "changed";
		await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
		db.Entry(artifact).State = EntityState.Unchanged;
		db.Remove(artifact);
		Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
	}

	#endregion
}
