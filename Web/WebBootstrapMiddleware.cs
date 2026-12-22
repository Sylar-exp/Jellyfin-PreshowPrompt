using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace Jellyfin.Plugin.PreShowPrompt.Web;

/// <summary>Install before Jellyfin's static-file middleware; preserve its normal routing and access checks.</summary>
public sealed class BootstrapFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.UseMiddleware<WebBootstrapMiddleware>();
        next(app);
    };
}

/// <summary>Rewrites only successful, server-served Web index and config GET/HEAD responses in memory.</summary>
public sealed class WebBootstrapMiddleware(RequestDelegate next, ILogger<WebBootstrapMiddleware> logger)
{
    private static readonly string[] NegotiationHeaders =
        ["Accept-Encoding", "If-None-Match", "If-Modified-Since", "If-Match", "If-Unmodified-Since", "If-Range", "Range"];

    public async Task InvokeAsync(HttpContext context, IServerConfigurationManager serverConfiguration)
    {
        var request = context.Request;
        var response = context.Response;
        if (request.Path.Value?.Contains("/web", StringComparison.OrdinalIgnoreCase) != true)
        {
            await next(context);
            return;
        }
        var kind = Target((request.PathBase + request.Path).Value, serverConfiguration.GetNetworkConfiguration().BaseUrl);
        if (Plugin.Instance is null || kind is null ||
            !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)))
        {
            await next(context);
            return;
        }

        // Request full identity representations of only these two small documents.
        // Old static cache validators/ranges cannot describe our transformed response.
        // The upstream proxy remains free to compress the final response.
        var saved = new Dictionary<string, StringValues>();
        foreach (var name in NegotiationHeaders)
            if (request.Headers.TryGetValue(name, out var value))
            {
                saved[name] = value;
                request.Headers.Remove(name);
            }

        var method = request.Method;
        var isHead = HttpMethods.IsHead(method);
        var originalBody = response.Body;
        await using var buffer = new MemoryStream();
        response.Body = buffer;
        try
        {
            if (isHead) request.Method = HttpMethods.Get;
            await next(context);
        }
        finally
        {
            request.Method = method;
            foreach (var pair in saved) request.Headers[pair.Key] = pair.Value;
            response.Body = originalBody;
        }

        var expectedType = kind == "index" ? "text/html" : "application/json";
        var canRewrite = !response.HasStarted && response.StatusCode == StatusCodes.Status200OK &&
            string.Equals(response.ContentType?.Split(';')[0].Trim(), expectedType, StringComparison.OrdinalIgnoreCase) &&
            StringValues.IsNullOrEmpty(response.Headers.ContentEncoding) &&
            buffer.Length <= WebResponseTransform.MaxBytes;
        if (canRewrite)
        {
            try
            {
                var original = buffer.ToArray();
                var source = WebResponseTransform.Decode(original);
                var changed = kind == "index" ? WebResponseTransform.Html(source) : WebResponseTransform.Config(source);
                var bytes = WebResponseTransform.Encode(changed, original);
                response.Headers.Remove("ETag");
                response.Headers.Remove("Last-Modified");
                response.Headers.Remove("Accept-Ranges");
                response.Headers.Remove("Content-Range");
                response.Headers.CacheControl = "no-store";
                response.ContentLength = bytes.Length;
                if (!isHead) await originalBody.WriteAsync(bytes, context.RequestAborted);
                return;
            }
            catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or
                System.Text.DecoderFallbackException or System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                // No transform has reached the client; retain the original representation.
                logger.LogWarning(ex, "Pre-Show Prompt could not transform Web {Document}; serving the original.", kind);
            }
        }

        if (!isHead)
        {
            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody, context.RequestAborted);
        }
    }

    /// <summary>Restrict to canonical Web documents under Jellyfin's configured base URL.</summary>
    internal static string? Target(string? path, string? baseUrl)
    {
        if (path is null) return null;
        var prefix = (baseUrl ?? "").TrimEnd('/');
        if (prefix.Length != 0)
        {
            if (!path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)) return null;
            path = path[prefix.Length..];
        }
        return path.ToLowerInvariant() switch
        {
            "/web" or "/web/" or "/web/index.html" => "index",
            "/web/config.json" => "config",
            _ => null
        };
    }
}
