using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CognitiveLoad.IntegrationTests;

[Collection(ApiCollection.Name)]
public class GatewayAccessTests(ApiFixture fixture)
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Protected_api_requires_server_credential_even_for_public_endpoints».
	/// </summary>
	[Fact]
	public async Task Protected_api_requires_server_credential_even_for_public_endpoints()
	{
		using var server = fixture.WithWebHostBuilder(ConfigureHost);
		using var client = server.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"),
			AllowAutoRedirect = false });
		Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/account/activities")).StatusCode);
		client.DefaultRequestHeaders.Add("X-Web-Gateway-Key", "wrong-key");
		Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/account/activities")).StatusCode);
		client.DefaultRequestHeaders.Remove("X-Web-Gateway-Key");
		client.DefaultRequestHeaders.Add("X-Web-Gateway-Key", "integration-gateway-key");
		Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/account/activities")).StatusCode);
	}

	#endregion


	#region Приватні методи

	private void ConfigureHost(IWebHostBuilder builder)
	{
		builder.UseSetting("Gateway:Key", "integration-gateway-key");
	}

	#endregion
}
