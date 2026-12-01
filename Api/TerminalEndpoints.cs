using System.Text.Json;
using BonsaiAgent.Logging;

namespace BonsaiAgent.Api;

public static class TerminalEndpoints
{
    public static void MapTerminal(this WebApplication app)
    {
        app.MapGet("/api/terminal/{source}", async (string source, LogHub logs, HttpContext ctx) =>
        {
            if (source is not ("bonsai" or "agente" or "camofox"))
            {
                ctx.Response.StatusCode = 404;
                return;
            }

            ctx.Response.ContentType = "application/x-ndjson; charset=utf-8";
            ctx.Response.Headers.CacheControl = "no-cache";

            var (snapshot, reader, sub) = logs.Subscribe(source);
            using var _ = sub;

            static async Task SendAsync(HttpContext c, object payload)
            {
                await c.Response.WriteAsync(JsonSerializer.Serialize(payload) + "\n", c.RequestAborted);
                await c.Response.Body.FlushAsync(c.RequestAborted);
            }

            await SendAsync(ctx, new { state = "live", lines = snapshot });

            try
            {
                await foreach (var line in reader.ReadAllAsync(ctx.RequestAborted))
                    await SendAsync(ctx, new { lines = new[] { line } });
            }
            catch (OperationCanceledException) { }
        });
    }
}
