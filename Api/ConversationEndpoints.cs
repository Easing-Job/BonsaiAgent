using BonsaiAgent.Agent;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Api;

public static class ConversationEndpoints
{
    public static void MapConversations(this WebApplication app)
    {
        app.MapGet("/api/conversations", (int? offset, ConversationStore store, AgentRunner runner, ContextDirsStore dirs) =>
        {
            const int pageSize = 20;
            var skip = Math.Max(0, offset ?? 0);
            var all = store.List();
            var page = all.Skip(skip).Take(pageSize).Select(c => new
            {
                id = c.Id,
                title = c.Title,
                updated = c.UpdatedAt.ToString("O"),
                runId = c.LatestRunId
            }).ToArray();

            return Results.Ok(new
            {
                items = page,
                hasMore = skip + page.Length < all.Count,
                execution = runner.GetExecutionDto(),
                allowedCount = dirs.List().Length
            });
        });

        app.MapPost("/api/conversations", (ObjectiveRequest req, ConversationStore store, AgentRunner runner) =>
        {
            if (string.IsNullOrWhiteSpace(req.Objective))
                return Results.BadRequest(new { error = "Objetivo vazio." });
            if (runner.IsBusy)
                return Results.Conflict(new { error = "Já existe uma execução em andamento." });

            var conv = store.Create(req.Objective.Trim(), out var run);
            runner.TryStart(conv, run);
            return Results.Ok(new { id = conv.Id });
        });

        app.MapGet("/api/conversations/{id}", (string id, int? offset, ConversationStore store, AgentRunner runner) =>
        {
            var conv = store.GetConversation(id);
            if (conv is null) return Results.NotFound(new { error = "Conversa não encontrada." });

            var runs = conv.GetRuns();
            return Results.Ok(new
            {
                id = conv.Id,
                runs = runs.Select(r => r.ToDto()).ToArray(),
                hasMore = false,
                execution = runner.GetExecutionDto()
            });
        });

        app.MapPost("/api/conversations/{id}/messages", (string id, ObjectiveRequest req, ConversationStore store, AgentRunner runner) =>
        {
            if (string.IsNullOrWhiteSpace(req.Objective))
                return Results.BadRequest(new { error = "Mensagem vazia." });
            if (runner.IsBusy)
                return Results.Conflict(new { error = "Já existe uma execução em andamento." });

            var conv = store.GetConversation(id);
            if (conv is null) return Results.NotFound(new { error = "Conversa não encontrada." });

            var run = store.AddMessage(id, req.Objective.Trim())!;
            runner.TryStart(conv, run);
            return Results.Ok(new { id = conv.Id });
        });

        app.MapPost("/api/runs/{id}/pause", (string id, AgentRunner runner) =>
            runner.RequestPause(id) ? Results.Ok() : Results.Conflict(new { error = "Execução não está ativa." }));

        app.MapPost("/api/runs/{id}/resume", (string id, ConversationStore store, AgentRunner runner) =>
        {
            var run = store.GetRun(id);
            if (run is null) return Results.NotFound(new { error = "Execução não encontrada." });
            if (run.Status == "completed")
                return Results.Conflict(new { error = "Este objetivo já foi concluído." });
            var conv = store.GetConversation(run.ConversationId)!;
            return runner.TryStart(conv, run) ? Results.Ok() : Results.Conflict(new { error = "Já existe uma execução em andamento." });
        });
    }
}
