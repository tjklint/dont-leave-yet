using System;
using System.Threading.Tasks;
using Jellyfin.Plugin.DontLeaveYet.Http;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.DontLeaveYet.Player;

/// <summary>
/// Adds the player script tag to jellyfin-web's index.html.
/// </summary>
public static class HtmlInjector
{
    /// <summary>Marks the tag so it is never added twice.</summary>
    public const string Marker = "data-dont-leave-yet";

    /// <summary>
    /// The script tag. The path is relative to /web/index.html, so it works with a base URL.
    /// </summary>
    /// <param name="version">Plugin version, to bust the browser cache on upgrade.</param>
    /// <returns>The tag.</returns>
    public static string ScriptTag(string version)
        => $"<script src=\"../DontLeaveYet/client.js?v={Uri.EscapeDataString(version)}\" defer {Marker}></script>";

    /// <summary>
    /// Inserts the tag before the closing body tag.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <param name="tag">The tag.</param>
    /// <returns>The page with the tag, or unchanged when it has no body or already has the tag.</returns>
    public static string Inject(string html, string tag)
    {
        ArgumentNullException.ThrowIfNull(html);

        if (html.Contains(Marker, StringComparison.Ordinal))
        {
            return html;
        }

        var at = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        return at < 0 ? html : html.Insert(at, tag);
    }

    /// <summary>
    /// Whether a request is for the web client's index page.
    /// </summary>
    /// <param name="method">HTTP method.</param>
    /// <param name="path">Request path, possibly with a base URL in front.</param>
    /// <returns>True for the index page.</returns>
    public static bool IsWebIndex(string method, string? path)
        => HttpMethods.IsGet(method) && path is not null
            && (path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Middleware that injects the player script into the web client's index page.
/// </summary>
public sealed class WebInjectionMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebInjectionMiddleware"/> class.
    /// </summary>
    /// <param name="next">Next middleware.</param>
    public WebInjectionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">HTTP context.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (Plugin.Instance?.Configuration.ShowPlayerNotice != true
            || !HtmlInjector.IsWebIndex(context.Request.Method, context.Request.PathBase + context.Request.Path))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var version = Plugin.Instance?.Version.ToString() ?? "0";
        context.Response.Headers.CacheControl = "no-cache";
        await ResponseCapture.RunAsync(context, _next, "text/html", html => HtmlInjector.Inject(html, HtmlInjector.ScriptTag(version)))
            .ConfigureAwait(false);
    }
}
