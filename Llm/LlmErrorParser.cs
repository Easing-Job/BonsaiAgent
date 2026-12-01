using System.Text.Json;
using System.Text.RegularExpressions;

namespace BonsaiAgent.Llm;

internal static class LlmErrorParser
{
    public static Exception ToException(int statusCode, string body)
    {
        if (TryContextSize(body, out var promptTokens, out var contextTokens))
            return new ContextSizeException(ExtractErrorMessage(body) ?? body, promptTokens, contextTokens);
        if (TryMalformedToolCall(body, out var fragment))
            return new MalformedToolCallException(ExtractErrorMessage(body) ?? body, fragment);
        return new InvalidOperationException($"llama-server HTTP {statusCode}: {body}");
    }

    private static bool TryContextSize(string body, out int promptTokens, out int contextTokens)
    {
        promptTokens = 0;
        contextTokens = 0;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("error", out var error)) return false;
            var type = error.TryGetProperty("type", out var typeEl) ? typeEl.GetString() : null;
            var message = error.TryGetProperty("message", out var messageEl) ? messageEl.GetString() : null;
            if (type != "exceed_context_size_error" &&
                (message is null || !message.Contains("exceeds the available context size", StringComparison.Ordinal)))
                return false;
            if (error.TryGetProperty("n_prompt_tokens", out var prompt) && prompt.TryGetInt32(out var promptValue))
                promptTokens = promptValue;
            if (error.TryGetProperty("n_ctx", out var ctx) && ctx.TryGetInt32(out var ctxValue))
                contextTokens = ctxValue;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryMalformedToolCall(string body, out string? fragment)
    {
        fragment = null;
        var message = ExtractErrorMessage(body) ?? body;
        if (!message.Contains("Failed to parse tool call arguments as JSON", StringComparison.Ordinal))
            return false;

        var match = Regex.Match(message, @"last read: '(.*)'\s*$", RegexOptions.Singleline);
        if (match.Success) fragment = match.Groups[1].Value;
        return true;
    }

    private static string? ExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.String)
                return message.GetString();
        }
        catch (JsonException) { }
        return null;
    }
}
