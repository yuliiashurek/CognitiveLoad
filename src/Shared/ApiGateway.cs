using System.Net.Http.Headers;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.AccountWeb;

// Fixed upstream selected only from server configuration. Client input cannot select a host.
public static class ApiGateway
{
    public static void MapApiGateway(this WebApplication app)
    {
        app.MapMethods("/api/{**path}", ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD"], ForwardAsync);
    }

    private static async Task ForwardAsync(HttpContext context, IHttpClientFactory clients,
        IAntiforgery antiforgery)
    {
        var path = context.Request.Path.Value!;
        if (path.Contains("..", StringComparison.Ordinal) || path.Contains('\\'))
        { context.Response.StatusCode = 404; return; }

        var privileged = path.StartsWith("/api/admin/", StringComparison.Ordinal)
            || path.StartsWith("/api/account/", StringComparison.Ordinal)
            || path.StartsWith("/api/invitations/", StringComparison.Ordinal);
        if (privileged && context.Request.Method is not ("GET" or "HEAD"))
        {
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            { context.Response.StatusCode = 400; await context.Response.WriteAsJsonAsync(new { message = "Оновіть сторінку та повторіть дію." }); return; }
        }

        // Match the application server's telemetry body limits before sending anything upstream.
        var limit = path.StartsWith("/api/telemetry/", StringComparison.Ordinal)
            ? (path.EndsWith("/calibration-runs", StringComparison.Ordinal) ? 1024 * 1024 : 512 * 1024)
            : 2 * 1024 * 1024;
        var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = limit;
        if (context.Request.ContentLength > limit) { context.Response.StatusCode = 413; return; }

        using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method),
            path.TrimStart('/') + context.Request.QueryString);
        if (context.Request.Method is "POST" or "PUT" or "PATCH" || context.Request.ContentLength > 0)
        {
            request.Content = new StreamContent(context.Request.Body);
            // Preserve an explicit empty body instead of turning it into chunked JSON.
            if (context.Request.ContentLength is { } length)
                request.Content.Headers.ContentLength = length;
            if (MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var contentType))
                request.Content.Headers.ContentType = contentType;
        }
        foreach (var header in new[] { "Authorization", "X-Experiment-Access-Token" })
            if (context.Request.Headers.TryGetValue(header, out var value))
                request.Headers.TryAddWithoutValidation(header, value.ToArray());

        try
        {
            using var response = await clients.CreateClient("CognitiveLoadApi")
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
            context.Response.StatusCode = (int)response.StatusCode;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            foreach (var header in new[] { "Content-Type", "Content-Disposition", "Retry-After", "ETag" })
            {
                if (response.Headers.TryGetValues(header, out var values)
                    || response.Content.Headers.TryGetValues(header, out values))
                    context.Response.Headers[header] = values.ToArray();
            }
            // CreatedAtRoute must never disclose the internal application-server address.
            if (response.Headers.Location is { } location)
            {
                var target = location.IsAbsoluteUri ? location.PathAndQuery : location.ToString();
                context.Response.Headers.Location = target;
            }
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
        catch (HttpRequestException)
        {
            if (!context.Response.HasStarted)
            { context.Response.StatusCode = 502; await context.Response.WriteAsJsonAsync(new { message = "Сервер застосунків тимчасово недоступний." }); }
        }
        catch (TaskCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            if (!context.Response.HasStarted) context.Response.StatusCode = 504;
        }
    }
}
