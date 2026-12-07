using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.DontLeaveYet.Http;

/// <summary>
/// Runs the rest of the pipeline into a buffer so a response body can be edited before it's sent.
/// </summary>
public static class ResponseCapture
{
    /// <summary>
    /// Runs <paramref name="next"/>, lets <paramref name="edit"/> change the body, then sends it.
    /// </summary>
    /// <param name="context">HTTP context.</param>
    /// <param name="next">The rest of the pipeline.</param>
    /// <param name="contentType">Only bodies of this content type are edited.</param>
    /// <param name="edit">Returns the new body, or null to send the original.</param>
    /// <returns>A task.</returns>
    public static async Task RunAsync(HttpContext context, RequestDelegate next, string contentType, Func<string, string?> edit)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(edit);

        // Ask for the plain, full body so it can be edited.
        context.Request.Headers.Remove(HeaderNames.AcceptEncoding);
        context.Request.Headers.Remove(HeaderNames.IfNoneMatch);
        context.Request.Headers.Remove(HeaderNames.IfModifiedSince);

        var original = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = original;
        }

        buffer.Position = 0;
        var matches = context.Response.ContentType?.StartsWith(contentType, StringComparison.OrdinalIgnoreCase) == true;
        string? edited = null;
        if (context.Response.StatusCode == StatusCodes.Status200OK && matches)
        {
            using var reader = new StreamReader(buffer, Encoding.UTF8, leaveOpen: true);
            edited = edit(await reader.ReadToEndAsync().ConfigureAwait(false));
        }

        if (edited is null)
        {
            buffer.Position = 0;
            await buffer.CopyToAsync(original).ConfigureAwait(false);
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(edited);
        context.Response.Headers.Remove(HeaderNames.ETag);
        context.Response.Headers.Remove(HeaderNames.LastModified);
        context.Response.ContentLength = bytes.Length;
        await original.WriteAsync(bytes).ConfigureAwait(false);
    }
}
