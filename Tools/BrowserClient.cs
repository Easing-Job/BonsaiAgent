using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BonsaiAgent.Logging;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Tools;

internal sealed record CamoFoxResponse(bool Ok, HttpStatusCode Status, string Body);

// Cliente HTTP do CamoFox. O navegador vive no processo CamoFox; aqui fica só a aba do agente.
internal sealed class BrowserClient : IAsyncDisposable
{
    private readonly ServiceSettingsStore _settings;
    private readonly LogHub _logs;
    private readonly IHttpClientFactory _clients;
    private HttpClient? _http;
    private ServiceSettings? _config;
    private string? _configFingerprint;

    public BrowserClient(ServiceSettingsStore settings, LogHub logs, IHttpClientFactory clients)
    {
        _settings = settings;
        _logs = logs;
        _clients = clients;
    }

    public LogHub Logs => _logs;
    public string? TabId { get; set; }
    public Uri? BaseAddress => _http?.BaseAddress;

    public ServiceSettings Config =>
        _config ?? throw new InvalidOperationException("Configuração CamoFox ainda não carregada.");

    public static bool IsExpired(HttpStatusCode status) =>
        status is HttpStatusCode.NotFound or HttpStatusCode.Gone;

    public static string Escape(string value) => Uri.EscapeDataString(value);

    public async Task EnsureConfigurationAsync(CancellationToken ct)
    {
        var next = _settings.Get();
        var fingerprint = string.Join('\n',
            next.CamoFoxUrl,
            next.CamoFoxUserId,
            next.CamoFoxSessionKey,
            next.CamoFoxAccessKey ?? "");
        if (_http is not null && string.Equals(fingerprint, _configFingerprint, StringComparison.Ordinal))
            return;

        if (TabId is { } previousTab && _http is not null && _config is not null)
        {
            try
            {
                await SendAsync(HttpMethod.Delete,
                    $"tabs/{Escape(previousTab)}?userId={Escape(_config.CamoFoxUserId)}", null, ct);
            }
            catch { }
        }

        TabId = null;
        _http?.Dispose();
        _config = next;
        _configFingerprint = fingerprint;
        _http = _clients.CreateClient("camofox");
        _http.BaseAddress = new Uri(next.CamoFoxUrl.TrimEnd('/') + "/");
        if (!string.IsNullOrWhiteSpace(next.CamoFoxAccessKey))
            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", next.CamoFoxAccessKey);
        _logs.Write("agente", $"Cliente CamoFox configurado para {_http.BaseAddress}.");
    }

    public async Task<CamoFoxResponse> SendAsync(
        HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await (_http ??
            throw new InvalidOperationException("Cliente CamoFox ainda não configurado.")).SendAsync(request, ct);
        return new CamoFoxResponse(
            response.IsSuccessStatusCode,
            response.StatusCode,
            await response.Content.ReadAsStringAsync(ct));
    }

    public string TabPath(string operation) =>
        $"tabs/{Escape(TabId ?? throw new InvalidOperationException("Nenhuma aba CamoFox ativa."))}/{operation}";

    public async Task<string?> EnsureTabAsync(CancellationToken ct)
    {
        if (TabId is not null) return null;
        var response = await SendAsync(HttpMethod.Post, "tabs", new
        {
            userId = Config.CamoFoxUserId,
            sessionKey = Config.CamoFoxSessionKey
        }, ct);
        if (!response.Ok) return Error(response);
        using var json = JsonDocument.Parse(response.Body);
        TabId = ToolSchema.JsonString(json.RootElement, "tabId");
        return string.IsNullOrWhiteSpace(TabId)
            ? "ERRO: CamoFox criou a aba sem retornar tabId."
            : null;
    }

    public string Error(CamoFoxResponse response)
    {
        var expired = IsExpired(response.Status);
        if (expired) TabId = null;
        var detail = response.Body;
        try
        {
            using var json = JsonDocument.Parse(response.Body);
            detail = ToolSchema.JsonString(json.RootElement, "error") ?? detail;
        }
        catch (JsonException) { }
        detail = ToolSchema.FirstLine(string.IsNullOrWhiteSpace(detail) ? "sem detalhes" : detail);
        return $"ERRO: CamoFox HTTP {(int)response.Status}: {detail}" +
               (expired ? " A aba expirou e foi descartada; use browser_open uma vez para recriá-la." : "");
    }

    public async ValueTask DisposeAsync()
    {
        if (TabId is { } tabId && _http is not null && _config is not null)
        {
            try
            {
                await SendAsync(HttpMethod.Delete,
                    $"tabs/{Escape(tabId)}?userId={Escape(_config.CamoFoxUserId)}", null, CancellationToken.None);
            }
            catch
            {
                // O encerramento do agente não deve falhar se o serviço já tiver parado.
            }
        }
        _http?.Dispose();
    }
}
