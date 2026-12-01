using System.Text.Json;
using BonsaiAgent.Logging;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Tools;

// Cliente do serviço CamoFox. O navegador e seu estado vivem no processo CamoFox;
// esta classe publica as ferramentas e serializa o acesso à aba.
public sealed class BrowserTools : IAsyncDisposable
{
    private readonly BrowserClient _client;
    private readonly BrowserActions _actions;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public BrowserTools(ServiceSettingsStore settings, LogHub logs, IHttpClientFactory clients)
    {
        _client = new BrowserClient(settings, logs, clients);
        _actions = new BrowserActions(_client);
    }

    public IReadOnlyList<object> Definitions { get; } =
    [
        ToolSchema.Function("browser_open",
            "Abre uma URL no CamoFox. Devolve o snapshot de acessibilidade com referências eN.",
            new { url = ToolSchema.String("URL completa começando com http:// ou https://") }, "url"),
        ToolSchema.Function("browser_snapshot",
            "Mostra o snapshot de acessibilidade atual de forma paginada, incluindo referências eN.",
            new
            {
                start_char = ToolSchema.Integer("Posição inicial do texto (padrão 0)."),
                max_chars = ToolSchema.Integer("Tamanho do trecho de texto (padrão 4000, máximo 6000).")
            }),
        ToolSchema.Function("browser_ax",
            "Fallback de leitura: mostra a acessibilidade completa da página, paginada e sem referências. Use quando uma informação visível, card, painel, tabela ou formulário não aparecer em browser_snapshot.",
            new
            {
                start_char = ToolSchema.Integer("Posição inicial do texto (padrão 0)."),
                max_chars = ToolSchema.Integer("Tamanho do trecho (padrão 4000, máximo 6000).")
            }),
        ToolSchema.Function("browser_actionables",
            "Lista candidatos interativos visíveis e campos de texto. Use para localizar o alvo correto antes de clicar ou preencher quando o snapshot for ambíguo.",
            new { limit = ToolSchema.Integer("Máximo de candidatos, entre 1 e 200 (padrão 100).") }),
        ToolSchema.Function("browser_click",
            "Clica em um elemento pela referência eN do último snapshot.",
            new { ref_id = ToolSchema.String("Referência, ex: e12") }, "ref_id"),
        ToolSchema.Function("browser_fill",
            "Limpa e preenche um campo pela referência eN.",
            new
            {
                ref_id = ToolSchema.String("Referência do campo, ex: e5"),
                text = ToolSchema.String("Texto a preencher."),
                submit = ToolSchema.Boolean("Se true, pressiona Enter depois (padrão false).")
            }, "ref_id", "text"),
        ToolSchema.Function("browser_type",
            "Alias compatível de browser_fill: limpa e preenche um campo pela referência eN.",
            new
            {
                ref_id = ToolSchema.String("Referência do campo, ex: e5"),
                text = ToolSchema.String("Texto a preencher."),
                submit = ToolSchema.Boolean("Se true, pressiona Enter depois (padrão false).")
            }, "ref_id", "text"),
        ToolSchema.Function("browser_press",
            "Pressiona uma tecla no navegador (ex: Enter, Tab, Escape, PageDown).",
            new { key = ToolSchema.String("Nome da tecla aceito pelo CamoFox, ex: Enter") }, "key"),
        ToolSchema.Function("browser_scroll",
            "Rola a página em pixels. Positivo desce, negativo sobe.",
            new { pixels = ToolSchema.Integer("Quantidade de pixels (padrão 800).") }),
        ToolSchema.Function("browser_back",
            "Volta para a página anterior da aba atual.",
            new { }),
    ];

    public async Task<string> ExecuteAsync(string name, string argsJson, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson);
        var args = doc.RootElement;

        await _gate.WaitAsync(ct);
        try
        {
            try
            {
                await _client.EnsureConfigurationAsync(ct);
                return name switch
                {
                    "browser_open" => await _actions.OpenAsync(ToolSchema.RequiredString(args, "url"), ct),
                    "browser_snapshot" => await _actions.SnapshotAsync(
                        ToolSchema.OptionalInt(args, "start_char", 0), ToolSchema.OptionalInt(args, "max_chars", 4000), ct),
                    "browser_ax" => await _actions.AxAsync(
                        ToolSchema.OptionalInt(args, "start_char", 0), ToolSchema.OptionalInt(args, "max_chars", 4000), ct),
                    "browser_actionables" => await _actions.ActionablesAsync(ToolSchema.OptionalInt(args, "limit", 100), ct),
                    "browser_click" => await _actions.ClickAsync(ToolSchema.RequiredString(args, "ref_id"), ct),
                    "browser_fill" or "browser_type" => await _actions.FillAsync(
                        ToolSchema.RequiredString(args, "ref_id"), ToolSchema.RequiredString(args, "text"), ToolSchema.OptionalBool(args, "submit"), ct),
                    "browser_press" => await _actions.PressAsync(ToolSchema.RequiredString(args, "key"), ct),
                    "browser_scroll" => await _actions.ScrollAsync(ToolSchema.OptionalInt(args, "pixels", 800), ct),
                    "browser_back" => await _actions.BackAsync(ct),
                    _ => throw new InvalidOperationException($"ferramenta de navegador desconhecida: {name}")
                };
            }
            catch (HttpRequestException ex)
            {
                return $"ERRO: serviço CamoFox indisponível em {_client.BaseAddress}: {ToolSchema.FirstLine(ex.Message)}";
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                return "ERRO: o serviço CamoFox excedeu o tempo limite da requisição.";
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        _gate.Dispose();
    }
}
