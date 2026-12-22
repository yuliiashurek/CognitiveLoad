using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CognitiveLoad.AccountWeb;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

public class WebGatewayTests
{
	private sealed class Upstream : HttpMessageHandler
	{
		public int Calls;
		public Uri? Uri;
		public string? Body;
		public string? Bearer;
		public string? AccessToken;
		public string? SpoofedGatewayKey;

		#region Захищені методи

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
		{
			Calls++;
			Uri = request.RequestUri;
			Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
			Bearer = request.Headers.Authorization?.ToString();
			AccessToken = request.Headers.TryGetValues("X-Experiment-Access-Token",
				out var values) ? values.Single() : null;
			SpoofedGatewayKey = request.Headers.TryGetValues("X-Web-Gateway-Key", out values) ? values.Single() : null;
			var result = new HttpResponseMessage(HttpStatusCode.Created)
			{
				Content = new StringContent("{\"acceptedCount\":1}", Encoding.UTF8, "application/json")
			};
			result.Headers.Location = new Uri("https://internal-api.invalid/api/public/sessions/123");
			result.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(3));
			return result;
		}

		#endregion
	}


	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Telemetry_is_forwarded_unchanged_to_fixed_upstream_and_internal_location_is_hidden».
	/// </summary>
	[Fact]
	public async Task Telemetry_is_forwarded_unchanged_to_fixed_upstream_and_internal_location_is_hidden()
	{
		var upstream = new Upstream();
		await using var app = await Start(upstream);
		using var client = app.GetTestClient();
		using var request = new HttpRequestMessage(HttpMethod.Post,
			"/api/telemetry/streams/123/browser-batches?target=https://evil.invalid")
		{
			Content = new StringContent("{\"items\":[]}", Encoding.UTF8, "application/json")
		};
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "scoped-token");
		request.Headers.Add("X-Experiment-Access-Token", "access-token");
		request.Headers.Add("X-Web-Gateway-Key", "client-forged-key");
		using var response = await client.SendAsync(request);
		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("internal-api.invalid", upstream.Uri!.Host);
		Assert.Equal("/api/telemetry/streams/123/browser-batches", upstream.Uri.AbsolutePath);
		Assert.Equal("{\"items\":[]}", upstream.Body);
		Assert.Equal("Bearer scoped-token", upstream.Bearer);
		Assert.Equal("access-token", upstream.AccessToken);
		Assert.Null(upstream.SpoofedGatewayKey);
		Assert.Equal("/api/public/sessions/123", response.Headers.Location!.ToString());
		Assert.Equal(TimeSpan.FromSeconds(3), response.Headers.RetryAfter!.Delta);
		Assert.Equal("{\"acceptedCount\":1}", await response.Content.ReadAsStringAsync());
	}

	/// <summary>
	/// Перевіряє сценарій «Privileged_posts_without_browser_csrf_are_not_forwarded».
	/// </summary>
	[Fact]
	public async Task Privileged_posts_without_browser_csrf_are_not_forwarded()
	{
		var upstream = new Upstream();
		await using var app = await Start(upstream);
		using var client = app.GetTestClient();
		using var response = await client.PostAsync("/api/admin/experiments", new StringContent("{}", Encoding.UTF8,
			"application/json"));
		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal(0, upstream.Calls);
	}

	/// <summary>
	/// Перевіряє сценарій «Oversized_telemetry_is_rejected_before_upstream».
	/// </summary>
	[Fact]
	public async Task Oversized_telemetry_is_rejected_before_upstream()
	{
		var upstream = new Upstream();
		await using var app = await Start(upstream);
		using var client = app.GetTestClient();
		using var response = await client.PostAsync("/api/telemetry/streams/123/browser-batches",
			new StringContent(new string ('x',
			512 * 1024 + 1)));
		Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
		Assert.Equal(0, upstream.Calls);
	}

	#endregion


	#region Приватні методи

	private static async Task<WebApplication> Start(Upstream upstream)
	{
		var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
		builder.WebHost.UseTestServer();
		builder.Services.AddAntiforgery();
		builder.Services.AddHttpClient("CognitiveLoadApi", AddHttpClientStart)
			.ConfigurePrimaryHttpMessageHandler(() => upstream);
		var app = builder.Build();
		app.MapApiGateway();
		await app.StartAsync();
		return app;
	}

	private static void AddHttpClientStart(HttpClient client)
	{
		client.BaseAddress = new Uri("https://internal-api.invalid/");
	}

	#endregion
}
