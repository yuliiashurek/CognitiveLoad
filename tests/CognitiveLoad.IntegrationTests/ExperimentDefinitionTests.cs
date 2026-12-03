using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.IntegrationTests;

public sealed class ExperimentDefinitionTests
{
	[Fact]
	public async Task Revisions_require_confirmation_preserve_wording_and_delete_only_the_affected_data()
	{
		await using var database=await TestDatabase.StartAsync();
		await using var db=new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(database.Connection).Options);
		await db.Database.MigrateAsync();
		var owner=Guid.NewGuid();db.Add(new Account {Id=owner,UserName="revision-owner",NormalizedUserName="REVISION-OWNER"});
		var user=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,owner.ToString())],"test"));
		var at=DateTimeOffset.UtcNow.AddHours(-1);var experiment=Experiment.Create("Original",null,at);
		foreach(var index in new[]{1,2}){
			var face=experiment.AddInterface($"Site {index}",null,$"https://example{index}.test/","v1",index);
			var task=experiment.AddTask(face.Id,"Task","Instructions",1,TaskCompletionMode.ClientSignal);
			experiment.AddTaskStep(task.Id,1,"First");experiment.AddTaskStep(task.Id,2,"Second");
		}
		experiment.Publish(at.AddSeconds(1));var link=experiment.IssueAccessLink(RandomNumberGenerator.GetBytes(32),at.AddSeconds(2));
		db.Add(experiment);db.Entry(experiment).Property<Guid?>("OwnerAccountId").CurrentValue=owner;
		var firstId=experiment.Interfaces.First().Id;var secondId=experiment.Interfaces.Last().Id;
		void AddRun(string code){
			var session=Session.Start(link.Id,code,at.AddSeconds(5));
			foreach(var face in experiment.Interfaces){var execution=session.ScheduleInterface(face.Id,face.DefaultPresentationOrder,face.Tasks.Select(t=>new TaskPresentation(t.Id,1)));
				db.Add(new TelemetryStream(Guid.NewGuid(),session.Id,execution.Id,ProducerType.Browser,"test",at.AddSeconds(5)));}
			db.Add(session);
		}
		void AddReference(ExperimentTask task){
			var reference=ReferenceExecution.Record(task.Id,"external:https://example.test","v1","{}","{}","[]","[]","[]",1,.1,100,MouseCoordinateSystem.NormalizedViewport,1000,1000,1,at.AddSeconds(3));
			var path=ReferenceStepPath.Start(reference.Id,task.Steps.OrderBy(s=>s.Order).First().Id,1,at.AddSeconds(3));
			path.Finish("[]",1,1000,at.AddSeconds(4));path.Confirm();reference.Confirm(at.AddSeconds(4));db.AddRange(reference,path);
		}
		AddRun("P-REVISION1");foreach(var task in experiment.Interfaces.SelectMany(x=>x.Tasks))AddReference(task);
		await db.SaveChangesAsync();db.ChangeTracker.Clear();
		var service=new ExperimentDefinitionService(db,new HostedTemplateRegistry());
		async Task<ExperimentDefinition> Current(){db.ChangeTracker.Clear();var value=await db.Experiments.Include(x=>x.Interfaces).ThenInclude(x=>x.Tasks).ThenInclude(x=>x.Steps).SingleAsync(x=>x.Id==experiment.Id);
			return new(value.Title,value.Description,value.GazeTrackingPolicy,value.RequiresPostTaskAssessment,value.IsPublic,value.AllowRepeatParticipation,
				value.Interfaces.OrderBy(x=>x.DefaultPresentationOrder).Select(x=>new DefinitionInterface(x.Id,x.Name,x.DeliveryMode,x.StartUrl,x.HostedTemplateKey,
					x.Tasks.OrderBy(t=>t.DefaultPresentationOrder).Select(t=>new DefinitionTask(t.Id,t.Title,t.Instructions,t.InstructionMode,t.Steps.OrderBy(s=>s.Order).Select(s=>new DefinitionStep(s.Id,s.Instruction,s.IsRequired)).ToArray())).ToArray())).ToArray());}
		async Task<JsonElement> Preview(ExperimentDefinition value){db.ChangeTracker.Clear();var result=await service.PreviewAsync(experiment.Id,value,user,default);Assert.Equal(200,result.StatusCode);return JsonSerializer.SerializeToElement(result.Value);}
		async Task Apply(ExperimentDefinition value){var preview=await Preview(value);var result=await service.ApplyAsync(experiment.Id,new(value,preview.GetProperty("confirmationToken").GetString()),user,default);Assert.Equal(200,result.StatusCode);db.ChangeTracker.Clear();}
		var value=(await Current()) with {Title="Renamed",AllowRepeatParticipation=true,RequiresPostTaskAssessment=true};
		Assert.Equal(409,(await service.ApplyAsync(experiment.Id,new(value,null),user,default)).StatusCode);
		await Apply(value);Assert.Equal(2,await db.Set<TelemetryStream>().CountAsync());Assert.Equal(2,await db.ReferenceExecutions.CountAsync());
		var before=(await Current());var faces=before.Interfaces.ToArray();var tasks=faces[0].Tasks.ToArray();var steps=tasks[0].Steps.ToArray();steps[0]=steps[0] with {Instruction="First, clarified"};tasks[0]=tasks[0] with {Steps=steps};faces[0]=faces[0] with {Tasks=tasks};value=before with {Interfaces=faces};
		Assert.True((await Preview(value)).GetProperty("requiresTextDecision").GetBoolean());
		Assert.Equal(400,(await service.ApplyAsync(experiment.Id,new(value,"anything"),user,default)).StatusCode);
		await Apply(value with {TextChangeMode="wording"});Assert.True(await db.ExperimentTaskSteps.AnyAsync(x=>x.Id==steps[0].Id));Assert.Equal(2,await db.ReferenceExecutions.CountAsync());
		before=await Current();faces=before.Interfaces.ToArray();tasks=faces[0].Tasks.ToArray();tasks[0]=tasks[0] with {Steps=tasks[0].Steps.Concat([new DefinitionStep(null,"Third")]).ToArray()};faces[0]=faces[0] with {Tasks=tasks};value=before with {Interfaces=faces};
		var impact=await Preview(value);Assert.Equal(2,impact.GetProperty("deletedInterfaceExecutions").GetInt32());Assert.Equal(1,impact.GetProperty("deletedReferences").GetInt32());
		await Apply(value);Assert.Empty(await db.Sessions.ToArrayAsync());Assert.Empty(await db.Set<TelemetryStream>().ToArrayAsync());Assert.Single(await db.ReferenceExecutions.ToArrayAsync());
		Assert.Equal(3,await db.ExperimentTaskSteps.CountAsync(s=>s.ExperimentTaskId==tasks[0].Id));
		db.ChangeTracker.Clear();experiment=await db.Experiments.Include(x=>x.Interfaces).ThenInclude(x=>x.Tasks).ThenInclude(x=>x.Steps).SingleAsync(x=>x.Id==experiment.Id);
		AddRun("P-REVISION2");AddReference(experiment.Interfaces.Single(x=>x.Id==firstId).Tasks.Single());await db.SaveChangesAsync();
		before=await Current();value=before with {Interfaces=before.Interfaces.Where(x=>x.Id!=secondId).ToArray()};
		impact=await Preview(value);Assert.Equal(1,impact.GetProperty("deletedInterfaceExecutions").GetInt32());Assert.Equal(1,impact.GetProperty("deletedReferences").GetInt32());
		await Apply(value);Assert.Single(await db.Sessions.ToArrayAsync());Assert.Single(await db.Set<TelemetryStream>().ToArrayAsync());Assert.Single(await db.ReferenceExecutions.ToArrayAsync());Assert.Single(await db.ExperimentInterfaces.ToArrayAsync());
		Assert.Equal(firstId,(await db.SessionInterfaceExecutions.SingleAsync()).ExperimentInterfaceId);
		// A new condition after removing the first/second condition must not collide with existing codes/orders.
		before=await Current();value=before with {Interfaces=before.Interfaces.Concat([new DefinitionInterface(null,"New site",InterfaceDeliveryMode.External,
			"https://new.example.test/",null,[new DefinitionTask(null,"","",TaskInstructionMode.FullTask,[new DefinitionStep(null,"Complete")])])]).ToArray()};
		await Apply(value);Assert.Equal(2,await db.ExperimentInterfaces.CountAsync());Assert.Empty(await db.Sessions.ToArrayAsync());
		db.ChangeTracker.Clear();experiment=await db.Experiments.Include(x=>x.Interfaces).ThenInclude(x=>x.Tasks).ThenInclude(x=>x.Steps).SingleAsync(x=>x.Id==experiment.Id);
		AddRun("P-REVISION3");AddReference(experiment.Interfaces.Single(x=>x.Id!=firstId).Tasks.Single());await db.SaveChangesAsync();
		before=await Current();value=before with {Interfaces=before.Interfaces.Select(x=>x.Id==firstId?x with {StartUrl="https://changed.example.test/"}:x).ToArray()};
		impact=await Preview(value);Assert.Equal(1,impact.GetProperty("deletedInterfaceExecutions").GetInt32());Assert.Equal(1,impact.GetProperty("deletedReferences").GetInt32());
		await Apply(value);Assert.Single(await db.Set<TelemetryStream>().ToArrayAsync());Assert.Single(await db.ReferenceExecutions.ToArrayAsync());
		value=await Current();
		var stranger=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Guid.NewGuid().ToString())],"test"));
		Assert.Equal(404,(await service.PreviewAsync(experiment.Id,value,stranger,default)).StatusCode);
		// A preview cannot be reused after another edit.
		var token=(await Preview(value)).GetProperty("confirmationToken").GetString();await Apply(value with {Title="Another edit"});
		Assert.Equal(409,(await service.ApplyAsync(experiment.Id,new(value,token),user,default)).StatusCode);
	}
}
