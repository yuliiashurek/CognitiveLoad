using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CognitiveLoad.IntegrationTests;

public sealed partial class AccountApiTests
{
	[Fact]
	public async Task Definition_api_creates_atomically_validates_every_tab_and_rejects_foreign_edits()
	{
		using var admin=fixture.CreateClient();
		object Face(string name)=>new {name,deliveryMode=1,startUrl="https://example.test/",tasks=new[]{new {title="",instructions="",instructionMode=1,steps=new[]{new {instruction="Complete"}}}}};
		object Definition(params object[] interfaces)=>new {title="Unified editor",gazeTrackingPolicy=2,requiresPostTaskAssessment=true,interfaces};
		var before=(await admin.GetFromJsonAsync<JsonElement[]>("/api/admin/experiments"))!.Length;
		var invalid=await admin.PostAsJsonAsync("/api/admin/experiments/definition",new {definition=Definition(Face("Site A"),Face(""))});
		Assert.False(invalid.IsSuccessStatusCode);
		Assert.Equal(before,(await admin.GetFromJsonAsync<JsonElement[]>("/api/admin/experiments"))!.Length);
		var response=await admin.PostAsJsonAsync("/api/admin/experiments/definition",new {definition=Definition(Face("Site A"),Face("Site B"))});
		Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
		var id=(await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
		var value=await admin.GetFromJsonAsync<JsonElement>($"/api/admin/experiments/{id}");
		Assert.Equal(2,value.GetProperty("interfaces").GetArrayLength());Assert.Equal(2,value.GetProperty("status").GetInt32());
		Assert.Equal("",value.GetProperty("interfaces")[0].GetProperty("tasks")[0].GetProperty("instructions").GetString());
		var other=await Register();using var stranger=other.Client;
		Assert.Equal(HttpStatusCode.NotFound,(await stranger.PostAsJsonAsync($"/api/admin/experiments/{id}/definition/preview",Definition(Face("Site A")))).StatusCode);
	}
}
