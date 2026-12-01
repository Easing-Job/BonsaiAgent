using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BonsaiAgent.Domain;
using BonsaiAgent.Logging;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Llm;

public class LlmClient(HttpClient http, ServiceSettingsStore settings, LogHub logs)
{
    public const int DefaultMaxTokens = 4096;

    public static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    public async Task<ChatMessage> ChatAsync(
        List<ChatMessage> messages,
        IReadOnlyList<object> tools,
        CancellationToken ct,
        int maxTokens = DefaultMaxTokens)
    {
        var config = settings.Get();
        var sw = Stopwatch.StartNew();
        logs.Write("bonsai", $"POST /v1/chat/completions (mensagens={messages.Count}, ferramentas={tools.Count}, max_tokens={maxTokens}, thinking=off)");

        // O template do Bonsai 2.5 abre <think> e o esforço padrão é xhigh.
        // Sem este pedido, os 4096 tokens acabam dentro do raciocínio e a ferramenta não sai.
        var body = new
        {
            model = config.ModelName,
            messages,
            tools,
            tool_choice = "auto",
            max_tokens = maxTokens,
            chat_template_kwargs = new { enable_thinking = false },
            stream = true
        };

        // Resposta em stream: o servidor escreve enquanto gera. Cancelar o pedido
        // fecha a conexão e a placa para, em vez de terminar a geração até 90 °C.
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{config.LlamaUrl.TrimEnd('/')}/v1/chat/completions")
        {
            Content = JsonContent.Create(body, options: Json)
        };
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!resp.IsSuccessStatusCode)
        {
            var text = await resp.Content.ReadAsStringAsync(ct);
            logs.Write("bonsai", $"ERRO HTTP {(int)resp.StatusCode} em {sw.Elapsed.TotalSeconds:F1}s");
            throw LlmErrorParser.ToException((int)resp.StatusCode, text);
        }

        var msg = await ChatStreamReader.ReadAsync(resp, ct);
        var calls = msg.ToolCalls?.Count ?? 0;
        logs.Write("bonsai", $"OK em {sw.Elapsed.TotalSeconds:F1}s (tool_calls={calls}, caracteres={msg.Content?.Length ?? 0})");
        return msg;
    }
}
