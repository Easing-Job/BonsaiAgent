using BonsaiAgent.Agent;
using BonsaiAgent.Processes;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Api;

public static class ServiceEndpoints
{
    public static void MapServiceControl(this WebApplication app)
    {
        app.MapGet("/api/services", async (ServiceManager services, CancellationToken ct) =>
            Results.Ok(await services.GetOverviewAsync(ct)));

        app.MapPut("/api/services/config", (
            ServiceSettingsUpdate request,
            ServiceSettingsStore settings,
            AgentRunner runner) =>
        {
            if (runner.IsBusy)
                return Results.Conflict(new { error = "Pause a execução atual antes de alterar os serviços." });
            try
            {
                return Results.Ok(new { config = settings.Update(request) });
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapPost("/api/services/{service}/{action}", async (
            string service,
            string action,
            ServiceManager services,
            AgentRunner runner,
            CancellationToken ct) =>
        {
            if (runner.IsBusy && action is not "test")
                return Results.Conflict(new { error = "Pause a execução atual antes de controlar os serviços." });
            try
            {
                var status = action.ToLowerInvariant() switch
                {
                    "test" => await services.TestAsync(service, ct),
                    "start" => await services.StartAsync(service, ct),
                    "stop" => await services.StopAsync(service, ct),
                    "restart" => await services.RestartAsync(service, ct),
                    _ => throw new ArgumentException("Ação deve ser test, start, stop ou restart.")
                };
                return Results.Ok(new { status });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException or DirectoryNotFoundException)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        });
    }
}
