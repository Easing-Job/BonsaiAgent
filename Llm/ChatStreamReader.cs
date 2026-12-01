using System.Text;
using System.Text.Json;
using BonsaiAgent.Domain;

namespace BonsaiAgent.Llm;

internal static class ChatStreamReader
{
    public static async Task<ChatMessage> ReadAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        var content = new StringBuilder();
        var calls = new SortedDictionary<int, StreamedToolCall>();

        while (true)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null) break;
            if (line.Length == 0 || line.StartsWith(':')) continue;
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                if (line.StartsWith('{'))
                    return ParseWholeMessage(line + await reader.ReadToEndAsync(ct));
                continue;
            }

            var payload = line["data:".Length..].Trim();
            if (payload == "[DONE]") break;
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var error))
            {
                var errorMessage = error.TryGetProperty("message", out var messageEl) ? messageEl.GetString() : payload;
                throw new InvalidOperationException(errorMessage ?? payload);
            }
            if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0) continue;
            var choice = choices[0];
            if (!choice.TryGetProperty("delta", out var delta)) continue;
            if (delta.TryGetProperty("content", out var deltaContent) && deltaContent.ValueKind == JsonValueKind.String)
                content.Append(deltaContent.GetString());
            if (!delta.TryGetProperty("tool_calls", out var toolCalls) || toolCalls.ValueKind != JsonValueKind.Array) continue;
            foreach (var call in toolCalls.EnumerateArray())
            {
                var index = call.TryGetProperty("index", out var indexEl) && indexEl.TryGetInt32(out var indexValue) ? indexValue : 0;
                if (!calls.TryGetValue(index, out var acc))
                {
                    acc = new StreamedToolCall();
                    calls[index] = acc;
                }
                if (call.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                    acc.Id = idEl.GetString() ?? acc.Id;
                if (!call.TryGetProperty("function", out var function)) continue;
                if (function.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                    acc.Name += nameEl.GetString();
                if (function.TryGetProperty("arguments", out var argsEl) && argsEl.ValueKind == JsonValueKind.String)
                    acc.Arguments.Append(argsEl.GetString());
            }
        }

        var message = new ChatMessage
        {
            Role = "assistant",
            Content = content.Length == 0 ? null : content.ToString()
        };
        if (calls.Count > 0)
        {
            message.ToolCalls = calls.Values.Select(call => new ToolCall
            {
                Id = call.Id,
                Type = "function",
                Function = new FunctionCall { Name = call.Name, Arguments = call.Arguments.ToString() }
            }).ToList();
        }
        return message;
    }

    private static ChatMessage ParseWholeMessage(string json)
    {
        var parsed = JsonSerializer.Deserialize<ChatResponse>(json, LlmClient.Json)
                     ?? throw new InvalidOperationException("resposta vazia do modelo");
        if (parsed.Choices.Count == 0)
            throw new InvalidOperationException("modelo não retornou escolhas");
        return parsed.Choices[0].Message;
    }

    private sealed class StreamedToolCall
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public StringBuilder Arguments { get; } = new();
    }
}
