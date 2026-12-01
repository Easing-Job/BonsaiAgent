using BonsaiAgent.Logging;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Api;

public static class ContextDirEndpoints
{
    public static void MapContextDirs(this WebApplication app)
    {
        app.MapGet("/api/context-dirs", (ContextDirsStore dirs) => Results.Ok(new { dirs = dirs.List() }));

        app.MapPost("/api/context-dirs", (ContextDirRequest req, ContextDirsStore dirs, LogHub logs) =>
        {
            try
            {
                var added = dirs.Add(req.Path);
                logs.Write("agente", $"Diretório permitido adicionado: {added}");
                return Results.Ok(new { dirs = dirs.List() });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapDelete("/api/context-dirs", (string path, ContextDirsStore dirs, LogHub logs) =>
        {
            if (string.IsNullOrWhiteSpace(path)) return Results.BadRequest(new { error = "Caminho vazio." });
            dirs.Remove(path);
            logs.Write("agente", $"Diretório permitido removido: {path}");
            return Results.Ok(new { dirs = dirs.List() });
        });
    }
}
