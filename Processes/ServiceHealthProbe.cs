using System.Text.Json;

namespace BonsaiAgent.Processes;

internal sealed class ServiceHealthProbe(IHttpClientFactory clients)
{
    public async Task<(bool Online, string Detail)> CheckAsync(
        string service, string baseUrl, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var client = clients.CreateClient("service-health");
            using var response = await client.GetAsync($"{baseUrl.TrimEnd('/')}/health", timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
                return (false, $"HTTP {(int)response.StatusCode}");

            if (service == "camofox")
            {
                using var json = JsonDocument.Parse(body);
                var root = json.RootElement;
                var engine = root.TryGetProperty("engine", out var value) ? value.GetString() : "camoufox";
                var browser = root.TryGetProperty("browserConnected", out var connected) &&
                              connected.ValueKind == JsonValueKind.True;
                return (true, $"{engine}; navegador {(browser ? "conectado" : "ocioso")}");
            }

            return (true, "llama-server respondeu ao health check");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, "tempo limite ao testar conexão");
        }
        catch (Exception ex)
        {
            return (false, FirstLine(ex.Message));
        }
    }

    private static string FirstLine(string value) =>
        value.Split('\n', 2)[0].Trim() is { Length: > 180 } line ? line[..180] + "…" : value.Split('\n', 2)[0].Trim();
}
